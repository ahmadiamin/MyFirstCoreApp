using System.Data;
using Microsoft.EntityFrameworkCore;
using MyFirstCoreApp.Application.Common.Utilities;
using MyFirstCoreApp.Application.Banking;
using MyFirstCoreApp.Application.Interfaces;
using MyFirstCoreApp.Domain.Entities.Accounting;
using MyFirstCoreApp.Domain.Entities.Banking;
using MyFirstCoreApp.Domain.Enums;
using MyFirstCoreApp.Infrastructure.Persistence;

namespace MyFirstCoreApp.Infrastructure.Services;

public sealed class BankFinancingService : IBankFinancingService
{
    private const string DisbursementReferenceType = "BankFinancing";
    private const string PaymentReferenceType = "BankFinancingPayment";
    private readonly ApplicationDbContext _context;
    private readonly ITransactionService _transactions;
    private readonly ISystemAccountService _systemAccounts;

    public BankFinancingService(ApplicationDbContext context, ITransactionService transactions, ISystemAccountService systemAccounts)
    {
        _context = context;
        _transactions = transactions;
        _systemAccounts = systemAccounts;
    }

    public Task<BankFinancing> CreateAsync(CreateBankFinancingRequest request, int tenantId)
        => _context.ExecuteInTransactionAsync(async () =>
        {
            ValidateAmount(request.OriginalPrincipalAmount, "اصل تسهیلات");
            if (string.IsNullOrWhiteSpace(request.Title))
                throw new InvalidOperationException("عنوان تسهیلات الزامی است.");
            if (request.ContractDate == default || request.DisbursementDate == default)
                throw new InvalidOperationException("تاریخ قرارداد و دریافت تسهیلات الزامی است.");
            if (request.DisbursementDate < request.ContractDate)
                throw new InvalidOperationException("تاریخ دریافت تسهیلات نمی‌تواند قبل از تاریخ قرارداد باشد.");

            await RequireAccountAsync(request.DisbursementAccountId, tenantId, AccountType.Bank, AccountType.Cash);
            await RequireAccountAsync(request.LiabilityAccountId, tenantId, AccountType.Payable);
            if (request.DisbursementAccountId == request.LiabilityAccountId)
                throw new InvalidOperationException("حساب دریافت وجه و حساب بدهی تسهیلات باید متفاوت باشند.");
            if (request.InterestExpenseAccountId.HasValue)
                await RequireAccountAsync(request.InterestExpenseAccountId.Value, tenantId, AccountType.Expense);
            if (request.LateFeeExpenseAccountId.HasValue)
                await RequireAccountAsync(request.LateFeeExpenseAccountId.Value, tenantId, AccountType.Expense);
            if (request.BankContactId.HasValue &&
                !await _context.Contacts.AnyAsync(x => x.Id == request.BankContactId && x.TenantId == tenantId))
                throw new InvalidOperationException("بانک انتخاب‌شده معتبر نیست.");

            var financing = new BankFinancing
            {
                TenantId = tenantId,
                Title = request.Title.Trim(),
                ContractNumber = Clean(request.ContractNumber),
                BankContactId = request.BankContactId,
                ContractDate = request.ContractDate,
                DisbursementDate = request.DisbursementDate,
                OriginalPrincipalAmount = request.OriginalPrincipalAmount,
                DisbursementAccountId = request.DisbursementAccountId,
                LiabilityAccountId = request.LiabilityAccountId,
                InterestExpenseAccountId = request.InterestExpenseAccountId,
                LateFeeExpenseAccountId = request.LateFeeExpenseAccountId,
                Description = Clean(request.Description)
            };
            _context.BankFinancings.Add(financing);
            await _context.SaveChangesAsync();

            var disbursementAccount = await _context.Accounts.FirstAsync(a =>
                a.Id == financing.DisbursementAccountId && a.TenantId == tenantId);
            var disbursementScope = disbursementAccount.BankOwnershipScope;
            if (disbursementScope is not (AccountingScope.Personal or AccountingScope.Business))
                throw new InvalidOperationException("ابتدا مالکیت شخصی یا شرکتی حساب دریافت تسهیلات را مشخص کنید.");

            var disbursementLines = new List<TransactionLine>();
            if (disbursementScope == AccountingScope.Personal)
            {
                disbursementLines.Add(new TransactionLine
                {
                    AccountingScope = AccountingScope.Personal,
                    AccountId = financing.DisbursementAccountId,
                    Debit = financing.OriginalPrincipalAmount
                });
                disbursementLines.Add(new TransactionLine
                {
                    AccountingScope = AccountingScope.Personal,
                    AccountId = financing.LiabilityAccountId,
                    Credit = financing.OriginalPrincipalAmount
                });
            }
            else
            {
                var ownerCurrent = await _systemAccounts.GetOrCreateAsync(tenantId, "جاری مالک", AccountType.Payable);
                disbursementLines.Add(new TransactionLine
                {
                    AccountingScope = AccountingScope.Business,
                    AccountId = financing.DisbursementAccountId,
                    Debit = financing.OriginalPrincipalAmount
                });
                disbursementLines.Add(new TransactionLine
                {
                    AccountingScope = AccountingScope.Business,
                    AccountId = ownerCurrent.Id,
                    Credit = financing.OriginalPrincipalAmount,
                    Description = "وجه تسهیلات شخصی واریزشده به حساب شرکت"
                });
                disbursementLines.Add(new TransactionLine
                {
                    AccountingScope = AccountingScope.Personal,
                    AccountId = ownerCurrent.Id,
                    Debit = financing.OriginalPrincipalAmount,
                    Description = "طلب مالک بابت واریز تسهیلات شخصی به شرکت"
                });
                disbursementLines.Add(new TransactionLine
                {
                    AccountingScope = AccountingScope.Personal,
                    AccountId = financing.LiabilityAccountId,
                    Credit = financing.OriginalPrincipalAmount
                });
            }

            var document = NewDocument(tenantId, request.DisbursementDate,
                $"دریافت تسهیلات بانکی: {financing.Title}", DisbursementReferenceType, financing.Id,
                disbursementLines);
            var saved = await _transactions.CreateAsync(document);
            financing.DisbursementTransactionId = saved.Id;
            await _context.SaveChangesAsync();
            return financing;
        });

    public Task UpdateExpenseAccountsAsync(
        int financingId, UpdateBankFinancingExpenseAccountsRequest request, int tenantId)
        => _context.ExecuteInTransactionAsync(async () =>
        {
            var financing = await GetFinancingAsync(financingId, tenantId);
            if (request.InterestExpenseAccountId.HasValue)
                await RequireAccountAsync(request.InterestExpenseAccountId.Value, tenantId, AccountType.Expense);
            if (request.LateFeeExpenseAccountId.HasValue)
                await RequireAccountAsync(request.LateFeeExpenseAccountId.Value, tenantId, AccountType.Expense);
            financing.InterestExpenseAccountId = request.InterestExpenseAccountId;
            financing.LateFeeExpenseAccountId = request.LateFeeExpenseAccountId;
            await _context.SaveChangesAsync();
        });

    public Task<BankFinancingInstallment> AddInstallmentAsync(
        int financingId, AddBankFinancingInstallmentRequest request, int tenantId)
        => _context.ExecuteInTransactionAsync(async () =>
        {
            var financing = await GetFinancingAsync(financingId, tenantId);
            if (financing.IsClosed) throw new InvalidOperationException("تسهیلات بسته شده و امکان افزودن قسط ندارد.");
            if (request.InstallmentNumber <= 0) throw new InvalidOperationException("شماره قسط باید بیشتر از صفر باشد.");
            ValidateAmount(request.Amount, "مبلغ قسط");
            ValidateOptionalAmount(request.PrincipalAmount, "اصل قسط");
            ValidateOptionalAmount(request.InterestAmount, "سود قسط");
            ValidateNonNegative(request.LateFeeAmount, "جریمه");
            if (request.DueDate == default) throw new InvalidOperationException("تاریخ سررسید الزامی است.");
            if (request.DueDate < financing.ContractDate) throw new InvalidOperationException("سررسید قسط نمی‌تواند قبل از تاریخ قرارداد باشد.");
            if (request.PrincipalAmount.HasValue && request.InterestAmount.HasValue &&
                request.PrincipalAmount.Value + request.InterestAmount.Value > request.Amount)
                throw new InvalidOperationException("جمع اصل و سود نمی‌تواند بیشتر از مبلغ کل قسط باشد.");
            // ممکن است رکوردی با همین شماره از قبل به‌صورت Soft Delete باقی مانده باشد.
            // ابتدا فقط رکورد همان مستأجر/تسهیلات/شماره را بررسی و در صورت نداشتن سابقه
            // تخصیص پرداخت، فیزیکی پاک می‌کنیم تا ایندکس یکتا مانع ثبت مجدد نشود.
            var previousInstallment = await _context.BankFinancingInstallments
                .IgnoreQueryFilters()
                .FirstOrDefaultAsync(x =>
                    x.TenantId == tenantId &&
                    x.BankFinancingId == financingId &&
                    x.InstallmentNumber == request.InstallmentNumber);

            if (previousInstallment != null)
            {
                // فقط پرداخت‌هایی سابقه‌ی معتبر محسوب می‌شوند که خود پرداخت هنوز حذف نرم
                // نشده و لغو هم نشده باشد. تخصیص‌های باقی‌مانده از پرداخت‌های حذف‌شده/لغوشده
                // نباید مانع استفاده‌ی مجدد از شماره قسط شوند.
                var previousAllocations = await _context.BankFinancingPaymentAllocations
                    .IgnoreQueryFilters()
                    .Where(a => a.TenantId == tenantId &&
                        a.BankFinancingInstallmentId == previousInstallment.Id)
                    .Select(a => new
                    {
                        a.Id,
                        PaymentIsDeleted = a.BankFinancingPayment.IsDeleted,
                        PaymentStatus = a.BankFinancingPayment.Status
                    })
                    .ToListAsync();

                if (previousAllocations.Any(a =>
                    !a.PaymentIsDeleted &&
                    a.PaymentStatus != BankFinancingPaymentStatus.Cancelled))
                    throw new InvalidOperationException("برای این شماره قسط پرداخت فعال وجود دارد؛ ابتدا آن پرداخت را تعیین تکلیف کنید.");

                // پاک‌سازی فیزیکی تخصیص‌های یتیمِ پرداخت‌های حذف‌شده یا لغوشده؛
                // دامنه‌ی حذف به همین مستأجر و همین قسط محدود است.
                var staleAllocationIds = previousAllocations.Select(a => a.Id).ToList();
                if (staleAllocationIds.Count > 0)
                {
                    await _context.BankFinancingPaymentAllocations
                        .IgnoreQueryFilters()
                        .Where(a => a.TenantId == tenantId &&
                            a.BankFinancingInstallmentId == previousInstallment.Id &&
                            staleAllocationIds.Contains(a.Id))
                        .ExecuteDeleteAsync();
                }

                await _context.BankFinancingInstallments
                    .IgnoreQueryFilters()
                    .Where(x => x.Id == previousInstallment.Id &&
                        x.TenantId == tenantId &&
                        x.BankFinancingId == financingId)
                    .ExecuteDeleteAsync();
            }

            var installment = new BankFinancingInstallment
            {
                TenantId = tenantId,
                BankFinancingId = financingId,
                InstallmentNumber = request.InstallmentNumber,
                DueDate = request.DueDate,
                Amount = request.Amount,
                PrincipalAmount = request.PrincipalAmount,
                InterestAmount = request.InterestAmount,
                LateFeeAmount = request.LateFeeAmount,
                Notes = Clean(request.Notes),
                IsGenerated = false
            };
            _context.BankFinancingInstallments.Add(installment);
            await _context.SaveChangesAsync();
            return installment;
        });

    public Task<int> GenerateInstallmentsAsync(
        int financingId, int sourceInstallmentId, int count, int intervalMonths, int tenantId)
        => _context.ExecuteInTransactionAsync(IsolationLevel.Serializable, async () =>
        {
            var financing = await GetFinancingAsync(financingId, tenantId);
            if (financing.IsClosed)
                throw new InvalidOperationException("تسهیلات بسته شده و امکان ایجاد قسط ندارد.");
            if (count < 1 || count > 120)
                throw new InvalidOperationException("تعداد اقساط باید بین ۱ تا ۱۲۰ باشد.");
            if (intervalMonths < 1 || intervalMonths > 12)
                throw new InvalidOperationException("فاصله ماهانه باید بین ۱ تا ۱۲ باشد.");

            var source = await _context.BankFinancingInstallments.FirstOrDefaultAsync(x =>
                x.Id == sourceInstallmentId && x.BankFinancingId == financingId && x.TenantId == tenantId)
                ?? throw new InvalidOperationException("قسط مبنا پیدا نشد.");

            // اقساط حذف‌نرمی که هیچ پرداخت فعالی ندارند، دیگر نباید شماره را اشغال کنند.
            // اقساطی که پرداخت فعال دارند حفظ می‌شوند تا سابقه مالی آن‌ها آسیب نبیند.
            var deletedInstallmentIds = await _context.BankFinancingInstallments
                .IgnoreQueryFilters()
                .Where(x => x.TenantId == tenantId &&
                    x.BankFinancingId == financingId &&
                    x.IsDeleted)
                .Select(x => x.Id)
                .ToListAsync();

            var reusableDeletedIds = new List<int>();
            foreach (var deletedId in deletedInstallmentIds)
            {
                var hasActivePayment = await _context.BankFinancingPaymentAllocations
                    .IgnoreQueryFilters()
                    .AnyAsync(a => a.TenantId == tenantId &&
                        a.BankFinancingInstallmentId == deletedId &&
                        !a.BankFinancingPayment.IsDeleted &&
                        a.BankFinancingPayment.Status != BankFinancingPaymentStatus.Cancelled);

                if (!hasActivePayment)
                    reusableDeletedIds.Add(deletedId);
            }

            if (reusableDeletedIds.Count > 0)
            {
                // تخصیص‌های باقی‌مانده از پرداخت حذف‌شده/لغوشده را فقط برای همین اقساط پاک می‌کنیم.
                await _context.BankFinancingPaymentAllocations
                    .IgnoreQueryFilters()
                    .Where(a => a.TenantId == tenantId &&
                        reusableDeletedIds.Contains(a.BankFinancingInstallmentId))
                    .ExecuteDeleteAsync();

                await _context.BankFinancingInstallments
                    .IgnoreQueryFilters()
                    .Where(x => x.TenantId == tenantId &&
                        x.BankFinancingId == financingId &&
                        reusableDeletedIds.Contains(x.Id))
                    .ExecuteDeleteAsync();
            }

            // شماره‌های اقساط فعال مبنای ادامه هستند؛ شماره‌های رزروشده توسط
            // اقساط حذف‌نرمی که پرداخت فعال دارند نیز در مجموعه اشغال‌شده می‌مانند.
            var lastActiveNumber = await _context.BankFinancingInstallments
                .IgnoreQueryFilters()
                .Where(x => x.TenantId == tenantId &&
                    x.BankFinancingId == financingId &&
                    !x.IsDeleted)
                .Select(x => (int?)x.InstallmentNumber)
                .MaxAsync() ?? 0;

            var occupiedNumbers = (await _context.BankFinancingInstallments
                .IgnoreQueryFilters()
                .Where(x => x.TenantId == tenantId && x.BankFinancingId == financingId)
                .Select(x => x.InstallmentNumber)
                .ToListAsync())
                .ToHashSet();

            var nextNumber = checked(lastActiveNumber + 1);

            for (var index = 1; index <= count; index++)
            {
                while (occupiedNumbers.Contains(nextNumber))
                    nextNumber = checked(nextNumber + 1);

                var dueDate = PersianDate.AddMonths(source.DueDate, checked(index * intervalMonths));
                if (dueDate < financing.ContractDate)
                    throw new InvalidOperationException("سررسید قسط تولیدشده نمی‌تواند قبل از تاریخ قرارداد باشد.");

                _context.BankFinancingInstallments.Add(new BankFinancingInstallment
                {
                    TenantId = tenantId,
                    BankFinancingId = financingId,
                    InstallmentNumber = nextNumber,
                    DueDate = dueDate,
                    Amount = source.Amount,
                    PrincipalAmount = source.PrincipalAmount,
                    InterestAmount = source.InterestAmount,
                    LateFeeAmount = source.LateFeeAmount,
                    Notes = source.Notes,
                    IsGenerated = true
                });

                occupiedNumbers.Add(nextNumber);
                nextNumber = checked(nextNumber + 1);
            }

            await _context.SaveChangesAsync();
            return count;
        });

    public Task UpdateInstallmentAsync(
        int financingId, int installmentId, AddBankFinancingInstallmentRequest request, int tenantId)
        => _context.ExecuteInTransactionAsync(async () =>
        {
            var financing = await GetFinancingAsync(financingId, tenantId);
            if (financing.IsClosed) throw new InvalidOperationException("تسهیلات بسته شده و امکان ویرایش قسط ندارد.");

            var installment = await _context.BankFinancingInstallments.FirstOrDefaultAsync(x =>
                x.Id == installmentId && x.BankFinancingId == financingId && x.TenantId == tenantId)
                ?? throw new InvalidOperationException("قسط موردنظر پیدا نشد.");

            if (await _context.BankFinancingPaymentAllocations.AnyAsync(x =>
                x.TenantId == tenantId && x.BankFinancingInstallmentId == installmentId &&
                x.BankFinancingPayment.Status != BankFinancingPaymentStatus.Cancelled))
                throw new InvalidOperationException("این قسط سابقه پرداخت فعال دارد و امکان ویرایش آن وجود ندارد.");

            if (request.InstallmentNumber <= 0) throw new InvalidOperationException("شماره قسط باید بیشتر از صفر باشد.");
            ValidateAmount(request.Amount, "مبلغ قسط");
            ValidateOptionalAmount(request.PrincipalAmount, "اصل قسط");
            ValidateOptionalAmount(request.InterestAmount, "سود قسط");
            ValidateNonNegative(request.LateFeeAmount, "جریمه");
            if (request.DueDate == default) throw new InvalidOperationException("تاریخ سررسید الزامی است.");
            if (request.DueDate < financing.ContractDate) throw new InvalidOperationException("سررسید قسط نمی‌تواند قبل از تاریخ قرارداد باشد.");
            if (request.PrincipalAmount.HasValue && request.InterestAmount.HasValue &&
                request.PrincipalAmount.Value + request.InterestAmount.Value > request.Amount)
                throw new InvalidOperationException("جمع اصل و سود نمی‌تواند بیشتر از مبلغ کل قسط باشد.");
            if (await _context.BankFinancingInstallments.AnyAsync(x =>
                x.TenantId == tenantId && x.BankFinancingId == financingId &&
                x.Id != installmentId && x.InstallmentNumber == request.InstallmentNumber))
                throw new InvalidOperationException("این شماره قسط قبلاً ثبت شده است.");

            installment.InstallmentNumber = request.InstallmentNumber;
            installment.DueDate = request.DueDate;
            installment.Amount = request.Amount;
            installment.PrincipalAmount = request.PrincipalAmount;
            installment.InterestAmount = request.InterestAmount;
            installment.LateFeeAmount = request.LateFeeAmount;
            installment.Notes = Clean(request.Notes);
            await _context.SaveChangesAsync();
        });

    public Task DeleteInstallmentAsync(int financingId, int installmentId, int tenantId)
        => _context.ExecuteInTransactionAsync(async () =>
        {
            var installment = await _context.BankFinancingInstallments.FirstOrDefaultAsync(x =>
                x.Id == installmentId && x.BankFinancingId == financingId && x.TenantId == tenantId)
                ?? throw new InvalidOperationException("قسط موردنظر پیدا نشد.");

            if (await _context.BankFinancingPaymentAllocations.AnyAsync(x =>
                x.TenantId == tenantId && x.BankFinancingInstallmentId == installmentId &&
                x.BankFinancingPayment.Status != BankFinancingPaymentStatus.Cancelled))
                throw new InvalidOperationException("این قسط سابقه پرداخت فعال دارد و امکان حذف آن وجود ندارد.");

            // پاک‌سازی پرداخت‌های لغوشده‌ی قدیمی با حذف مستقیم وابستگی‌ها؛
            // از بارگذاری/قطع رابطه‌ی اجباری BankFinancingPayment در ChangeTracker جلوگیری می‌شود.
            var cancelledPaymentIds = await _context.BankFinancingPayments.AsNoTracking()
                .Where(p => p.TenantId == tenantId &&
                    p.BankFinancingId == financingId &&
                    p.Status == BankFinancingPaymentStatus.Cancelled &&
                    p.Allocations.Any(a => a.BankFinancingInstallmentId == installmentId))
                .Select(p => p.Id)
                .ToListAsync();
            if (cancelledPaymentIds.Count > 0)
            {
                await _context.BankFinancingPaymentAllocations
                    .Where(a => a.TenantId == tenantId && cancelledPaymentIds.Contains(a.BankFinancingPaymentId))
                    .ExecuteDeleteAsync();
                await _context.BankFinancingPayments
                    .Where(p => p.TenantId == tenantId && cancelledPaymentIds.Contains(p.Id))
                    .ExecuteDeleteAsync();
            }

            // شماره قسط در ایندکس یکتا نگهداری می‌شود؛ حذف منطقی باعث می‌شود
            // شماره حذف‌شده همچنان قابل استفاده نباشد. حذف فیزیکی فقط برای همین قسط
            // و با محدودیت صریح Tenant انجام می‌شود.
            await _context.BankFinancingInstallments
                .IgnoreQueryFilters()
                .Where(x => x.Id == installmentId &&
                    x.TenantId == tenantId &&
                    x.BankFinancingId == financingId)
                .ExecuteDeleteAsync();
        });

    public Task<int> DeleteAllInstallmentsAsync(int financingId, int tenantId)
        => _context.ExecuteInTransactionAsync(async () =>
        {
            _ = await GetFinancingAsync(financingId, tenantId);

            // شناسه اقساط همین تسهیلات را مستقل از وضعیت Soft Delete دریافت می‌کنیم.
            var installmentIds = await _context.BankFinancingInstallments
                .IgnoreQueryFilters()
                .Where(x => x.TenantId == tenantId && x.BankFinancingId == financingId)
                .Select(x => x.Id)
                .ToListAsync();

            if (installmentIds.Count == 0)
                return 0;

            // پرداخت فعال حتی اگر تخصیص آن Soft Delete شده باشد، سابقه مالی محسوب می‌شود
            // و نباید با حذف گروهی اقساط از بین برود.
            var hasActivePayments = await _context.BankFinancingPaymentAllocations
                .IgnoreQueryFilters()
                .AnyAsync(a => a.TenantId == tenantId &&
                    installmentIds.Contains(a.BankFinancingInstallmentId) &&
                    !a.BankFinancingPayment.IsDeleted &&
                    a.BankFinancingPayment.TenantId == tenantId &&
                    a.BankFinancingPayment.BankFinancingId == financingId &&
                    a.BankFinancingPayment.Status != BankFinancingPaymentStatus.Cancelled);
            if (hasActivePayments)
                throw new InvalidOperationException("حداقل یکی از اقساط سابقه پرداخت فعال دارد؛ برای جلوگیری از حذف اطلاعات مالی، حذف گروهی اقساط امکان‌پذیر نیست.");

            // ممکن است تخصیص‌ها به پرداخت حذف‌شده/لغوشده متصل باشند یا به‌صورت
            // باقی‌مانده‌ی یتیم در جدول مانده باشند. چون هیچ پرداخت فعالی وجود ندارد،
            // تمام تخصیص‌های متصل به همین اقساط را حذف می‌کنیم تا FK آزاد شود.
            await _context.BankFinancingPaymentAllocations
                .IgnoreQueryFilters()
                .Where(a => a.TenantId == tenantId &&
                    installmentIds.Contains(a.BankFinancingInstallmentId))
                .ExecuteDeleteAsync();

            // پرداخت‌های غیر‌فعال همین تسهیلات را نیز پاک می‌کنیم؛ ممکن است پرداخت
            // بدون تخصیص باقی مانده باشد. ابتدا وابستگی‌ها پاک شده‌اند.
            var inactivePaymentIds = await _context.BankFinancingPayments
                .IgnoreQueryFilters()
                .AsNoTracking()
                .Where(p => p.TenantId == tenantId &&
                    p.BankFinancingId == financingId &&
                    (p.IsDeleted || p.Status == BankFinancingPaymentStatus.Cancelled))
                .Select(p => p.Id)
                .ToListAsync();

            if (inactivePaymentIds.Count > 0)
            {
                await _context.BankFinancingPayments
                    .IgnoreQueryFilters()
                    .Where(p => p.TenantId == tenantId &&
                        p.BankFinancingId == financingId &&
                        inactivePaymentIds.Contains(p.Id))
                    .ExecuteDeleteAsync();
            }

            // اکنون وابستگی‌های FK پاک شده‌اند و می‌توان اقساط همین تسهیلات را حذف کرد.
            return await _context.BankFinancingInstallments
                .IgnoreQueryFilters()
                .Where(x => x.TenantId == tenantId &&
                    x.BankFinancingId == financingId &&
                    installmentIds.Contains(x.Id))
                .ExecuteDeleteAsync();
        });

    public Task DeleteFinancingAsync(int financingId, int tenantId)
        => _context.ExecuteInTransactionAsync(async () =>
        {
            var financing = await GetFinancingAsync(financingId, tenantId);
            if (await _context.BankFinancingInstallments.AnyAsync(x =>
                x.TenantId == tenantId && x.BankFinancingId == financingId))
                throw new InvalidOperationException("ابتدا باید تمام اقساط تسهیلات را حذف کنید.");

            if (await _context.BankFinancingPayments.AnyAsync(x =>
                x.TenantId == tenantId && x.BankFinancingId == financingId &&
                x.Status != BankFinancingPaymentStatus.Cancelled))
                throw new InvalidOperationException("این تسهیلات سابقه پرداخت فعال دارد و امکان حذف آن وجود ندارد.");

            // پرداخت‌های لغوشده‌ی باقی‌مانده را بدون ردیابی Entity حذف می‌کنیم.
            // ابتدا تخصیص‌ها و سپس پرداخت‌ها حذف می‌شوند تا FK اجباری نقض نشود.
            var cancelledPaymentIds = await _context.BankFinancingPayments.AsNoTracking()
                .Where(p => p.TenantId == tenantId &&
                    p.BankFinancingId == financingId &&
                    p.Status == BankFinancingPaymentStatus.Cancelled)
                .Select(p => p.Id)
                .ToListAsync();
            if (cancelledPaymentIds.Count > 0)
            {
                await _context.BankFinancingPaymentAllocations
                    .Where(a => a.TenantId == tenantId && cancelledPaymentIds.Contains(a.BankFinancingPaymentId))
                    .ExecuteDeleteAsync();
                await _context.BankFinancingPayments
                    .Where(p => p.TenantId == tenantId && cancelledPaymentIds.Contains(p.Id))
                    .ExecuteDeleteAsync();
            }

            if (financing.DisbursementTransactionId.HasValue)
                await _transactions.DeleteAsync(financing.DisbursementTransactionId.Value, tenantId);

            _context.BankFinancings.Remove(financing);
            await _context.SaveChangesAsync();
        });

    public Task<BankFinancingPayment> RegisterPaymentAsync(
        int financingId, RegisterBankFinancingPaymentRequest request, int tenantId)
        => _context.ExecuteInTransactionAsync(IsolationLevel.Serializable, async () =>
        {
            var financing = await GetFinancingAsync(financingId, tenantId);
            if (financing.IsClosed) throw new InvalidOperationException("تسهیلات بسته شده است.");
            ValidateAmount(request.Amount, "مبلغ پرداخت");
            ValidateNonNegative(request.BankFee, "کارمزد بانکی");
            if (request.Date == default) throw new InvalidOperationException("تاریخ پرداخت الزامی است.");
            if (!Enum.IsDefined(request.PaymentMethod)) throw new InvalidOperationException("روش پرداخت معتبر نیست.");
            if (request.Allocations.Count == 0) throw new InvalidOperationException("حداقل یک قسط برای پرداخت باید انتخاب شود.");
            if (request.Allocations.Any(a => a.Amount <= 0 || decimal.Truncate(a.Amount) != a.Amount ||
                a.PrincipalAmount < 0 || decimal.Truncate(a.PrincipalAmount) != a.PrincipalAmount ||
                a.InterestAmount < 0 || decimal.Truncate(a.InterestAmount) != a.InterestAmount ||
                a.LateFeeAmount < 0 || decimal.Truncate(a.LateFeeAmount) != a.LateFeeAmount ||
                a.PrincipalAmount + a.InterestAmount + a.LateFeeAmount > a.Amount))
                throw new InvalidOperationException("مبالغ تخصیص‌یافته معتبر نیستند.");
            if (request.Allocations.Sum(a => a.Amount) != request.Amount)
                throw new InvalidOperationException("جمع تخصیص اقساط باید با مبلغ پرداخت برابر باشد.");

            var isCheque = request.PaymentMethod == PaymentMethod.Cheque;
            if (isCheque && request.BankFee > 0)
                throw new InvalidOperationException("برای پرداخت چکی امکان ثبت کارمزد بانکی وجود ندارد.");
            if (!isCheque && request.BankFee > 0)
                await GetFeeExpenseAccountIdAsync(tenantId, request.PaymentMethod);
            if (isCheque != request.ChequeId.HasValue)
                throw new InvalidOperationException("برای روش چک، انتخاب چک الزامی است و برای سایر روش‌ها نباید چک تعیین شود.");
            if (isCheque)
            {
                if (request.BankAccountId.HasValue)
                    throw new InvalidOperationException("حساب بانکی پرداخت را چک تعیین می‌کند.");
                var cheque = await _context.Cheques.FirstOrDefaultAsync(c =>
                    c.Id == request.ChequeId && c.TenantId == tenantId);
                if (cheque == null || cheque.Direction != ChequeDirection.Issued ||
                    (cheque.Status != ChequeStatus.InProgress && cheque.Status != ChequeStatus.RePresented) || cheque.Amount != request.Amount)
                    throw new InvalidOperationException("چک باید پرداختنی، در جریان و دقیقاً به مبلغ پرداخت باشد.");
                if (cheque.InvoiceId.HasValue)
                    throw new InvalidOperationException("چکی که به فاکتور متصل است نمی‌تواند برای قسط تسهیلات استفاده شود.");
                if (await _context.Payments.AnyAsync(p =>
                        p.ChequeId == cheque.Id && p.Status != PaymentStatus.Cancelled))
                    throw new InvalidOperationException("این چک قبلاً در پرداخت دیگری استفاده شده است.");
                if (await _context.BankFinancingPayments.AnyAsync(p => p.ChequeId == cheque.Id &&
                    p.Status != BankFinancingPaymentStatus.Cancelled))
                    throw new InvalidOperationException("این چک قبلاً به پرداخت تسهیلات متصل شده است.");
            }
            else
            {
                if (!request.BankAccountId.HasValue)
                    throw new InvalidOperationException("انتخاب حساب بانکی پرداخت الزامی است.");
                await RequireAccountAsync(request.BankAccountId.Value, tenantId, AccountType.Bank, AccountType.Cash);
            }

            var requestedPrincipal = request.Allocations.Sum(a =>
                a.PrincipalAmount + (a.Amount - a.PrincipalAmount - a.InterestAmount - a.LateFeeAmount));
            var alreadyAllocatedPrincipal = await _context.BankFinancingPaymentAllocations
                .Where(a => a.TenantId == tenantId &&
                    a.BankFinancingPayment.BankFinancingId == financingId &&
                    a.BankFinancingPayment.Status != BankFinancingPaymentStatus.Cancelled)
                .SumAsync(a => (decimal?)a.PrincipalAmount) ?? 0m;
            if (requestedPrincipal > financing.OriginalPrincipalAmount - alreadyAllocatedPrincipal)
                throw new InvalidOperationException("مبلغ اصل تخصیص‌یافته از مانده اصل تسهیلات بیشتر است.");

            var installmentIds = request.Allocations.Select(a => a.InstallmentId).Distinct().ToList();
            var installments = await _context.BankFinancingInstallments
                .Include(i => i.PaymentAllocations).ThenInclude(a => a.BankFinancingPayment)
                .Where(i => installmentIds.Contains(i.Id) && i.BankFinancingId == financingId)
                .ToListAsync();
            if (installments.Count != installmentIds.Count)
                throw new InvalidOperationException("یکی از اقساط انتخاب‌شده معتبر نیست.");

            // چند ردیف تخصیص به یک قسط نیز به‌صورت تجمیعی کنترل می‌شود.
            // مبلغ جریمه‌ی جدید می‌تواند باعث شود مبلغ پرداخت از مانده اسمی قسط بیشتر شود؛
            // اما بخش غیرجریمه‌ای پرداخت نباید از مانده قسط عبور کند.
            foreach (var group in request.Allocations.GroupBy(a => a.InstallmentId))
            {
                var installment = installments.Single(i => i.Id == group.Key);
                var paid = installment.PaymentAllocations
                    .Where(a => a.BankFinancingPayment.Status == BankFinancingPaymentStatus.Settled ||
                        a.BankFinancingPayment.Status == BankFinancingPaymentStatus.Pending)
                    .Sum(a => a.Amount);
                var allocatedWithoutNewPenalty = group.Sum(a => a.Amount - a.LateFeeAmount);
                if (allocatedWithoutNewPenalty > installment.Amount + installment.LateFeeAmount - paid)
                    throw new InvalidOperationException($"مبلغ تخصیص‌یافته به قسط {installment.InstallmentNumber}، بدون احتساب جریمه، بیشتر از مانده آن است.");
            }

            var payment = new BankFinancingPayment
            {
                TenantId = tenantId,
                BankFinancingId = financingId,
                Date = request.Date,
                Amount = request.Amount,
                BankFee = request.BankFee,
                PaymentMethod = request.PaymentMethod,
                Status = isCheque ? BankFinancingPaymentStatus.Pending : BankFinancingPaymentStatus.Settled,
                BankAccountId = request.BankAccountId,
                ChequeId = request.ChequeId,
                Reference = Clean(request.Reference),
                Description = Clean(request.Description)
            };
            foreach (var allocation in request.Allocations)
            {
                // مبلغی که بانک تفکیک نکرده، به‌صورت پیش‌فرض کاهش اصل بدهی است.
                var unspecified = allocation.Amount - allocation.PrincipalAmount - allocation.InterestAmount - allocation.LateFeeAmount;
                payment.Allocations.Add(new BankFinancingPaymentAllocation
                {
                    TenantId = tenantId,
                    BankFinancingInstallmentId = allocation.InstallmentId,
                    Amount = allocation.Amount,
                    PrincipalAmount = allocation.PrincipalAmount + unspecified,
                    InterestAmount = allocation.InterestAmount,
                    LateFeeAmount = allocation.LateFeeAmount
                });
            }
            _context.BankFinancingPayments.Add(payment);
            await _context.SaveChangesAsync();

            if (!isCheque)
                await CreateSettlementDocumentAsync(payment, financing, request.Date, request.BankAccountId!.Value);
            return payment;
        });

    public Task DeletePaymentAsync(int financingId, int paymentId, int tenantId)
        => _context.ExecuteInTransactionAsync(async () =>
        {
            var payment = await _context.BankFinancingPayments
                .Include(p => p.Allocations)
                .FirstOrDefaultAsync(p =>
                    p.Id == paymentId && p.BankFinancingId == financingId && p.TenantId == tenantId);
            if (payment == null)
                throw new InvalidOperationException("پرداخت تسهیلات پیدا نشد.");
            if (payment.Status == BankFinancingPaymentStatus.Cancelled)
                throw new InvalidOperationException("این پرداخت قبلاً لغو شده است.");

            if (payment.ChequeId.HasValue && payment.Status == BankFinancingPaymentStatus.Settled)
                throw new InvalidOperationException("برای حذف پرداخت چکیِ پاس‌شده، ابتدا از بخش مدیریت چک، برگشت پاس چک را ثبت کنید؛ سپس پرداخت را از این صفحه حذف کنید.");

            if (payment.Status == BankFinancingPaymentStatus.Settled && payment.TransactionId.HasValue)
            {
                await _transactions.DeleteAsync(payment.TransactionId.Value, tenantId);
                payment.TransactionId = null;
            }

            // پرداخت از سوابق حذف می‌شود؛ تخصیص‌ها نیز باید قبل از حذف پرداخت پاک شوند.
            _context.BankFinancingPaymentAllocations.RemoveRange(payment.Allocations);
            _context.BankFinancingPayments.Remove(payment);
            await _context.SaveChangesAsync();
        });

    public Task HandleChequeSettledAsync(int chequeId, DateOnly settledDate, int tenantId)
        => _context.ExecuteInTransactionAsync(async () =>
        {
            var payment = await _context.BankFinancingPayments
                .Include(p => p.Allocations)
                .FirstOrDefaultAsync(p => p.ChequeId == chequeId && p.TenantId == tenantId);
            if (payment == null) return;
            if (payment.Status != BankFinancingPaymentStatus.Pending)
                throw new InvalidOperationException("وضعیت پرداخت تسهیلات با وضعیت چک سازگار نیست.");
            var financing = await GetFinancingAsync(payment.BankFinancingId, tenantId);
            var cheque = await _context.Cheques.FirstAsync(c => c.Id == chequeId && c.TenantId == tenantId);
            if (cheque.Direction != ChequeDirection.Issued ||
                (cheque.Status != ChequeStatus.Cleared && cheque.Status != ChequeStatus.Cashed) ||
                cheque.Amount != payment.Amount)
                throw new InvalidOperationException("مشخصات چک با پرداخت تسهیلات سازگار نیست.");
            // بستن ثبت اولیه‌ی چک در برابر طرف‌حساب؛ به‌جای حذف سند تاریخی، سند معکوس می‌سازیم.
            if (cheque.RegistrationTransactionId.HasValue)
            {
                var registration = await _transactions.GetByIdAsync(cheque.RegistrationTransactionId.Value, tenantId);
                if (registration != null)
                {
                    var reversal = new Transaction
                    {
                        TenantId = tenantId,
                        Date = settledDate,
                        Description = $"معکوس ثبت چک تسهیلات {cheque.ChequeNumber}",
                        Reference = payment.Id.ToString(),
                        ReferenceType = "BankFinancingChequeRegistrationReverse",
                        ReferenceId = payment.Id,
                        IsPosted = true,
                        Lines = registration.Lines.Select(line => new TransactionLine
                        {
                            AccountId = line.AccountId,
                            AccountingScope = line.AccountingScope,
                            ContactId = line.ContactId,
                            Debit = line.Credit,
                            Credit = line.Debit,
                            Description = $"معکوس: {line.Description}"
                        }).ToList()
                    };
                    await _transactions.CreateAsync(reversal);
                }
                cheque.RegistrationTransactionId = null;
            }

            await CreateSettlementDocumentAsync(
                payment, financing, settledDate, cheque.BankAccountId ?? financing.DisbursementAccountId);
            cheque.TransactionId = payment.TransactionId;
            await _context.SaveChangesAsync();
        });

    public Task HandleChequeSettlementRevertedAsync(int chequeId, int tenantId)
        => _context.ExecuteInTransactionAsync(async () =>
        {
            var payment = await _context.BankFinancingPayments
                .FirstOrDefaultAsync(p => p.ChequeId == chequeId && p.TenantId == tenantId);
            if (payment == null) return;
            if (payment.Status != BankFinancingPaymentStatus.Settled)
                throw new InvalidOperationException("پرداخت تسهیلات این چک در وضعیت تسویه‌شده نیست.");
            if (payment.TransactionId.HasValue)
                await _transactions.DeleteAsync(payment.TransactionId.Value, tenantId);
            payment.TransactionId = null;
            payment.Status = BankFinancingPaymentStatus.Pending;
            await _context.SaveChangesAsync();
        });

    private async Task CreateSettlementDocumentAsync(
        BankFinancingPayment payment, BankFinancing financing, DateOnly date, int bankAccountId)
    {
        var lines = new List<TransactionLine>();
        foreach (var group in payment.Allocations.GroupBy(_ => 1))
        {
            var principal = group.Sum(x => x.PrincipalAmount);
            var interest = group.Sum(x => x.InterestAmount);
            var fee = group.Sum(x => x.LateFeeAmount);
            var classified = principal + interest + fee;
            if (classified > payment.Amount)
                throw new InvalidOperationException("جمع تفکیک اصل، سود و جریمه از مبلغ پرداخت بیشتر است.");
            // اگر بانک تفکیک اصل/سود را اعلام نکرده باشد، بخش تفکیک‌نشده به‌صورت
            // کاهش اصل بدهی ثبت می‌شود؛ نرم‌افزار نباید سود را حدس بزند.
            principal += payment.Amount - classified;
            if (principal > 0)
                lines.Add(new TransactionLine {
            AccountingScope = AccountingScope.Personal, AccountId = financing.LiabilityAccountId, Debit = principal });
            if (interest > 0)
            {
                var accountId = financing.InterestExpenseAccountId
                    ?? throw new InvalidOperationException("حساب هزینه سود تسهیلات تعیین نشده است.");
                lines.Add(new TransactionLine {
            AccountingScope = AccountingScope.Personal, AccountId = accountId, Debit = interest });
            }
            if (fee > 0)
            {
                // در صورت تعریف‌نشدن حساب مستقل جریمه، جریمه نیز در حساب هزینه سود ثبت می‌شود.
                var accountId = financing.LateFeeExpenseAccountId ?? financing.InterestExpenseAccountId
                    ?? throw new InvalidOperationException("برای ثبت هزینه سود یا جریمه تسهیلات، حداقل حساب هزینه سود را تعیین کنید.");
                lines.Add(new TransactionLine {
            AccountingScope = AccountingScope.Personal, AccountId = accountId, Debit = fee });
            }
        }

        if (payment.BankFee > 0)
        {
            var bankFeeExpenseAccountId = await GetFeeExpenseAccountIdAsync(payment.TenantId, payment.PaymentMethod);
            lines.Add(new TransactionLine
            {
            AccountingScope = AccountingScope.Personal,
                AccountId = bankFeeExpenseAccountId,
                Debit = payment.BankFee,
                Description = $"کارمزد بانکی پرداخت قسط تسهیلات"
            });
        }

        var bankAccount = await _context.Accounts.FirstOrDefaultAsync(a =>
            a.Id == bankAccountId &&
            a.TenantId == payment.TenantId &&
            a.IsActive &&
            (a.AccountType == AccountType.Bank || a.AccountType == AccountType.Cash))
            ?? throw new InvalidOperationException("حساب پرداخت قسط باید یک حساب بانکی یا صندوق فعال در شرکت جاری باشد.");
        var bankScope = bankAccount.BankOwnershipScope;
        if (bankScope is not (AccountingScope.Personal or AccountingScope.Business))
            throw new InvalidOperationException("ابتدا مالکیت شخصی یا شرکتی حساب پرداخت قسط را مشخص کنید.");

        if (bankScope == AccountingScope.Personal)
        {
            lines.Add(new TransactionLine
            {
                AccountingScope = AccountingScope.Personal,
                AccountId = bankAccountId,
                Credit = payment.Amount + payment.BankFee
            });
        }
        else
        {
            var ownerCurrent = await _systemAccounts.GetOrCreateAsync(
                payment.TenantId, "جاری مالک", AccountType.Payable);
            lines.Add(new TransactionLine
            {
                AccountingScope = AccountingScope.Personal,
                AccountId = ownerCurrent.Id,
                Credit = payment.Amount + payment.BankFee,
                Description = "بدهی مالک بابت پرداخت قسط تسهیلات شخصی از حساب شرکت"
            });
            lines.Add(new TransactionLine
            {
                AccountingScope = AccountingScope.Business,
                AccountId = ownerCurrent.Id,
                Debit = payment.Amount + payment.BankFee,
                Description = "طلب شرکت بابت پرداخت قسط تسهیلات شخصی مالک"
            });
            lines.Add(new TransactionLine
            {
                AccountingScope = AccountingScope.Business,
                AccountId = bankAccountId,
                Credit = payment.Amount + payment.BankFee
            });
        }

        var document = NewDocument(payment.TenantId, date,
            $"تسویه قسط تسهیلات {financing.Title}", PaymentReferenceType, payment.Id, lines.ToArray());
        var saved = await _transactions.CreateAsync(document);
        payment.TransactionId = saved.Id;
        payment.Status = BankFinancingPaymentStatus.Settled;
        await _context.SaveChangesAsync();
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
        var valid = await _context.Accounts.AnyAsync(a => a.Id == accountId.Value &&
            a.TenantId == tenantId && a.IsActive && a.AccountType == AccountType.Expense);
        if (!valid)
            throw new InvalidOperationException("حساب هزینه کارمزد انتخاب‌شده معتبر یا فعال نیست.");
        return accountId.Value;
    }

    private async Task<BankFinancing> GetFinancingAsync(int id, int tenantId)
        => await _context.BankFinancings.FirstOrDefaultAsync(x => x.Id == id && x.TenantId == tenantId)
           ?? throw new InvalidOperationException("قرارداد تسهیلات پیدا نشد.");

    private async Task RequireAccountAsync(int id, int tenantId, params AccountType[] allowedTypes)
    {
        if (!await _context.Accounts.AnyAsync(x => x.Id == id && x.TenantId == tenantId &&
                x.IsActive && allowedTypes.Contains(x.AccountType)))
            throw new InvalidOperationException("حساب انتخاب‌شده معتبر، فعال یا از نوع مورد انتظار نیست.");
    }

    private static Transaction NewDocument(int tenantId, DateOnly date, string description, string referenceType, int referenceId,
        params TransactionLine[] lines)
        => NewDocument(tenantId, date, description, referenceType, referenceId, (IEnumerable<TransactionLine>)lines);

    private static Transaction NewDocument(int tenantId, DateOnly date, string description, string referenceType, int referenceId,
        IEnumerable<TransactionLine> lines)
        => new()
        {
            TenantId = tenantId,
            Date = date,
            Description = description,
            Reference = referenceId.ToString(),
            ReferenceType = referenceType,
            ReferenceId = referenceId,
            IsPosted = true,
            Lines = lines.ToList()
        };

    private static void ValidateAmount(decimal amount, string label)
    {
        if (amount <= 0 || decimal.Truncate(amount) != amount)
            throw new InvalidOperationException($"{label} باید عدد صحیح و بیشتر از صفر باشد.");
    }

    private static void ValidateOptionalAmount(decimal? amount, string label)
    {
        if (amount.HasValue) ValidateNonNegative(amount.Value, label);
    }

    private static void ValidateNonNegative(decimal amount, string label)
    {
        if (amount < 0 || decimal.Truncate(amount) != amount)
            throw new InvalidOperationException($"{label} باید عدد صحیح و نامنفی باشد.");
    }

    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
