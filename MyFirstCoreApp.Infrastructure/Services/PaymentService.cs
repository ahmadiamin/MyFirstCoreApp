using Microsoft.EntityFrameworkCore;
using MyFirstCoreApp.Application.Banking;
using MyFirstCoreApp.Application.Common.Interfaces;
using MyFirstCoreApp.Application.Common.Utilities;
using MyFirstCoreApp.Application.Interfaces;
using MyFirstCoreApp.Domain.Entities.Accounting;
using MyFirstCoreApp.Domain.Entities.Banking;
using MyFirstCoreApp.Domain.Enums;
using MyFirstCoreApp.Infrastructure.Persistence;
using System.Data;

namespace MyFirstCoreApp.Infrastructure.Services;

/// <summary>
/// قواعد این سرویس:
///  - هر عملیات چندمرحله‌ای (ثبت، قطعی، برگشت) داخل «یک تراکنش دیتابیس» است؛ یا همه انجام می‌شود یا هیچ.
///    تداخل هم‌زمانی روی فاکتور (PaidAmount) به پیام فارسی تبدیل می‌شود.
///  - سند حسابداری فقط از مسیر ITransactionService ساخته/حذف می‌شود (اعتبارسنجی و شماره‌گذاری مرکزی).
///  - اعتبارسنجی هنگام ثبت، ویرایش و «دوباره هنگام قطعی شدن» اجرا می‌شود
///    (چون وضعیت فاکتورها بین ثبت پیش‌نویس و قطعی شدن ممکن است عوض شده باشد).
///  - باقی‌مانده‌ی فاکتور فقط از InvoiceBalance محاسبه می‌شود.
/// </summary>
public class PaymentService : IPaymentService
{
    private const int MaxNumberingAttempts = 3;

    private readonly ApplicationDbContext _context;
    private readonly ITransactionService _transactionService;
    private readonly ISystemAccountService _systemAccounts;
    private readonly ICurrentUser _currentUser;

    public PaymentService(
        ApplicationDbContext context,
        ITransactionService transactionService,
        ISystemAccountService systemAccounts,
        ICurrentUser currentUser)
    {
        _context = context;
        _transactionService = transactionService;
        _systemAccounts = systemAccounts;
        _currentUser = currentUser;
    }

    // ============================================
    // شماره‌گذاری
    // ============================================

    public async Task<int> GetNextNumberAsync(int tenantId)
    {
        var maxNumber = await _context.Payments
            .IgnoreQueryFilters()
            .Where(p => p.TenantId == tenantId)
            .MaxAsync(p => (int?)p.Number) ?? 0;

        return maxNumber + 1;
    }

    // ============================================
    // ثبت
    // ============================================

    public Task<Payment> CreateAsync(Payment payment)
    {
        return _context.ExecuteInTransactionAsync(async () =>
        {
            NormalizeMethodFields(payment);
            await ValidateAsync(payment);

            payment.Status = PaymentStatus.Draft;
            payment.AllocatedAmount = payment.Allocations.Sum(a => a.Amount);
            foreach (var allocation in payment.Allocations)
                allocation.TenantId = payment.TenantId;

            var autoNumber = payment.Number == 0;

            // Number = 0 یعنی خودکار؛ در تداخل هم‌زمان با شماره‌ی بعدی دوباره تلاش می‌شود
            for (var attempt = 1; ; attempt++)
            {
                if (autoNumber)
                    payment.Number = await GetNextNumberAsync(payment.TenantId);

                _context.Payments.Add(payment);

                try
                {
                    await _context.SaveChangesAsync();
                    break;
                }
                catch (DbUpdateException ex) when (autoNumber && attempt < MaxNumberingAttempts && ex.IsDuplicateKey())
                {
                    DetachNew(payment);
                }
            }

            AddHistory(payment, null, PaymentStatus.Draft, "ایجاد پرداخت");
            await _context.SaveChangesAsync();

            return payment;
        });
    }

    // ============================================
    // ویرایش
    // ============================================

    public async Task UpdateAsync(Payment payment)
    {
        var existing = await LoadAsync(payment.Id, payment.TenantId);

        if (existing.Status != PaymentStatus.Draft)
            throw new InvalidOperationException("فقط پرداخت پیش‌نویس قابل ویرایش است.");

        NormalizeMethodFields(payment);
        await ValidateAsync(payment);

        // فقط فیلدهای مجاز (نه Number، Status، TransactionId و ...)
        existing.ChequeId = payment.ChequeId;
        existing.Date = payment.Date;
        existing.PaymentType = payment.PaymentType;
        existing.AccountingScope = payment.AccountingScope;
        existing.PaymentMethod = payment.PaymentMethod;
        existing.ContactId = payment.ContactId;
        existing.BankAccountId = payment.BankAccountId;
        existing.Amount = payment.Amount;
        existing.BankFee = payment.BankFee;
        existing.Reference = payment.Reference;
        existing.Description = payment.Description;
        existing.ImagePath = payment.ImagePath ?? existing.ImagePath;
        existing.AllocatedAmount = payment.Allocations.Sum(a => a.Amount);

        // جایگزینی تخصیص‌ها (شناسه‌های ورودی نادیده گرفته می‌شود)
        _context.PaymentAllocations.RemoveRange(existing.Allocations.ToList());

        foreach (var allocation in payment.Allocations)
        {
            existing.Allocations.Add(new PaymentAllocation
            {
                TenantId = existing.TenantId,
                InvoiceId = allocation.InvoiceId,
                Amount = allocation.Amount,
                Description = allocation.Description
            });
        }

        AddHistory(existing, PaymentStatus.Draft, PaymentStatus.Draft, "ویرایش پرداخت");
        await _context.SaveChangesAsync();
    }

    // ============================================
    // حذف (فقط پیش‌نویس)
    // ============================================

    public async Task DeleteAsync(int id, int tenantId)
    {
        var payment = await LoadAsync(id, tenantId, includeHistories: true);

        if (payment.Status != PaymentStatus.Draft)
            throw new InvalidOperationException("فقط پرداخت پیش‌نویس قابل حذف است.");

        // حذف واقعی را Interceptor به حذف نرم تبدیل می‌کند (DeletedAt/DeletedBy پر می‌شود)
        _context.PaymentAllocations.RemoveRange(payment.Allocations.ToList());
        _context.PaymentHistories.RemoveRange(payment.Histories.ToList());
        _context.Payments.Remove(payment);

        await _context.SaveChangesAsync();
    }

    // ============================================
    // قطعی
    // ============================================

    public Task PostAsync(int paymentId, int tenantId)
    {
        return _context.ExecuteInTransactionAsync(
            IsolationLevel.Serializable,
            async () =>
            {
            var payment = await LoadAsync(paymentId, tenantId);

            if (payment.Status == PaymentStatus.Posted)
                throw new InvalidOperationException("پرداخت قبلاً قطعی شده است.");

            if (payment.Status == PaymentStatus.Cancelled)
                throw new InvalidOperationException("پرداخت لغوشده قابل قطعی شدن نیست.");

            // وضعیت فاکتورها ممکن است بعد از ثبت پیش‌نویس عوض شده باشد
            await ValidateAsync(payment);

            // ۱. اعمال تخصیص‌ها روی فاکتورها
            // (PaidAmount توکن هم‌زمانی است؛ اگر کاربر دیگری هم‌زمان همین فاکتور را تغییر دهد،
            //  ExecuteInTransactionAsync آن را به پیام فارسی تبدیل می‌کند و همه‌چیز برمی‌گردد.)
            var invoiceIds = payment.Allocations.Select(a => a.InvoiceId).ToList();
            var invoices = await _context.Invoices
                .Where(i => i.TenantId == payment.TenantId && invoiceIds.Contains(i.Id))
                .ToDictionaryAsync(i => i.Id);

            foreach (var allocation in payment.Allocations)
                invoices[allocation.InvoiceId].PaidAmount += allocation.Amount;

            // ۲. سند خودکار (از مسیر مرکزی، با اعتبارسنجی و شماره‌گذاری).
            // پرداخت با روش چک سند ندارد: سند «ثبت چک» (و بعداً «پاس چک») را خودِ چک ساخته است؛
            // ساختن سند دوم، دریافتی/پرداختی را دو بار در دفتر می‌نشاند.
            if (!payment.ChequeId.HasValue)
            {
                var transaction = await BuildTransactionAsync(payment, tenantId);
                await _transactionService.CreateAsync(transaction);

                payment.TransactionId = transaction.Id;
            }

            payment.Status = PaymentStatus.Posted;

            AddHistory(payment, PaymentStatus.Draft, PaymentStatus.Posted, "قطعی شد");
            await _context.SaveChangesAsync();
        });
    }

    // ============================================
    // برگشت به پیش‌نویس
    // ============================================

    public Task UnpostAsync(int paymentId, int tenantId)
    {
        return _context.ExecuteInTransactionAsync(async () =>
        {
            var payment = await LoadAsync(paymentId, tenantId);

            if (payment.Status != PaymentStatus.Posted)
                throw new InvalidOperationException("پرداخت قطعی نیست.");

            // ۱. برگشت تخصیص‌ها
            var invoiceIds = payment.Allocations.Select(a => a.InvoiceId).ToList();
            var invoices = await _context.Invoices
                .Where(i => i.TenantId == tenantId && invoiceIds.Contains(i.Id))
                .ToDictionaryAsync(i => i.Id);

            foreach (var allocation in payment.Allocations)
            {
                if (!invoices.TryGetValue(allocation.InvoiceId, out var invoice))
                    continue;

                if (invoice.PaidAmount < allocation.Amount)
                {
                    throw new InvalidOperationException(
                        $"مبلغ پرداخت‌شده‌ی فاکتور {invoice.Number} با این تخصیص همخوانی ندارد؛ برگشت ممکن نیست.");
                }

                invoice.PaidAmount -= allocation.Amount;
            }

            // ۲. حذف سند خودکار
            if (payment.TransactionId.HasValue)
            {
                var transactionId = payment.TransactionId.Value;

                var exists = await _context.Transactions.AnyAsync(t => t.Id == transactionId);
                if (exists)
                    await _transactionService.DeleteAsync(transactionId, tenantId);

                payment.TransactionId = null;
            }

            payment.Status = PaymentStatus.Draft;

            AddHistory(payment, PaymentStatus.Posted, PaymentStatus.Draft, "برگشت به پیش‌نویس");
            await _context.SaveChangesAsync();
        });
    }

    // ============================================
    // اعتبارسنجی
    // ============================================

    private async Task ValidateAsync(Payment payment)
    {
        if (payment.Date == default)
            throw new InvalidOperationException("تاریخ پرداخت الزامی است.");

        if (payment.AccountingScope is not (AccountingScope.Personal or AccountingScope.Business))
            throw new InvalidOperationException("نوع فعالیت پرداخت یا دریافت باید شخصی یا شرکتی باشد.");

        if (payment.Allocations.Any() && payment.AccountingScope != AccountingScope.Business)
            throw new InvalidOperationException("پرداخت یا دریافت تخصیص‌یافته به فاکتورهای شرکت باید شرکتی باشد.");

        if (!Enum.IsDefined(payment.PaymentMethod))
            throw new InvalidOperationException("روش پرداخت معتبر نیست.");

        if (payment.Amount <= 0)
            throw new InvalidOperationException("مبلغ باید بیشتر از صفر باشد.");

        if (!IsWhole(payment.Amount))
            throw new InvalidOperationException("مبلغ باید عدد صحیح (ریال) باشد.");

        if (payment.BankFee < 0 || !IsWhole(payment.BankFee))
            throw new InvalidOperationException("کارمزد بانکی باید عدد صحیح و غیرمنفی (ریال) باشد.");

        if (payment.PaymentType == PaymentType.Received && payment.BankFee > 0)
            throw new InvalidOperationException("برای دریافت وجه، ثبت کارمزد بانکی در حال حاضر پشتیبانی نمی‌شود.");

        if (payment.PaymentMethod == PaymentMethod.Cheque && payment.BankFee > 0)
            throw new InvalidOperationException("برای روش پرداخت چک امکان ثبت کارمزد بانکی وجود ندارد.");

        if (payment.BankFee > 0)
            await GetFeeExpenseAccountIdAsync(payment.TenantId, payment.PaymentMethod);

        if (!payment.ContactId.HasValue)
            throw new InvalidOperationException("طرف حساب الزامی است.");

        if (!await _context.Contacts.AnyAsync(c =>
                c.Id == payment.ContactId.Value &&
                c.TenantId == payment.TenantId &&
                c.IsActive))
            throw new InvalidOperationException("طرف حساب معتبر یا فعال در شرکت جاری نیست.");

        await ValidateChequeAsync(payment);

        if (payment.BankAccountId.HasValue)
        {
            var bankAccount = await _context.Accounts
                .AsNoTracking()
                .Where(a => a.Id == payment.BankAccountId.Value &&
                            a.TenantId == payment.TenantId &&
                            a.IsActive &&
                            (a.AccountType == AccountType.Bank || a.AccountType == AccountType.Cash))
                .Select(a => new { a.BankOwnershipScope })
                .FirstOrDefaultAsync();

            if (bankAccount == null)
                throw new InvalidOperationException("حساب بانکی یا صندوق انتخاب‌شده معتبر و فعال در شرکت جاری نیست.");

            if (bankAccount.BankOwnershipScope is not (AccountingScope.Personal or AccountingScope.Business))
                throw new InvalidOperationException("ابتدا مالکیت شخصی یا شرکتی حساب بانکی انتخاب‌شده را در اطلاعات حساب مشخص کنید.");
        }

        var allocations = payment.Allocations.ToList();

        if (allocations.Count == 0)
            throw new InvalidOperationException("حداقل یک تخصیص به فاکتور لازم است.");

        if (allocations.Any(a => a.Amount <= 0 || !IsWhole(a.Amount)))
            throw new InvalidOperationException("مبلغ هر تخصیص باید عدد صحیح و بیشتر از صفر باشد.");

        if (allocations.GroupBy(a => a.InvoiceId).Any(g => g.Count() > 1))
            throw new InvalidOperationException("هر فاکتور فقط یک‌بار می‌تواند در یک پرداخت تخصیص داده شود.");

        var totalAllocated = allocations.Sum(a => a.Amount);
        if (totalAllocated > payment.Amount)
        {
            throw new InvalidOperationException(
                $"مجموع تخصیص ({totalAllocated:N0}) بیشتر از مبلغ پرداخت ({payment.Amount:N0}) است.");
        }

        var expectedType = payment.PaymentType == PaymentType.Received
            ? InvoiceType.Sale
            : InvoiceType.Purchase;

        var invoiceIds = allocations.Select(a => a.InvoiceId).ToList();
        var invoices = await _context.Invoices
            .AsNoTracking()
            .Where(i => invoiceIds.Contains(i.Id))
            .ToListAsync();

        foreach (var allocation in allocations)
        {
            var invoice = invoices.FirstOrDefault(i => i.Id == allocation.InvoiceId)
                ?? throw new InvalidOperationException("فاکتور پیدا نشد.");

            if (invoice.InvoiceType != expectedType)
                throw new InvalidOperationException($"فاکتور {invoice.Number} با نوع این پرداخت سازگار نیست.");

            if (invoice.ContactId != payment.ContactId)
                throw new InvalidOperationException($"فاکتور {invoice.Number} متعلق به این طرف حساب نیست.");

            if (invoice.Status != InvoiceStatus.Posted)
                throw new InvalidOperationException($"فاکتور {invoice.Number} قطعی نشده است.");

            var remaining = InvoiceBalance.Remaining(invoice);
            if (allocation.Amount > remaining)
            {
                throw new InvalidOperationException(
                    $"مبلغ تخصیص ({allocation.Amount:N0}) بیشتر از باقی‌مانده‌ی فاکتور {invoice.Number} ({remaining:N0}) است.");
            }
        }
    }

    /// <summary>
    /// روش «چک» حساب بانکی ندارد (پول هنوز در بانک نیست)؛ برای روش‌های دیگر هم ChequeId معنا ندارد.
    /// </summary>
    private static void NormalizeMethodFields(Payment payment)
    {
        if (payment.PaymentMethod == PaymentMethod.Cheque)
            payment.BankAccountId = null;
        else if (payment.ChequeId.HasValue)
            throw new InvalidOperationException("چک فقط برای پرداخت با روش «چک» قابل انتخاب است.");
    }

    /// <summary>
    /// پرداخت با روش چک باید به یک چک ثبت‌شده‌ی هم‌جهت، هم‌طرف‌حساب و هم‌مبلغ وصل شود
    /// و هر چک فقط در یک پرداخت استفاده شود.
    /// </summary>
    private async Task ValidateChequeAsync(Payment payment)
    {
        if (payment.PaymentMethod != PaymentMethod.Cheque)
            return;

        if (!payment.ChequeId.HasValue)
            throw new InvalidOperationException(
                "برای پرداخت با روش چک، یک چک ثبت‌شده انتخاب کنید. (چک را ابتدا در بخش «چک‌ها» ثبت کنید.)");

        var chequeId = payment.ChequeId.Value;

        var cheque = await _context.Cheques
            .AsNoTracking()
            .FirstOrDefaultAsync(c => c.Id == chequeId && c.TenantId == payment.TenantId)
            ?? throw new InvalidOperationException("چک انتخاب‌شده معتبر نیست.");

        if (cheque.InvoicePaymentApplied)
            throw new InvalidOperationException(
                "مبلغ این چک قبلاً مستقیماً در پرداختی فاکتور مرتبط اعمال شده است؛ ثبت پرداخت جداگانه باعث دوباره‌شماری می‌شود.");

        if (cheque.InvoiceId.HasValue &&
            !payment.Allocations.Any(a => a.InvoiceId == cheque.InvoiceId.Value))
        {
            throw new InvalidOperationException(
                "فاکتور تخصیص‌یافته در پرداخت با فاکتور مرتبط چک یکسان نیست.");
        }

        var expectedDirection = payment.PaymentType == PaymentType.Received
            ? ChequeDirection.Received
            : ChequeDirection.Issued;

        if (cheque.Direction != expectedDirection)
            throw new InvalidOperationException("جهت چک با نوع این پرداخت سازگار نیست.");

        if (cheque.ContactId != payment.ContactId)
            throw new InvalidOperationException("چک انتخاب‌شده متعلق به این طرف حساب نیست.");

        if (!ChequeRules.CanBePaymentSource(cheque.Status))
            throw new InvalidOperationException(
                "فقط چک در جریان، ارائه‌مجدد، پاس‌شده یا نقدشده قابل استفاده در پرداخت است.");

        if (cheque.Amount != payment.Amount)
            throw new InvalidOperationException(
                $"مبلغ پرداخت باید برابر مبلغ چک ({cheque.Amount:N0}) باشد.");

        var usedElsewhere = await _context.Payments.AnyAsync(p =>
            p.ChequeId == chequeId && p.Id != payment.Id && p.Status != PaymentStatus.Cancelled);

        if (usedElsewhere)
            throw new InvalidOperationException("این چک قبلاً در پرداخت دیگری استفاده شده است.");
    }

    private static bool IsWhole(decimal value) => decimal.Truncate(value) == value;

    // ============================================
    // سند حسابداری
    // ============================================

    private async Task<Transaction> BuildTransactionAsync(Payment payment, int tenantId)
    {
        if (payment.AccountingScope is not (AccountingScope.Personal or AccountingScope.Business))
            throw new InvalidOperationException("نوع فعالیت پرداخت یا دریافت باید شخصی یا شرکتی باشد.");

        var isReceived = payment.PaymentType == PaymentType.Received;

        var contactName = payment.ContactId.HasValue
            ? await _context.Contacts
                .Where(c => c.Id == payment.ContactId.Value)
                .Select(c => c.Name)
                .FirstOrDefaultAsync()
            : null;

        var title = isReceived ? "دریافت" : "پرداخت";
        var preposition = isReceived ? "از" : "به";
        var description = $"سند خودکار {title} شماره {payment.Number}";
        var lineDescription = $"{title} شماره {payment.Number}";

        if (!string.IsNullOrEmpty(contactName))
        {
            description += $" {preposition} {contactName}";
            lineDescription += $" {preposition} {contactName}";
        }

        if (!string.IsNullOrEmpty(payment.Reference))
            description += $" - مرجع: {payment.Reference}";

        var bankAccount = payment.BankAccountId.HasValue
            ? await _context.Accounts.FirstOrDefaultAsync(a =>
                a.Id == payment.BankAccountId.Value && a.TenantId == tenantId && a.IsActive &&
                    (a.AccountType == AccountType.Bank || a.AccountType == AccountType.Cash))
                ?? throw new InvalidOperationException("حساب بانکی یا صندوق انتخاب‌شده پیدا نشد.")
            : await _systemAccounts.GetOrCreateAsync(tenantId, "بانک", AccountType.Bank);

        var bankAccountId = bankAccount.Id;
        var bankScope = payment.BankAccountId.HasValue ? bankAccount.BankOwnershipScope : payment.AccountingScope;
        if (payment.BankAccountId.HasValue && bankScope is not (AccountingScope.Personal or AccountingScope.Business))
            throw new InvalidOperationException("ابتدا مالکیت شخصی یا شرکتی حساب بانکی انتخاب‌شده را در اطلاعات حساب مشخص کنید.");
        var crossesOwnership = (bankScope is AccountingScope.Personal or AccountingScope.Business)
            && bankScope != payment.AccountingScope;
        var lines = new List<TransactionLine>();

        if (isReceived)
        {
            var receivable = await _systemAccounts.GetOrCreateAsync(tenantId, "دریافتنی", AccountType.Receivable);
            lines.Add(new TransactionLine
            {
                AccountId = receivable.Id,
                AccountingScope = payment.AccountingScope,
                ContactId = payment.ContactId,
                Credit = payment.Amount,
                Description = lineDescription
            });

            if (crossesOwnership)
            {
                var ownerCurrent = await _systemAccounts.GetOrCreateAsync(tenantId, "جاری مالک", AccountType.Payable);
                lines.Add(new TransactionLine
                {
                    AccountId = ownerCurrent.Id,
                    AccountingScope = payment.AccountingScope,
                    Debit = payment.Amount,
                    Description = $"طلب {ScopeLabel(payment.AccountingScope)} از مالک بابت دریافت شماره {payment.Number}"
                });
                lines.Add(new TransactionLine
                {
                    AccountId = bankAccountId,
                    AccountingScope = bankScope,
                    Debit = payment.Amount,
                    Description = lineDescription
                });
                lines.Add(new TransactionLine
                {
                    AccountId = ownerCurrent.Id,
                    AccountingScope = bankScope,
                    Credit = payment.Amount,
                    Description = $"بدهی مالک به {ScopeLabel(bankScope)} بابت دریافت شماره {payment.Number}"
                });
            }
            else
            {
                lines.Add(new TransactionLine
                {
                    AccountId = bankAccountId,
                    AccountingScope = payment.AccountingScope,
                    Debit = payment.Amount,
                    Description = lineDescription
                });
            }
        }
        else
        {
            var payable = await _systemAccounts.GetOrCreateAsync(tenantId, "پرداختنی", AccountType.Payable);
            lines.Add(new TransactionLine
            {
                AccountId = payable.Id,
                AccountingScope = payment.AccountingScope,
                ContactId = payment.ContactId,
                Debit = payment.Amount,
                Description = lineDescription
            });

            if (payment.BankFee > 0)
            {
                var feeExpenseAccountId = await GetFeeExpenseAccountIdAsync(tenantId, payment.PaymentMethod);
                lines.Add(new TransactionLine
                {
                    AccountId = feeExpenseAccountId,
                    AccountingScope = payment.AccountingScope,
                    Debit = payment.BankFee,
                    Description = $"کارمزد بانکی پرداخت شماره {payment.Number}"
                });
            }

            if (crossesOwnership)
            {
                var ownerCurrent = await _systemAccounts.GetOrCreateAsync(tenantId, "جاری مالک", AccountType.Payable);
                lines.Add(new TransactionLine
                {
                    AccountId = ownerCurrent.Id,
                    AccountingScope = payment.AccountingScope,
                    Credit = payment.Amount + payment.BankFee,
                    Description = $"بدهی {ScopeLabel(payment.AccountingScope)} به مالک بابت پرداخت شماره {payment.Number}"
                });
                lines.Add(new TransactionLine
                {
                    AccountId = ownerCurrent.Id,
                    AccountingScope = bankScope,
                    Debit = payment.Amount + payment.BankFee,
                    Description = $"طلب مالک از {ScopeLabel(bankScope)} بابت پرداخت شماره {payment.Number}"
                });
                lines.Add(new TransactionLine
                {
                    AccountId = bankAccountId,
                    AccountingScope = bankScope,
                    Credit = payment.Amount + payment.BankFee,
                    Description = lineDescription
                });
            }
            else
            {
                lines.Add(new TransactionLine
                {
                    AccountId = bankAccountId,
                    AccountingScope = payment.AccountingScope,
                    Credit = payment.Amount + payment.BankFee,
                    Description = lineDescription
                });
            }
        }

        return new Transaction
        {
            TenantId = tenantId,
            Number = 0, // شماره‌گذاری خودکار در TransactionService
            Date = payment.Date,
            Description = description,
            Reference = payment.Number.ToString(),
            IsPosted = true,
            ReferenceType = "Payment",
            ReferenceId = payment.Id,
            Lines = lines
        };
    }

    private static string ScopeLabel(AccountingScope scope)
        => scope == AccountingScope.Personal ? "شخصی" : "شرکت";

    // ============================================
    // Helpers
    // ============================================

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
            throw new InvalidOperationException("حساب هزینه کارمزد این روش پرداخت را ابتدا در تنظیمات پرداخت شرکت مشخص کنید.");

        var valid = await _context.Accounts.AnyAsync(a =>
            a.Id == accountId.Value &&
            a.TenantId == tenantId &&
            a.AccountType == AccountType.Expense &&
            a.IsActive);

        if (!valid)
            throw new InvalidOperationException("حساب هزینه کارمزد انتخاب‌شده معتبر یا فعال نیست.");

        return accountId.Value;
    }

    private async Task<Payment> LoadAsync(int id, int tenantId, bool includeHistories = false)
    {
        var query = _context.Payments.Include(p => p.Allocations).AsQueryable();

        if (includeHistories)
            query = query.Include(p => p.Histories);

        var payment = await query.FirstOrDefaultAsync(p => p.Id == id && p.TenantId == tenantId);

        return payment ?? throw new InvalidOperationException("پرداخت پیدا نشد.");
    }

    private void AddHistory(Payment payment, PaymentStatus? from, PaymentStatus to, string description)
    {
        _context.PaymentHistories.Add(new PaymentHistory
        {
            TenantId = payment.TenantId,
            PaymentId = payment.Id,
            FromStatus = from,
            ToStatus = to,
            Description = description,
            Date = DateTime.UtcNow,
            UserId = _currentUser.UserId
        });
    }

    private void DetachNew(Payment payment)
    {
        foreach (var allocation in payment.Allocations)
            _context.Entry(allocation).State = EntityState.Detached;

        _context.Entry(payment).State = EntityState.Detached;
    }
}
