using System.Data;
using Microsoft.EntityFrameworkCore;
using MyFirstCoreApp.Application.Banking;
using MyFirstCoreApp.Application.Interfaces;
using MyFirstCoreApp.Domain.Entities.Accounting;
using MyFirstCoreApp.Domain.Entities.Banking;
using MyFirstCoreApp.Domain.Enums;
using MyFirstCoreApp.Infrastructure.Persistence;

namespace MyFirstCoreApp.Infrastructure.Services;

public sealed class BankAccountTransferService : IBankAccountTransferService
{
    private readonly ApplicationDbContext _context;
    private readonly ITransactionService _transactions;
    private readonly ISystemAccountService _systemAccounts;

    public BankAccountTransferService(ApplicationDbContext context, ITransactionService transactions, ISystemAccountService systemAccounts)
    {
        _context = context;
        _transactions = transactions;
        _systemAccounts = systemAccounts;
    }

    public async Task<int> GetNextNumberAsync(int tenantId)
    {
        var max = await _context.BankAccountTransfers.IgnoreQueryFilters()
            .Where(x => x.TenantId == tenantId)
            .MaxAsync(x => (int?)x.Number) ?? 0;
        return max + 1;
    }

    public Task<BankAccountTransfer> CreateAsync(BankAccountTransfer transfer)
        => _context.ExecuteInTransactionAsync(IsolationLevel.Serializable, async () =>
        {
            await ValidateAsync(transfer);
            transfer.Number = await GetNextNumberAsync(transfer.TenantId);
            transfer.Status = PaymentStatus.Draft;
            _context.BankAccountTransfers.Add(transfer);
            await _context.SaveChangesAsync();
            return transfer;
        });

    public Task UpdateAsync(BankAccountTransfer transfer)
        => _context.ExecuteInTransactionAsync(async () =>
        {
            var existing = await LoadAsync(transfer.Id, transfer.TenantId);
            if (existing.Status != PaymentStatus.Draft)
                throw new InvalidOperationException("فقط انتقال پیش‌نویس قابل ویرایش است.");

            await ValidateAsync(transfer);
            existing.Date = transfer.Date;
            existing.FromBankAccountId = transfer.FromBankAccountId;
            existing.ToBankAccountId = transfer.ToBankAccountId;
            existing.Amount = transfer.Amount;
            existing.BankFee = transfer.BankFee;
            existing.PaymentMethod = transfer.PaymentMethod;
            existing.Reference = transfer.Reference;
            existing.Description = transfer.Description;
            await _context.SaveChangesAsync();
        });

    public Task PostAsync(int id, int tenantId)
        => _context.ExecuteInTransactionAsync(async () =>
        {
            var transfer = await LoadAsync(id, tenantId);
            if (transfer.Status == PaymentStatus.Posted)
                throw new InvalidOperationException("این انتقال قبلاً قطعی شده است.");
            if (transfer.Status == PaymentStatus.Cancelled)
                throw new InvalidOperationException("انتقال لغوشده قابل قطعی شدن نیست.");

            await ValidateAsync(transfer);

            var accounts = await _context.Accounts
                .Where(a => a.TenantId == tenantId &&
                            (a.Id == transfer.FromBankAccountId || a.Id == transfer.ToBankAccountId))
                .ToDictionaryAsync(a => a.Id);
            var fromAccount = accounts[transfer.FromBankAccountId];
            var toAccount = accounts[transfer.ToBankAccountId];
            var fromScope = fromAccount.BankOwnershipScope;
            var toScope = toAccount.BankOwnershipScope;

            if (fromScope is not (AccountingScope.Personal or AccountingScope.Business) ||
                toScope is not (AccountingScope.Personal or AccountingScope.Business))
                throw new InvalidOperationException("ابتدا مالکیت شخصی یا شرکتی هر دو حساب بانکی را در اطلاعات حساب مشخص کنید.");

            var crossesOwnership = fromScope != toScope;
            var lines = new List<TransactionLine>();

            if (crossesOwnership)
            {
                var ownerCurrent = await _context.Accounts
                    .FirstOrDefaultAsync(a => a.TenantId == tenantId &&
                                              a.Name == "جاری مالک" &&
                                              a.AccountType == AccountType.Payable);
                if (ownerCurrent == null)
                    ownerCurrent = await _systemAccounts.GetOrCreateAsync(tenantId, "جاری مالک", AccountType.Payable);

                lines.Add(new TransactionLine
                {
                    AccountId = transfer.ToBankAccountId,
                    AccountingScope = toScope,
                    Debit = transfer.Amount,
                    Description = $"دریافت انتقال شماره {transfer.Number}"
                });
                lines.Add(new TransactionLine
                {
                    AccountId = ownerCurrent.Id,
                    AccountingScope = toScope,
                    Credit = transfer.Amount,
                    Description = $"بدهی به مالک بابت انتقال به حساب {toAccount.Name}"
                });
                lines.Add(new TransactionLine
                {
                    AccountId = ownerCurrent.Id,
                    AccountingScope = fromScope,
                    Debit = transfer.Amount,
                    Description = $"طلب از مالک بابت انتقال از حساب {fromAccount.Name}"
                });
                if (transfer.BankFee > 0)
                {
                    var feeAccountId = await GetFeeExpenseAccountIdAsync(tenantId, transfer.PaymentMethod);
                    lines.Add(new TransactionLine
                    {
                        AccountId = feeAccountId,
                        AccountingScope = fromScope,
                        Debit = transfer.BankFee,
                        Description = $"کارمزد انتقال شماره {transfer.Number}"
                    });
                }
                lines.Add(new TransactionLine
                {
                    AccountId = transfer.FromBankAccountId,
                    AccountingScope = fromScope,
                    Credit = transfer.Amount + transfer.BankFee,
                    Description = $"انتقال وجه شماره {transfer.Number}"
                });
            }
            else
            {
                lines.Add(new TransactionLine
                {
                    AccountId = transfer.ToBankAccountId,
                    AccountingScope = fromScope,
                    Debit = transfer.Amount,
                    Description = $"دریافت انتقال شماره {transfer.Number}"
                });
                if (transfer.BankFee > 0)
                {
                    var feeAccountId = await GetFeeExpenseAccountIdAsync(tenantId, transfer.PaymentMethod);
                    lines.Add(new TransactionLine
                    {
                        AccountId = feeAccountId,
                        AccountingScope = fromScope,
                        Debit = transfer.BankFee,
                        Description = $"کارمزد انتقال شماره {transfer.Number}"
                    });
                }
                lines.Add(new TransactionLine
                {
                    AccountId = transfer.FromBankAccountId,
                    AccountingScope = fromScope,
                    Credit = transfer.Amount + transfer.BankFee,
                    Description = $"انتقال وجه شماره {transfer.Number}"
                });
            }

            var document = new Transaction
            {
                TenantId = tenantId,
                Number = 0,
                Date = transfer.Date,
                Description = $"انتقال بین حساب‌های بانکی شماره {transfer.Number}",
                Reference = transfer.Number.ToString(),
                IsPosted = true,
                ReferenceType = "BankAccountTransfer",
                ReferenceId = transfer.Id,
                Lines = lines
            };

            var saved = await _transactions.CreateAsync(document);
            transfer.TransactionId = saved.Id;
            transfer.Status = PaymentStatus.Posted;
            await _context.SaveChangesAsync();
        });

    public Task UnpostAsync(int id, int tenantId)
        => _context.ExecuteInTransactionAsync(async () =>
        {
            var transfer = await LoadAsync(id, tenantId);
            if (transfer.Status != PaymentStatus.Posted)
                throw new InvalidOperationException("فقط انتقال قطعی قابل برگشت است.");

            if (transfer.TransactionId.HasValue)
            {
                var transactionId = transfer.TransactionId.Value;
                if (await _context.Transactions.AnyAsync(x => x.Id == transactionId && x.TenantId == tenantId))
                    await _transactions.DeleteAsync(transactionId, tenantId);
                transfer.TransactionId = null;
            }

            transfer.Status = PaymentStatus.Draft;
            await _context.SaveChangesAsync();
        });

    public Task DeleteAsync(int id, int tenantId)
        => _context.ExecuteInTransactionAsync(async () =>
        {
            var transfer = await LoadAsync(id, tenantId);
            if (transfer.Status != PaymentStatus.Draft)
                throw new InvalidOperationException("برای حذف انتقال قطعی، ابتدا آن را به پیش‌نویس برگردانید.");
            _context.BankAccountTransfers.Remove(transfer);
            await _context.SaveChangesAsync();
        });

    private async Task<BankAccountTransfer> LoadAsync(int id, int tenantId)
        => await _context.BankAccountTransfers
            .FirstOrDefaultAsync(x => x.Id == id && x.TenantId == tenantId)
            ?? throw new InvalidOperationException("انتقال بانکی پیدا نشد.");

    private async Task ValidateAsync(BankAccountTransfer transfer)
    {
        if (transfer.Date == default)
            throw new InvalidOperationException("تاریخ انتقال الزامی است.");
        if (!Enum.IsDefined(transfer.PaymentMethod))
            throw new InvalidOperationException("روش پرداخت کارمزد معتبر نیست.");
        if (transfer.Amount <= 0 || !IsWhole(transfer.Amount))
            throw new InvalidOperationException("مبلغ انتقال باید عدد صحیح و بیشتر از صفر باشد.");
        if (transfer.BankFee < 0 || !IsWhole(transfer.BankFee))
            throw new InvalidOperationException("کارمزد باید عدد صحیح و غیرمنفی باشد.");
        if (transfer.FromBankAccountId == transfer.ToBankAccountId)
            throw new InvalidOperationException("حساب مبدأ و مقصد باید متفاوت باشند.");

        var accountIds = new[] { transfer.FromBankAccountId, transfer.ToBankAccountId };
        var validAccounts = await _context.Accounts.CountAsync(a =>
            a.TenantId == transfer.TenantId &&
            a.IsActive &&
            a.AccountType == AccountType.Bank &&
            accountIds.Contains(a.Id));
        if (validAccounts != 2)
            throw new InvalidOperationException("حساب مبدأ یا مقصد بانکی معتبر و فعال نیست.");

        if (transfer.BankFee > 0)
        {
            if (transfer.PaymentMethod == PaymentMethod.Cheque)
                throw new InvalidOperationException("برای انتقال با روش چک امکان ثبت کارمزد وجود ندارد.");
            await GetFeeExpenseAccountIdAsync(transfer.TenantId, transfer.PaymentMethod);
        }
    }

    private async Task<int> GetFeeExpenseAccountIdAsync(int tenantId, PaymentMethod method)
    {
        var setting = await _context.TenantPaymentSettings
            .FirstOrDefaultAsync(x => x.TenantId == tenantId);

        var accountId = setting is null ? null : method switch
        {
            PaymentMethod.Cash => setting.CashFeeExpenseAccountId,
            PaymentMethod.BankTransfer => setting.BankTransferFeeExpenseAccountId,
            PaymentMethod.Card => setting.CardFeeExpenseAccountId,
            PaymentMethod.Pos => setting.PosFeeExpenseAccountId,
            PaymentMethod.Internet => setting.InternetFeeExpenseAccountId,
            PaymentMethod.Other => setting.OtherFeeExpenseAccountId,
            _ => null
        };

        if (!accountId.HasValue)
            throw new InvalidOperationException("حساب هزینه کارمزد این روش پرداخت را در تنظیمات پرداخت شرکت مشخص کنید.");

        var valid = await _context.Accounts.AnyAsync(a =>
            a.Id == accountId.Value && a.TenantId == tenantId &&
            a.IsActive && a.AccountType == AccountType.Expense);
        if (!valid)
            throw new InvalidOperationException("حساب هزینه کارمزد انتخاب‌شده معتبر یا فعال نیست.");

        return accountId.Value;
    }

    private static bool IsWhole(decimal value) => decimal.Truncate(value) == value;
}
