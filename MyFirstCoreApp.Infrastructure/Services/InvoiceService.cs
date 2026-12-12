using Microsoft.EntityFrameworkCore;
using MyFirstCoreApp.Application.Common.Interfaces;
using MyFirstCoreApp.Application.Common.Utilities;
using MyFirstCoreApp.Application.Interfaces;
using MyFirstCoreApp.Application.Invoicing;
using MyFirstCoreApp.Domain.Entities.Accounting;
using MyFirstCoreApp.Domain.Entities.Contacts;
using MyFirstCoreApp.Domain.Entities.Inventory;
using MyFirstCoreApp.Domain.Entities.Invoicing;
using MyFirstCoreApp.Domain.Enums;
using MyFirstCoreApp.Infrastructure.Persistence;
using System.Data;

namespace MyFirstCoreApp.Infrastructure.Services;

/// <summary>
/// قواعد این سرویس:
///  - ورودی ثبت/ویرایش «درخواست» است (InvoiceRequest)، نه Entity؛ مبالغ، شماره و وضعیت هرگز از بیرون نمی‌آیند.
///  - هر عملیات چندمرحله‌ای داخل یک تراکنش دیتابیس است.
///  - مبالغ فقط با InvoiceCalculator و باقی‌مانده فقط با InvoiceBalance محاسبه می‌شود.
///  - سند حسابداری فقط از مسیر ITransactionService ساخته/حذف می‌شود.
///  - Invoice.TransactionId همیشه سند اصلی فاکتور است؛ سند تخفیف تسویه آن را عوض نمی‌کند.
/// </summary>
public class InvoiceService : IInvoiceService
{
    private const int MaxNumberingAttempts = 3;
    private const string DocumentReferenceType = "Invoice";

    private readonly ApplicationDbContext _context;
    private readonly IStockMovementService _stockMovementService;
    private readonly ITransactionService _transactionService;
    private readonly ISystemAccountService _systemAccounts;
    private readonly ICurrentUser _currentUser;
    private readonly IProductCodeGenerator _productCodeGenerator;
    private readonly TimeProvider _timeProvider;
    public InvoiceService(
        IStockMovementService stockMovementService,
        ApplicationDbContext context,
        ITransactionService transactionService,
        ISystemAccountService systemAccounts,
        ICurrentUser currentUser,
        TimeProvider timeProvider,
        IProductCodeGenerator productCodeGenerator)
        {
            _stockMovementService = stockMovementService;
            _context = context;
            _transactionService = transactionService;
            _systemAccounts = systemAccounts;
            _currentUser = currentUser;
            _timeProvider = timeProvider;
            _productCodeGenerator = productCodeGenerator;
        }

    // ============================================
    // شماره‌گذاری
    // ============================================

    public Task<int> GetNextNumberAsync(int tenantId, InvoiceType invoiceType)
        => GetNextNumberAsync(tenantId, invoiceType, _timeProvider.Today());

    public async Task<int> GetNextNumberAsync(int tenantId, InvoiceType invoiceType, DateOnly date)
    {
        var fiscalYearId = await _context.FiscalYears
            .AsNoTracking()
            .Where(x => x.TenantId == tenantId && x.StartDate <= date && x.EndDate >= date)
            .Select(x => (int?)x.Id)
            .FirstOrDefaultAsync();

        if (!fiscalYearId.HasValue)
        {
            var legacyMax = await _context.Invoices
                .IgnoreQueryFilters()
                .Where(i => i.TenantId == tenantId && i.InvoiceType == invoiceType)
                .MaxAsync(i => (int?)i.Number) ?? 0;
            return legacyMax + 1;
        }

        var setting = await _context.InvoiceNumberingSettings
            .AsNoTracking()
            .FirstOrDefaultAsync(x => x.TenantId == tenantId &&
                                      x.FiscalYearId == fiscalYearId.Value &&
                                      x.InvoiceType == invoiceType);
        var maxNumber = await _context.Invoices
            .IgnoreQueryFilters()
            .Where(i => i.TenantId == tenantId &&
                        i.FiscalYearId == fiscalYearId.Value &&
                        i.InvoiceType == invoiceType)
            .MaxAsync(i => (int?)i.Number) ?? 0;

        return Math.Max(maxNumber + 1, setting?.StartNumber ?? 1);
    }

    // ============================================
    // ثبت
    // ============================================

    public Task<Invoice> CreateAsync(InvoiceRequest request, int tenantId)
    {
        return _context.ExecuteInTransactionAsync(IsolationLevel.Serializable, async () =>
        {
            ValidateRequest(request);
            await ValidateProjectAssignmentsAsync(request, tenantId);

            var contactId = await ResolveContactAsync(request, tenantId);
            var supplierInvoiceNumber = NormalizeSupplierInvoiceNumber(request);
            await EnsureSupplierInvoiceNumberAvailableAsync(tenantId, contactId, supplierInvoiceNumber);
            var items = await BuildItemsAsync(request, tenantId);

            var invoice = new Invoice
            {
                TenantId = tenantId,
                Number = 0, // خودکار
                Date = request.Date,
                InvoiceType = request.InvoiceType,
                DueDate = EffectiveDueDate(request),
                ContactId = contactId,
                ProjectId = request.ProjectId,
                SupplierInvoiceNumber = supplierInvoiceNumber,
                Status = InvoiceStatus.Draft,
                Description = request.Description?.Trim(),
                Items = items,
            };

            InvoiceCalculator.Calculate(invoice);

            await SaveNewInvoiceAsync(invoice, "ایجاد فاکتور");

            return invoice;
        });
    }

    // ============================================
    // ویرایش
    // ============================================

    public Task UpdateAsync(InvoiceRequest request, int tenantId)
        => UpdateCoreAsync(request, tenantId, allowReturn: false);

    public Task UpdateReturnAsync(InvoiceRequest request, int tenantId)
        => UpdateCoreAsync(request, tenantId, allowReturn: true);

    private Task UpdateCoreAsync(InvoiceRequest request, int tenantId, bool allowReturn)
    {
        return _context.ExecuteInTransactionAsync(async () =>
        {
            ValidateRequest(request, allowReturn);
            await ValidateProjectAssignmentsAsync(request, tenantId);

            var invoice = await GetInvoiceWithItemsAsync(request.Id, tenantId);

            if (invoice.Status == InvoiceStatus.Posted)
                throw new InvalidOperationException("فاکتور قطعی قابل ویرایش نیست.");

            if (invoice.Status != InvoiceStatus.Draft && invoice.Status != InvoiceStatus.Revised)
                throw new InvalidOperationException("فقط فاکتور پیش‌نویس یا پیش‌فاکتور اصلاح‌شده قابل ویرایش است.");

            if (invoice.InvoiceType != request.InvoiceType)
                throw new InvalidOperationException("نوع فاکتور بعد از ثبت قابل تغییر نیست.");

            if (allowReturn)
            {
                if (invoice.InvoiceType != InvoiceType.PurchaseReturn ||
                    !invoice.ReferenceInvoiceId.HasValue)
                    throw new InvalidOperationException("فاکتور برگشت از خرید مرجع معتبری ندارد.");

                var originalInvoice = await _context.Invoices
                    .Include(x => x.Items)
                    .FirstOrDefaultAsync(x =>
                        x.Id == invoice.ReferenceInvoiceId.Value &&
                        x.TenantId == tenantId &&
                        x.InvoiceType == InvoiceType.Purchase &&
                        x.Status == InvoiceStatus.Posted);

                if (originalInvoice == null)
                    throw new InvalidOperationException("فاکتور خرید مرجع معتبر نیست یا قطعی نیست.");

                var originalItemsById = originalInvoice.Items.ToDictionary(x => x.Id);

                foreach (var requestedItem in request.Items)
                {
                    InvoiceItem? originalItem = null;

                    if (requestedItem.OriginalInvoiceItemId > 0 &&
                        originalItemsById.TryGetValue(
                            requestedItem.OriginalInvoiceItemId,
                            out var linkedItem) &&
                        linkedItem.ProductId == requestedItem.ProductId)
                    {
                        originalItem = linkedItem;
                    }
                    else if (requestedItem.ProductId > 0)
                    {
                        // برای ردیف‌هایی که در فرم دوباره اضافه شده‌اند یا کالایشان تغییر کرده، شناسه از روی کالای یکتای فاکتور اصلی بازیابی می‌شود.
                        var matchingItems = originalInvoice.Items
                            .Where(x => x.ProductId == requestedItem.ProductId)
                            .Take(2)
                            .ToList();

                        if (matchingItems.Count == 1)
                            originalItem = matchingItems[0];
                    }

                    if (originalItem == null ||
                        originalItem.ProductId != requestedItem.ProductId)
                    {
                        throw new InvalidOperationException(
                            "یکی از اقلام ویرایش‌شده به ردیف متناظر فاکتور خرید اصلی متصل نیست.");
                    }

                    requestedItem.OriginalInvoiceItemId = originalItem.Id;
                }
            }
            else if (invoice.InvoiceType is InvoiceType.SalesReturn or InvoiceType.PurchaseReturn)
            {
                throw new InvalidOperationException("برای ویرایش فاکتور برگشت باید از مسیر اختصاصی ویرایش برگشت استفاده کنید.");
            }

            var contactId = await ResolveContactAsync(request, tenantId);
            var supplierInvoiceNumber = NormalizeSupplierInvoiceNumber(request);
            await EnsureSupplierInvoiceNumberAvailableAsync(tenantId, contactId, supplierInvoiceNumber, invoice.Id);
            var previouslySelectedProducts = invoice.Items.Select(x => x.ProductId).ToHashSet();
            var newItems = await BuildItemsAsync(request, tenantId, previouslySelectedProducts);

            invoice.Date = request.Date;
            invoice.ContactId = contactId;
            invoice.ProjectId = request.ProjectId;
            invoice.SupplierInvoiceNumber = supplierInvoiceNumber;
            invoice.Description = request.Description?.Trim();
            invoice.DueDate = EffectiveDueDate(request);

            _context.InvoiceItems.RemoveRange(invoice.Items.ToList());
            foreach (var item in newItems)
                invoice.Items.Add(item);

            InvoiceCalculator.Calculate(invoice, newItems);

            AddHistory(invoice, invoice.Status, invoice.Status,
                allowReturn ? "ویرایش فاکتور برگشت از خرید" : "ویرایش فاکتور");
            await _context.SaveChangesAsync();
        });
    }

    // ============================================
    // حذف
    // ============================================

    public Task DeleteAsync(int id, int tenantId)
    {
        return _context.ExecuteInTransactionAsync(async () =>
        {
            var invoice = await _context.Invoices
                .Include(i => i.Items)
                .Include(i => i.Histories)
                .FirstOrDefaultAsync(i => i.Id == id && i.TenantId == tenantId)
                ?? throw new InvalidOperationException("فاکتور پیدا نشد.");

            if (invoice.Status != InvoiceStatus.Draft)
                throw new InvalidOperationException("فقط فاکتور پیش‌نویس قابل حذف است.");

            // اگر این فاکتور از تبدیل یک پیش‌فاکتور ساخته شده، پیش‌فاکتور نباید «تبدیل‌شده» بماند
            if (invoice.ReferenceInvoiceId.HasValue)
            {
                var source = await _context.Invoices
                    .FirstOrDefaultAsync(i => i.Id == invoice.ReferenceInvoiceId.Value);

                if (source is { Status: InvoiceStatus.Converted })
                {
                    source.Status = InvoiceStatus.Approved;
                    AddHistory(source, InvoiceStatus.Converted, InvoiceStatus.Approved,
                        $"فاکتور فروش شماره {invoice.Number} حذف شد؛ پیش‌فاکتور دوباره قابل تبدیل است.");
                }
            }

            // حذف واقعی را Interceptor به حذف نرم (UPDATE) تبدیل می‌کند
            _context.InvoiceItems.RemoveRange(invoice.Items.ToList());
            _context.InvoiceHistories.RemoveRange(invoice.Histories.ToList());
            _context.Invoices.Remove(invoice);

            await _context.SaveChangesAsync();
        });
    }

    // ============================================
    // قطعی
    // ============================================

    public Task PostAsync(int invoiceId, int tenantId)
    {
        return _context.ExecuteInTransactionAsync(IsolationLevel.Serializable,
            async () =>
            {
                var invoice = await GetInvoiceWithItemsAsync(invoiceId, tenantId);

                if (invoice.InvoiceType == InvoiceType.PreInvoice)
                    throw new InvalidOperationException("پیش‌فاکتور قابل قطعی کردن نیست. ابتدا آن را به فاکتور تبدیل کنید.");

                if (invoice.Status == InvoiceStatus.Posted)
                    throw new InvalidOperationException("فاکتور قبلاً قطعی شده است.");

                if (invoice.Status != InvoiceStatus.Draft)
                    throw new InvalidOperationException("فقط فاکتور پیش‌نویس قابل قطعی شدن است.");

                if (!invoice.ContactId.HasValue)
                    throw new InvalidOperationException("برای قطعی کردن، طرف حساب فاکتور الزامی است.");

                if (invoice.Items.Count == 0)
                    throw new InvalidOperationException("فاکتور بدون قلم قابل قطعی شدن نیست.");

                if (invoice.TotalAmount <= 0)
                    throw new InvalidOperationException("مبلغ فاکتور باید بیشتر از صفر باشد.");

                if (invoice.InvoiceType is InvoiceType.SalesReturn or InvoiceType.PurchaseReturn)
                {
                    await ValidateReturnBeforePostingAsync(invoice, tenantId);
                }

                var transaction = await BuildInvoiceTransactionAsync(invoice, tenantId);
                await _transactionService.CreateAsync(transaction);

                invoice.TransactionId = transaction.Id;
                invoice.Status = InvoiceStatus.Posted;

                // برگشت خرید هنگام قطعی‌شدن، ابتدا به فاکتور خرید مرجع خودش تخصیص می‌یابد.
                // مبلغ مازاد به‌عنوان اعتبار آزاد باقی می‌ماند.
                if (invoice.InvoiceType == InvoiceType.PurchaseReturn)
                    await AllocatePurchaseReturnToOriginalAsync(invoice, tenantId);

                AddHistory(invoice, InvoiceStatus.Draft, InvoiceStatus.Posted, "قطعی شد");

                await _stockMovementService.CreateFromInvoiceAsync(invoice.Id, tenantId);
                await _context.SaveChangesAsync();
            });
    }


    public Task UnpostAsync(int invoiceId, int tenantId)
    {
        return _context.ExecuteInTransactionAsync(async () =>
        {
            var invoice = await GetInvoiceWithItemsAsync(invoiceId, tenantId);

            if (invoice.Status != InvoiceStatus.Posted)
                throw new InvalidOperationException("فاکتور قطعی نیست.");

            if (invoice.PaidAmount > 0)
                throw new InvalidOperationException(
                    "این فاکتور پرداخت دارد. ابتدا پرداخت‌های مرتبط را به پیش‌نویس برگردانید.");

            if (invoice.SettlementDiscount > 0)
                throw new InvalidOperationException(
                    "این فاکتور با تخفیف تسویه شده و قابل برگشت نیست.");
            // تخصیص خودکار برگشت خرید به فاکتور مرجع، همراه با برگشت سند آزاد می‌شود.
            // تخصیص‌های دستی به فاکتورهای دیگر همچنان باید پیش از برگشت لغو شوند.
            if (invoice.InvoiceType == InvoiceType.PurchaseReturn &&
                invoice.ReferenceInvoiceId.HasValue)
            {
                var originalAllocations = await _context.InvoiceCreditAllocations
                    .Include(a => a.TargetInvoice)
                    .Where(a =>
                        a.TenantId == tenantId &&
                        a.CreditInvoiceId == invoice.Id &&
                        a.TargetInvoiceId == invoice.ReferenceInvoiceId.Value)
                    .ToListAsync();

                foreach (var allocation in originalAllocations)
                {
                    if (allocation.TargetInvoice.AppliedCreditAmount < allocation.Amount)
                        throw new InvalidOperationException(
                            "مبلغ اعتبار تخصیص‌یافته با اطلاعات فاکتور اصلی مغایرت دارد.");

                    allocation.TargetInvoice.AppliedCreditAmount -= allocation.Amount;
                    allocation.IsDeleted = true;
                    allocation.DeletedAt = _timeProvider.GetUtcNow().UtcDateTime;
                    allocation.DeletedBy = _currentUser.UserId;
                }
            }

            // جلوگیری از برگشت فاکتور منبع اعتباری که اعتبار آن در فاکتورهای دیگر مصرف شده است.
            var hasIssuedAllocations = await _context.InvoiceCreditAllocations
                .AnyAsync(a =>
                    a.TenantId == tenantId &&
                    a.CreditInvoiceId == invoice.Id &&
                    // تخصیص فاکتور مرجع همین‌جا در حال آزادسازی است؛
                    // تخصیص‌های سایر فاکتورها همچنان مانع برگشت هستند.
                    (invoice.InvoiceType != InvoiceType.PurchaseReturn ||
                     !invoice.ReferenceInvoiceId.HasValue ||
                     a.TargetInvoiceId != invoice.ReferenceInvoiceId.Value));

            if (hasIssuedAllocations)
            {
                throw new InvalidOperationException(
                    "از اعتبار این فاکتور برگشت خرید برای تسویه فاکتورهای دیگر استفاده شده است. " +
                    "ابتدا تخصیص‌های اعتبار را لغو کنید.");
            }

            // جلوگیری از برگشت فاکتور مقصدی که اعتبار به آن تخصیص یافته است.
            var hasReceivedAllocations = await _context.InvoiceCreditAllocations
                .AnyAsync(a =>
                    a.TenantId == tenantId &&
                    a.TargetInvoiceId == invoice.Id);

            if (hasReceivedAllocations)
            {
                throw new InvalidOperationException(
                    "به این فاکتور اعتبار برگشت خرید تخصیص یافته است. " +
                    "ابتدا تخصیص‌های اعتبار را لغو کنید.");
            }

            // جلوگیری از برگشت فاکتور اصلی در صورت وجود برگشت قطعی
            if (invoice.InvoiceType is InvoiceType.Sale or InvoiceType.Purchase)
            {
                var hasPostedReturns = await _context.Invoices.AnyAsync(x =>
                    x.TenantId == tenantId &&
                    x.ReferenceInvoiceId == invoice.Id &&
                    x.Status == InvoiceStatus.Posted &&
                    (x.InvoiceType == InvoiceType.SalesReturn ||
                     x.InvoiceType == InvoiceType.PurchaseReturn));

                if (hasPostedReturns)
                {
                    throw new InvalidOperationException(
                        "برای این فاکتور برگشت قطعی ثبت شده است. " +
                        "ابتدا فاکتورهای برگشت را به پیش‌نویس برگردانید.");
                }
            }

            // پیدا کردن اسناد حسابداری مرتبط با فاکتور
            var documentIds = await _context.Transactions
                .Where(t =>
                    t.ReferenceType == DocumentReferenceType &&
                    t.ReferenceId == invoice.Id)
                .Select(t => t.Id)
                .ToListAsync();

            // بررسی سند ثبت‌شده در TransactionId
            if (invoice.TransactionId.HasValue &&
                !documentIds.Contains(invoice.TransactionId.Value))
            {
                var exists = await _context.Transactions.AnyAsync(
                    t => t.Id == invoice.TransactionId.Value);

                if (exists)
                    documentIds.Add(invoice.TransactionId.Value);
            }

            // معکوس‌کردن گردش انبار
            if (invoice.InvoiceType is
                InvoiceType.Sale or
                InvoiceType.Purchase or
                InvoiceType.SalesReturn or
                InvoiceType.PurchaseReturn)
            {
                await _stockMovementService.ReverseInvoiceAsync(
                    invoice.Id,
                    tenantId);
            }

            // حذف اسناد حسابداری
            foreach (var documentId in documentIds)
                await _transactionService.DeleteAsync(documentId, tenantId);

            invoice.TransactionId = null;
            invoice.Status = InvoiceStatus.Draft;

            AddHistory(
                invoice,
                InvoiceStatus.Posted,
                InvoiceStatus.Draft,
                "برگشت به پیش‌نویس");

            await _context.SaveChangesAsync();
        });
    }


    // ============================================
    // سررسید
    // ============================================

    public async Task ExtendDueDateAsync(int invoiceId, int tenantId, DateOnly? newDueDate, string? reason)
    {
        var invoice = await GetInvoiceAsync(invoiceId, tenantId);

        if (invoice.InvoiceType == InvoiceType.PreInvoice)
            throw new InvalidOperationException("پیش‌فاکتور سررسید ندارد.");

        if (invoice.InvoiceType is InvoiceType.SalesReturn or InvoiceType.PurchaseReturn)
            throw new InvalidOperationException("برای فاکتورهای برگشت امکان تغییر سررسید وجود ندارد.");

        if (invoice.Status != InvoiceStatus.Posted)
            throw new InvalidOperationException("تغییر سررسید فقط برای فاکتور قطعی امکان‌پذیر است.");

        if (invoice.TotalAmount > 0 && invoice.PaidAmount >= invoice.TotalAmount)
            throw new InvalidOperationException("برای فاکتور تسویه‌شده امکان تغییر سررسید وجود ندارد.");

        if (newDueDate.HasValue && newDueDate.Value == default)
            throw new InvalidOperationException("تاریخ سررسید معتبر نیست.");

        if (newDueDate.HasValue && newDueDate.Value < invoice.Date)
            throw new InvalidOperationException("سررسید نباید قبل از تاریخ فاکتور باشد.");

        if (invoice.DueDate == newDueDate)
            throw new InvalidOperationException("تاریخ سررسید تغییری نکرده است.");

        var old = invoice.DueDate.HasValue
            ? PersianDate.Format(invoice.DueDate.Value)
            : "بدون سررسید";
        var next = newDueDate.HasValue
            ? PersianDate.Format(newDueDate.Value)
            : "بدون سررسید";

        invoice.DueDate = newDueDate;
        var description = $"تغییر سررسید از {old} به {next}";
        if (!string.IsNullOrWhiteSpace(reason))
            description += $" - {reason.Trim()}";

        AddHistory(invoice, invoice.Status, invoice.Status, description);
        await _context.SaveChangesAsync();
    }

    // ============================================
    // گردش کار پیش‌فاکتور
    // ============================================

    public async Task MarkAsSentAsync(int invoiceId, int tenantId)
    {
        var invoice = await GetPreInvoiceAsync(invoiceId, tenantId, "فقط پیش‌فاکتور قابل ارسال است.");

        if (invoice.Status != InvoiceStatus.Draft &&
            invoice.Status != InvoiceStatus.Revised &&
            invoice.Status != InvoiceStatus.Postponed)
            throw new InvalidOperationException("فقط پیش‌فاکتور پیش‌نویس، اصلاح‌شده یا به‌تعویق‌افتاده قابل ارسال است.");

        var now = UtcNow();
        invoice.SentDate = now;
        invoice.LastSentDate = now;

        await ChangeStatusAsync(invoice, InvoiceStatus.Sent, "ارسال به مشتری");
    }

    public async Task MarkAsRevisedAsync(int invoiceId, int tenantId, string? description)
    {
        var invoice = await GetPreInvoiceAsync(invoiceId, tenantId, "فقط پیش‌فاکتور قابل اصلاح است.");

        if (invoice.Status != InvoiceStatus.Sent &&
            invoice.Status != InvoiceStatus.Rejected &&
            invoice.Status != InvoiceStatus.Postponed)
            throw new InvalidOperationException("وضعیت فعلی اجازه اصلاح نمی‌دهد.");

        invoice.RevisionCount++;

        await ChangeStatusAsync(invoice, InvoiceStatus.Revised, description ?? "اصلاح پیش‌فاکتور");
    }

    public async Task MarkAsApprovedAsync(int invoiceId, int tenantId, string? description)
    {
        var invoice = await GetPreInvoiceAsync(invoiceId, tenantId, "فقط پیش‌فاکتور قابل تایید است.");

        if (invoice.Status != InvoiceStatus.Sent && invoice.Status != InvoiceStatus.Revised)
            throw new InvalidOperationException("وضعیت فعلی اجازه تایید نمی‌دهد.");

        invoice.ApprovedDate = UtcNow();
        invoice.CustomerResponse = description;

        await ChangeStatusAsync(invoice, InvoiceStatus.Approved, description ?? "تایید مشتری");
    }

    public async Task MarkAsRejectedAsync(int invoiceId, int tenantId, string? reason)
    {
        var invoice = await GetPreInvoiceAsync(invoiceId, tenantId, "فقط پیش‌فاکتور قابل رد است.");

        if (invoice.Status != InvoiceStatus.Sent && invoice.Status != InvoiceStatus.Revised)
            throw new InvalidOperationException("وضعیت فعلی اجازه رد نمی‌دهد.");

        invoice.RejectedDate = UtcNow();
        invoice.CustomerResponse = reason;

        await ChangeStatusAsync(invoice, InvoiceStatus.Rejected, reason ?? "رد مشتری");
    }

    public async Task MarkAsPostponedAsync(int invoiceId, int tenantId, DateOnly nextFollowUpDate, string? reason)
    {
        var invoice = await GetPreInvoiceAsync(invoiceId, tenantId, "فقط پیش‌فاکتور قابل به تعویق است.");

        if (invoice.Status != InvoiceStatus.Sent && invoice.Status != InvoiceStatus.Revised)
            throw new InvalidOperationException("وضعیت فعلی اجازه به تعویق نمی‌دهد.");

        if (nextFollowUpDate == default)
            throw new InvalidOperationException("تاریخ پیگیری الزامی است.");

        invoice.NextFollowUpDate = nextFollowUpDate;
        invoice.CustomerResponse = reason;

        // تاریخ شمسی در متن تاریخچه (قبلاً میلادی نوشته می‌شد)
        await ChangeStatusAsync(invoice, InvoiceStatus.Postponed,
            $"به تعویق افتاد تا {PersianDate.Format(nextFollowUpDate)} - {reason}");
    }

    public async Task MarkAsCancelledAsync(int invoiceId, int tenantId, string? reason)
    {
        var invoice = await GetPreInvoiceAsync(invoiceId, tenantId, "فقط پیش‌فاکتور قابل لغو است.");

        if (invoice.Status == InvoiceStatus.Converted)
            throw new InvalidOperationException("پیش‌فاکتور تبدیل شده قابل لغو نیست.");

        if (invoice.Status == InvoiceStatus.Cancelled)
            throw new InvalidOperationException("پیش‌فاکتور قبلاً لغو شده است.");

        await ChangeStatusAsync(invoice, InvoiceStatus.Cancelled, reason ?? "لغو شد");
    }

    // ============================================
    // تبدیل پیش‌فاکتور به فاکتور
    // ============================================

    public Task<Invoice> ConvertToInvoiceAsync(int preInvoiceId, int tenantId)
    {
        return _context.ExecuteInTransactionAsync(async () =>
        {
            var preInvoice = await GetInvoiceWithItemsAsync(preInvoiceId, tenantId);

            if (preInvoice.InvoiceType != InvoiceType.PreInvoice)
                throw new InvalidOperationException("این فاکتور، پیش‌فاکتور نیست.");

            if (preInvoice.Status == InvoiceStatus.Converted)
                throw new InvalidOperationException("این پیش‌فاکتور قبلاً تبدیل شده است.");

            if (preInvoice.Status != InvoiceStatus.Approved)
                throw new InvalidOperationException(
                    "فقط پیش‌فاکتور تایید شده قابل تبدیل به فاکتور است. ابتدا آن را تایید کنید.");

            var preInvoiceProductIds = preInvoice.Items.Select(x => x.ProductId).Distinct().ToList();
            if (await _context.Products.AnyAsync(p =>
                    p.TenantId == tenantId && preInvoiceProductIds.Contains(p.Id) && !p.IsSaleable))
                throw new InvalidOperationException("یکی از اقلام این پیش‌فاکتور دیگر برای فروش مجاز نیست.");

            // مبلغ‌ها عیناً کپی می‌شوند (همان مبلغی که مشتری تایید کرده)؛ مبلغ تخفیف و مالیات
            // هر قلم هم کپی می‌شود (قبلاً کپی نمی‌شد و در فاکتور صفر می‌ماند)
            var saleInvoice = new Invoice
            {
                TenantId = tenantId,
                Number = 0, // خودکار
                Date = _timeProvider.Today(),
                InvoiceType = InvoiceType.Sale,
                ContactId = preInvoice.ContactId,
                ProjectId = preInvoice.ProjectId,
                Status = InvoiceStatus.Draft,
                Description = preInvoice.Description,
                ReferenceInvoiceId = preInvoice.Id,
                SubTotal = preInvoice.SubTotal,
                DiscountAmount = preInvoice.DiscountAmount,
                TaxAmount = preInvoice.TaxAmount,
                TotalAmount = preInvoice.TotalAmount,
                Items = preInvoice.Items.Select(i => new InvoiceItem
                {
                    TenantId = tenantId,
                    ProductId = i.ProductId,
                    WarehouseId = i.WarehouseId,
                    ProjectId = i.ProjectId,
                    Description = i.Description,
                    Quantity = i.Quantity,
                    UnitPrice = i.UnitPrice,
                    DiscountPercent = i.DiscountPercent,
                    DiscountAmount = i.DiscountAmount,
                    TaxRate = i.TaxRate,
                    TaxAmount = i.TaxAmount,
                    LineTotal = i.LineTotal
                }).ToList()
            };

            await SaveNewInvoiceAsync(saleInvoice, $"ایجاد از پیش‌فاکتور شماره {preInvoice.Number}");

            AddHistory(preInvoice, InvoiceStatus.Approved, InvoiceStatus.Converted,
                $"تبدیل به فاکتور فروش شماره {saleInvoice.Number}");
            preInvoice.Status = InvoiceStatus.Converted;

            await _context.SaveChangesAsync();

            return saleInvoice;
        });
    }

    // ============================================
    // تسویه با تخفیف
    // ============================================

    public Task SettleWithDiscountAsync(int invoiceId, int tenantId, decimal discountAmount)
    {
        return _context.ExecuteInTransactionAsync(async () =>
        {
            var invoice = await GetInvoiceAsync(invoiceId, tenantId);

            if (invoice.InvoiceType == InvoiceType.PreInvoice)
                throw new InvalidOperationException("پیش‌فاکتور قابل تسویه نیست.");

            if (invoice.InvoiceType is InvoiceType.SalesReturn or InvoiceType.PurchaseReturn)
            {
                throw new InvalidOperationException("تسویه با تخفیف برای فاکتورهای برگشت مجاز نیست.");
            }

            if (invoice.Status != InvoiceStatus.Posted)
                throw new InvalidOperationException("فقط فاکتور قطعی قابل تسویه است.");

            var remaining = InvoiceBalance.Remaining(invoice);

            if (remaining <= 0)
                throw new InvalidOperationException("این فاکتور قبلاً تسویه شده است.");

            if (discountAmount <= 0)
                throw new InvalidOperationException("مبلغ تخفیف باید بیشتر از صفر باشد.");

            if (decimal.Truncate(discountAmount) != discountAmount)
                throw new InvalidOperationException("مبلغ تخفیف باید عدد صحیح (ریال) باشد.");

            if (discountAmount > remaining)
                throw new InvalidOperationException(
                    $"مبلغ تخفیف ({discountAmount:N0}) بیشتر از باقی‌مانده ({remaining:N0}) است.");

            invoice.SettlementDiscount += discountAmount;

            // سند تخفیف جداگانه است؛ Invoice.TransactionId (سند اصلی) دست نمی‌خورد
            var transaction = await BuildSettlementTransactionAsync(invoice, discountAmount, tenantId);
            await _transactionService.CreateAsync(transaction);

            AddHistory(invoice, invoice.Status, invoice.Status, $"تسویه با تخفیف {discountAmount:N0} ریال");
            await _context.SaveChangesAsync();
        });
    }

    // ============================================
    // اعتبارسنجی درخواست
    // ============================================

    private static string? NormalizeSupplierInvoiceNumber(InvoiceRequest request)
    {
        if (request.InvoiceType != InvoiceType.Purchase)
            return null;

        var value = request.SupplierInvoiceNumber?.Trim();
        return string.IsNullOrWhiteSpace(value) ? null : value;
    }

    private async Task EnsureSupplierInvoiceNumberAvailableAsync(
        int tenantId, int contactId, string? supplierInvoiceNumber, int? excludedInvoiceId = null)
    {
        if (string.IsNullOrWhiteSpace(supplierInvoiceNumber))
            return;

        var exists = await _context.Invoices.AnyAsync(x =>
            x.TenantId == tenantId &&
            x.InvoiceType == InvoiceType.Purchase &&
            x.ContactId == contactId &&
            x.SupplierInvoiceNumber == supplierInvoiceNumber &&
            (!excludedInvoiceId.HasValue || x.Id != excludedInvoiceId.Value));

        if (exists)
            throw new InvalidOperationException("این شماره فاکتور قبلاً برای همین فروشنده در فاکتورهای خرید ثبت شده است.");
    }

    private static void ValidateRequest(InvoiceRequest request, bool allowReturn = false)
    {
        if (request.Date == default)
            throw new InvalidOperationException("تاریخ فاکتور الزامی است.");

        if (!Enum.IsDefined(request.InvoiceType))
            throw new InvalidOperationException("نوع فاکتور نامعتبر است.");

        if (!allowReturn && request.InvoiceType is InvoiceType.SalesReturn or InvoiceType.PurchaseReturn)
        {
            throw new InvalidOperationException(
                "برای ایجاد فاکتور برگشت باید از متد CreateReturnAsync استفاده کنید.");
        }

        if (request.InvoiceType != InvoiceType.PreInvoice && request.DueDate.HasValue)
        {
            if (request.DueDate.Value == default)
                throw new InvalidOperationException("تاریخ سررسید نامعتبر است.");

            if (request.DueDate.Value < request.Date)
                throw new InvalidOperationException("سررسید نباید قبل از تاریخ فاکتور باشد.");
        }

        if (!(request.ContactId is > 0) && string.IsNullOrWhiteSpace(request.NewContactName))
            throw new InvalidOperationException("لطفاً طرف حساب را انتخاب کنید.");

        if (request.SupplierInvoiceNumber?.Trim().Length > 100)
            throw new InvalidOperationException("شماره فاکتور فروشنده حداکثر ۱۰۰ کاراکتر است.");

        if (request.InvoiceType != InvoiceType.Purchase && !string.IsNullOrWhiteSpace(request.SupplierInvoiceNumber))
            throw new InvalidOperationException("شماره فاکتور فروشنده فقط برای فاکتور خرید قابل ثبت است.");

        if (request.Items.Count == 0)
            throw new InvalidOperationException("حداقل یک قلم با کالا و تعداد لازم است.");

        foreach (var item in request.Items)
        {
            if (item.ProductId <= 0 && string.IsNullOrWhiteSpace(item.NewProductName))
                throw new InvalidOperationException("برای هر قلم باید کالا انتخاب شود.");

            if (item.Quantity <= 0)
                throw new InvalidOperationException("تعداد باید بیشتر از صفر باشد.");

            if (item.UnitPrice < 0)
                throw new InvalidOperationException("قیمت واحد نمی‌تواند منفی باشد.");

            if (decimal.Truncate(item.UnitPrice) != item.UnitPrice)
                throw new InvalidOperationException("قیمت واحد باید عدد صحیح (ریال) باشد.");

            if (item.DiscountPercent < 0 || item.DiscountPercent > 100)
                throw new InvalidOperationException("درصد تخفیف باید بین ۰ تا ۱۰۰ باشد.");

            if (item.TaxRate < 0 || item.TaxRate > 100)
                throw new InvalidOperationException("نرخ مالیات باید بین ۰ تا ۱۰۰ باشد.");
        }

        var hasDuplicateProduct = request.Items
            .Where(i => i.ProductId > 0)
            .GroupBy(i => i.ProductId)
            .Any(g => g.Count() > 1);

        if (hasDuplicateProduct)
            throw new InvalidOperationException("کالاهای تکراری در فاکتور وجود دارد.");

        var hasDuplicateNewProduct = request.Items
            .Where(i => i.ProductId <= 0)
            .GroupBy(i => i.NewProductName!.Trim(), StringComparer.OrdinalIgnoreCase)
            .Any(g => g.Count() > 1);

        if (hasDuplicateNewProduct)
            throw new InvalidOperationException("کالاهای جدید تکراری در فاکتور وجود دارد.");
    }

    private async Task ValidateProjectAssignmentsAsync(
        InvoiceRequest request,
        int tenantId)
    {
        var projectIds = request.Items
            .Select(x => x.ProjectId)
            .Append(request.ProjectId)
            .Where(x => x.HasValue)
            .Select(x => x!.Value)
            .Distinct()
            .ToList();

        if (projectIds.Any(x => x <= 0))
            throw new InvalidOperationException("پروژهٔ انتخاب‌شده معتبر نیست.");

        if (projectIds.Count == 0)
            return;

        var validProjectCount = await _context.Projects
            .CountAsync(x => x.TenantId == tenantId && projectIds.Contains(x.Id));

        if (validProjectCount != projectIds.Count)
            throw new InvalidOperationException(
                "یکی از پروژه‌های انتخاب‌شده وجود ندارد یا متعلق به شرکت جاری نیست.");
    }

    // ============================================
    // طرف حساب و کالا (شامل ساخت سریع)
    // ============================================

    /// <summary>سررسید فقط برای فاکتور فروش/خرید معنا دارد؛ پیش‌فاکتور همیشه بدون سررسید است.</summary>
    private static DateOnly? EffectiveDueDate(InvoiceRequest request)
        => request.InvoiceType == InvoiceType.PreInvoice ? null : request.DueDate;

    private async Task<int> ResolveContactAsync(InvoiceRequest request, int tenantId)
    {
        if (request.ContactId is > 0)
        {
            var exists = await _context.Contacts.AnyAsync(c => c.Id == request.ContactId.Value);
            if (!exists)
                throw new InvalidOperationException("طرف حساب معتبر نیست.");

            return request.ContactId.Value;
        }

        var contact = new Contact
        {
            TenantId = tenantId,
            Name = request.NewContactName!.Trim(),
            ContactType = request.InvoiceType == InvoiceType.Purchase
                ? ContactType.Supplier
                : ContactType.Customer,
            IsActive = true
        };

        _context.Contacts.Add(contact);
        await _context.SaveChangesAsync();

        return contact.Id;
    }

    private async Task<List<InvoiceItem>> BuildItemsAsync(
        InvoiceRequest request,
        int tenantId,
        IReadOnlySet<int>? previouslySelectedProducts = null)
    {
        var existingIds = request.Items
            .Where(i => i.ProductId > 0)
            .Select(i => i.ProductId)
            .Distinct()
            .ToList();

        var existingProducts = new Dictionary<int, Product>();
        if (existingIds.Count > 0)
        {
            var products = await _context.Products
                .Where(p => p.TenantId == tenantId && existingIds.Contains(p.Id))
                .ToListAsync();
            if (products.Count != existingIds.Count)
                throw new InvalidOperationException("کالای انتخاب‌شده معتبر نیست.");

            existingProducts = products.ToDictionary(p => p.Id);
        }

        if (request.InvoiceType is InvoiceType.Sale or InvoiceType.PreInvoice &&
            existingProducts.Values.Any(p => !p.IsSaleable && !(previouslySelectedProducts?.Contains(p.Id) ?? false)))
            throw new InvalidOperationException("یکی از اقلام انتخاب‌شده برای فروش مجاز نیست.");

        var warehouseIds = request.Items
            .Where(i => i.WarehouseId.HasValue &&
                (i.ProductId <= 0 || existingProducts[i.ProductId].TrackInventory))
            .Select(i => i.WarehouseId!.Value)
            .Distinct()
            .ToList();

        if (warehouseIds.Count > 0)
        {
            var validWarehouseCount = await _context.Warehouses.CountAsync(w =>
                w.TenantId == tenantId && w.IsActive && warehouseIds.Contains(w.Id));

            if (validWarehouseCount != warehouseIds.Count)
                throw new InvalidOperationException(
                    "یکی از انبارهای انتخاب‌شده وجود ندارد، غیرفعال است یا متعلق به شرکت جاری نیست.");
        }

        Unit? defaultUnit = null;
        var items = new List<InvoiceItem>();

        foreach (var item in request.Items)
        {
            var productId = item.ProductId;
            var trackInventory = productId <= 0 || existingProducts[productId].TrackInventory;
            var allowsDecimalQuantity = productId > 0 && existingProducts[productId].IsDecimalQuantity;

            if (item.Quantity != decimal.Round(item.Quantity, 3))
                throw new InvalidOperationException("مقدار کالا حداکثر می‌تواند سه رقم اعشار داشته باشد.");

            if (!allowsDecimalQuantity && item.Quantity != decimal.Truncate(item.Quantity))
                throw new InvalidOperationException($"برای کالای «{(productId > 0 ? existingProducts[productId].Name : item.NewProductName)}» فقط تعداد صحیح مجاز است.");

            if (productId <= 0)
            {
                defaultUnit ??= await GetOrCreateDefaultUnitAsync(tenantId);

                var product = new Product
                {
                    TenantId = tenantId,
                    Name = item.NewProductName!.Trim(),
                    Code = await _productCodeGenerator.GenerateNextCodeAsync(tenantId),
                    UnitId = defaultUnit.Id,
                    SalePrice = item.UnitPrice,
                    LastPurchasePrice = 0,
                    IsActive = true,
                    TrackInventory = !item.IsService,
                    ProductType = item.IsService ? ProductType.Service : ProductType.Goods,
                    IsSaleable = true
                };
                if (request.InvoiceType == InvoiceType.Purchase)
                    product.LastPurchasePrice = item.UnitPrice;
                else
                    product.SalePrice = item.UnitPrice;

                _context.Products.Add(product);
                await _context.SaveChangesAsync();

                productId = product.Id;
            }
            else if (request.InvoiceType == InvoiceType.Purchase)
            {
                var product = existingProducts[productId];
                product.LastPurchasePrice = item.UnitPrice;
                product.LastPriceUpdatedAt = DateTime.UtcNow;
            }

            items.Add(new InvoiceItem
            {
                TenantId = tenantId,
                ProductId = productId,
                WarehouseId = trackInventory ? item.WarehouseId : null,
                ProjectId = item.ProjectId,
                ReferenceInvoiceItemId = request.InvoiceType == InvoiceType.PurchaseReturn
                    ? item.OriginalInvoiceItemId
                    : null,
                Description = item.Description?.Trim(),
                Quantity = item.Quantity,
                UnitPrice = item.UnitPrice,
                DiscountPercent = item.DiscountPercent,
                TaxRate = item.TaxRate,
                IsCapitalAsset = request.InvoiceType == InvoiceType.Purchase &&
                    (item.IsCapitalAsset ||
                     (existingProducts.TryGetValue(productId, out var selectedProduct) &&
                      selectedProduct.ProductType == ProductType.FixedAsset))
            });
        }

        return items;
    }

    private async Task<Unit> GetOrCreateDefaultUnitAsync(int tenantId)
    {
        var unit = await _context.Units
                       .FirstOrDefaultAsync(u => u.TenantId == tenantId && u.Name == "عدد")
                   ?? await _context.Units
                       .FirstOrDefaultAsync(u => u.TenantId == tenantId && u.IsActive);

        if (unit != null) return unit;

        unit = new Unit
        {
            TenantId = tenantId,
            Name = "عدد",
            Symbol = "عدد",
            SortOrder = 1,
            IsActive = true
        };

        _context.Units.Add(unit);
        await _context.SaveChangesAsync();

        return unit;
    }

    // ============================================
    // ذخیره‌ی فاکتور جدید با شماره‌گذاری خودکار
    // ============================================

    private async Task SaveNewInvoiceAsync(Invoice invoice, string historyDescription)
    {
        // سال مالی فاکتور در لحظه‌ی ایجاد تثبیت می‌شود و در ویرایش/قطعی‌سازی تغییر نمی‌کند.
        var fiscalYear = await FiscalYearRules.RequireOpenAsync(_context, invoice.TenantId, invoice.Date);
        invoice.FiscalYearId = fiscalYear.Id;

        var numberingSetting = await _context.InvoiceNumberingSettings
            .FirstOrDefaultAsync(x => x.TenantId == invoice.TenantId &&
                                      x.FiscalYearId == fiscalYear.Id &&
                                      x.InvoiceType == invoice.InvoiceType);

        var autoNumber = invoice.Number == 0;
        for (var attempt = 1; ; attempt++)
        {
            if (autoNumber)
            {
                var maxNumber = await _context.Invoices
                    .IgnoreQueryFilters()
                    .Where(i => i.TenantId == invoice.TenantId &&
                                i.FiscalYearId == fiscalYear.Id &&
                                i.InvoiceType == invoice.InvoiceType)
                    .MaxAsync(i => (int?)i.Number) ?? 0;
                invoice.Number = Math.Max(maxNumber + 1, numberingSetting?.StartNumber ?? 1);
            }

            var yearToken = MyFirstCoreApp.Application.Common.Utilities.PersianDate.ToParts(fiscalYear.StartDate).Year;
            var typeToken = invoice.InvoiceType switch
            {
                InvoiceType.PreInvoice => "PI",
                InvoiceType.Sale => "S",
                InvoiceType.Purchase => "P",
                InvoiceType.SalesReturn => "SR",
                InvoiceType.PurchaseReturn => "PR",
                _ => "INV"
            };
            var prefix = numberingSetting?.Prefix ?? "{YEAR}-{TYPE}-";
            var suffix = numberingSetting?.Suffix ?? string.Empty;
            var digits = Math.Clamp(numberingSetting?.PaddingLength ?? 5, 1, 12);
            invoice.DisplayNumber = prefix
                .Replace("{YEAR}", yearToken.ToString(System.Globalization.CultureInfo.InvariantCulture))
                .Replace("{TYPE}", typeToken)
                + invoice.Number.ToString("D" + digits, System.Globalization.CultureInfo.InvariantCulture)
                + suffix;

            _context.Invoices.Add(invoice);
            try
            {
                await _context.SaveChangesAsync();
                break;
            }
            catch (DbUpdateException ex) when (autoNumber && attempt < MaxNumberingAttempts && ex.IsDuplicateKey())
            {
                DetachNew(invoice);
            }
        }

        AddHistory(invoice, null, invoice.Status, historyDescription);
        await _context.SaveChangesAsync();
    }

    private void DetachNew(Invoice invoice)
    {
        foreach (var item in invoice.Items)
            _context.Entry(item).State = EntityState.Detached;

        _context.Entry(invoice).State = EntityState.Detached;
    }

    // ============================================
    // سندهای حسابداری
    // ============================================


    private async Task<Transaction> BuildInvoiceTransactionAsync(
        Invoice invoice,
        int tenantId)
    {
        var isSale = invoice.InvoiceType == InvoiceType.Sale;
        var isPurchase = invoice.InvoiceType == InvoiceType.Purchase;
        var isSalesReturn = invoice.InvoiceType == InvoiceType.SalesReturn;
        var isPurchaseReturn = invoice.InvoiceType == InvoiceType.PurchaseReturn;

        if (!isSale && !isPurchase && !isSalesReturn && !isPurchaseReturn)
            throw new InvalidOperationException(
                "نوع فاکتور برای ثبت سند حسابداری معتبر نیست.");

        var typeName = invoice.InvoiceType switch
        {
            InvoiceType.Sale => "فروش",
            InvoiceType.Purchase => "خرید",
            InvoiceType.SalesReturn => "برگشت از فروش",
            InvoiceType.PurchaseReturn => "برگشت از خرید",
            _ => throw new InvalidOperationException("نوع فاکتور نامعتبر است.")
        };

        var partyLabel = isSale || isSalesReturn ? "مشتری" : "فروشنده";
        var contactName = await GetContactNameAsync(invoice.ContactId);

        var description =
            $"سند خودکار فاکتور {typeName} شماره {invoice.Number}";

        var lineDescription =
            $"فاکتور {typeName} شماره {invoice.Number}";

        if (!string.IsNullOrWhiteSpace(contactName))
        {
            description += $" - {partyLabel}: {contactName}";
            lineDescription += $" - {partyLabel}: {contactName}";
        }

        var lines = new List<TransactionLine>();

        if (isSale)
        {
            var receivable = await _systemAccounts.GetOrCreateAsync(
                tenantId, "دریافتنی", AccountType.Receivable);

            var sales = await _systemAccounts.GetOrCreateAsync(
                tenantId, "درآمد فروش", AccountType.Income);

            lines.Add(new TransactionLine
            {
                AccountId = receivable.Id,
                AccountingScope = AccountingScope.Business,
                ContactId = invoice.ContactId,
                Debit = invoice.TotalAmount,
                Description = lineDescription
            });

            lines.Add(new TransactionLine
            {
                AccountId = sales.Id,
                AccountingScope = AccountingScope.Business,
                Credit = invoice.TotalAmount,
                Description = lineDescription
            });
        }
        else if (isPurchase)
        {
            var purchases = await _systemAccounts.GetOrCreateAsync(
                tenantId, "خرید کالا", AccountType.Expense);

            var payable = await _systemAccounts.GetOrCreateAsync(
                tenantId, "پرداختنی", AccountType.Payable);

            lines.Add(new TransactionLine
            {
                AccountId = purchases.Id,
                AccountingScope = AccountingScope.Business,
                Debit = invoice.TotalAmount,
                Description = lineDescription
            });

            lines.Add(new TransactionLine
            {
                AccountId = payable.Id,
                AccountingScope = AccountingScope.Business,
                ContactId = invoice.ContactId,
                Credit = invoice.TotalAmount,
                Description = lineDescription
            });
        }
        else if (isSalesReturn)
        {
            var salesReturn = await _systemAccounts.GetOrCreateAsync(
                tenantId, "برگشت از فروش", AccountType.Expense);

            var receivable = await _systemAccounts.GetOrCreateAsync(
                tenantId, "دریافتنی", AccountType.Receivable);

            lines.Add(new TransactionLine
            {
                AccountId = salesReturn.Id,
                AccountingScope = AccountingScope.Business,
                Debit = invoice.TotalAmount,
                Description = lineDescription
            });

            lines.Add(new TransactionLine
            {
                AccountId = receivable.Id,
                AccountingScope = AccountingScope.Business,
                ContactId = invoice.ContactId,
                Credit = invoice.TotalAmount,
                Description = lineDescription
            });
        }
        else // PurchaseReturn
        {
            var payable = await _systemAccounts.GetOrCreateAsync(
                tenantId, "پرداختنی", AccountType.Payable);

            var purchaseReturn = await _systemAccounts.GetOrCreateAsync(
                tenantId, "برگشت از خرید", AccountType.Income);

            lines.Add(new TransactionLine
            {
                AccountId = payable.Id,
                AccountingScope = AccountingScope.Business,
                ContactId = invoice.ContactId,
                Debit = invoice.TotalAmount,
                Description = lineDescription
            });

            lines.Add(new TransactionLine
            {
                AccountId = purchaseReturn.Id,
                AccountingScope = AccountingScope.Business,
                Credit = invoice.TotalAmount,
                Description = lineDescription
            });
        }

        return new Transaction
        {
            TenantId = tenantId,
            Number = 0,
            Date = invoice.Date,
            Description = description,
            Reference = invoice.Number.ToString(),
            IsPosted = true,
            ReferenceType = DocumentReferenceType,
            ReferenceId = invoice.Id,
            Lines = lines
        };
    }

    private async Task<Transaction> BuildSettlementTransactionAsync(Invoice invoice, decimal discountAmount, int tenantId)
    {
        var typeName = invoice.InvoiceType == InvoiceType.Sale ? "فروش" : "خرید";
        var contactName = await GetContactNameAsync(invoice.ContactId);

        var description = $"تسویه با تخفیف فاکتور {typeName} شماره {invoice.Number}";
        if (!string.IsNullOrEmpty(contactName))
            description += $" - {contactName}";

        var lines = new List<TransactionLine>();

        if (invoice.InvoiceType == InvoiceType.Sale)
        {
            // فروش: تخفیف فروش (بدهکار) / دریافتنی (بستانکار)
            var discount = await _systemAccounts.GetOrCreateAsync(tenantId, "تخفیف فروش", AccountType.Expense);
            var receivable = await _systemAccounts.GetOrCreateAsync(tenantId, "دریافتنی", AccountType.Receivable);

            lines.Add(new TransactionLine { AccountId = discount.Id,
                AccountingScope = AccountingScope.Business, Debit = discountAmount, Description = description });
            lines.Add(new TransactionLine
            {
                AccountId = receivable.Id,
                AccountingScope = AccountingScope.Business,
                ContactId = invoice.ContactId,
                Credit = discountAmount,
                Description = description
            });
        }
        else
        {
            // خرید: پرداختنی (بدهکار) / تخفیف خرید (بستانکار)
            var discount = await _systemAccounts.GetOrCreateAsync(tenantId, "تخفیف خرید", AccountType.Income);
            var payable = await _systemAccounts.GetOrCreateAsync(tenantId, "پرداختنی", AccountType.Payable);

            lines.Add(new TransactionLine
            {
                AccountId = payable.Id,
                AccountingScope = AccountingScope.Business,
                ContactId = invoice.ContactId,
                Debit = discountAmount,
                Description = description
            });
            lines.Add(new TransactionLine { AccountId = discount.Id,
                AccountingScope = AccountingScope.Business, Credit = discountAmount, Description = description });
        }

        return new Transaction
        {
            TenantId = tenantId,
            Number = 0,
            Date = _timeProvider.Today(),
            Description = description,
            Reference = invoice.Number.ToString(),
            IsPosted = true,
            ReferenceType = DocumentReferenceType,
            ReferenceId = invoice.Id,
            Lines = lines
        };
    }

    private Task<string?> GetContactNameAsync(int? contactId)
    {
        if (!contactId.HasValue) return Task.FromResult<string?>(null);

        return _context.Contacts
            .Where(c => c.Id == contactId.Value)
            .Select(c => (string?)c.Name)
            .FirstOrDefaultAsync();
    }

    // ============================================
    // Helpers
    // ============================================

    private async Task<Invoice> GetInvoiceAsync(int invoiceId, int tenantId)
    {
        var invoice = await _context.Invoices
            .FirstOrDefaultAsync(i => i.Id == invoiceId && i.TenantId == tenantId);

        return invoice ?? throw new InvalidOperationException("فاکتور پیدا نشد.");
    }

    private async Task<Invoice> GetInvoiceWithItemsAsync(int invoiceId, int tenantId)
    {
        var invoice = await _context.Invoices
            .Include(i => i.Items)
            .FirstOrDefaultAsync(i => i.Id == invoiceId && i.TenantId == tenantId);

        return invoice ?? throw new InvalidOperationException("فاکتور پیدا نشد.");
    }

    private async Task<Invoice> GetPreInvoiceAsync(int invoiceId, int tenantId, string notPreInvoiceMessage)
    {
        var invoice = await GetInvoiceAsync(invoiceId, tenantId);

        if (invoice.InvoiceType != InvoiceType.PreInvoice)
            throw new InvalidOperationException(notPreInvoiceMessage);

        return invoice;
    }

    /// <summary>تغییر وضعیت + تاریخچه + ذخیره (فاکتور و تاریخچه با یک SaveChanges، پس اتمیک است).</summary>
    private async Task ChangeStatusAsync(Invoice invoice, InvoiceStatus newStatus, string description)
    {
        var oldStatus = invoice.Status;
        invoice.Status = newStatus;

        AddHistory(invoice, oldStatus, newStatus, description);
        await _context.SaveChangesAsync();
    }

    private void AddHistory(Invoice invoice, InvoiceStatus? from, InvoiceStatus to, string? description)
    {
        _context.InvoiceHistories.Add(new InvoiceHistory
        {
            TenantId = invoice.TenantId,
            InvoiceId = invoice.Id,
            FromStatus = from,
            ToStatus = to,
            Description = description,
            Date = UtcNow(),
            UserId = _currentUser.UserId
        });
    }

    private DateTime UtcNow() => _timeProvider.GetUtcNow().UtcDateTime;

    public async Task<List<InvoiceReturnableItemDto>> GetReturnableItemsAsync(
        int originalInvoiceId,
        int tenantId)
    {
        var original = await _context.Invoices
            .Include(x => x.Items)
                .ThenInclude(x => x.Product)
            .FirstOrDefaultAsync(x =>
                x.Id == originalInvoiceId &&
                x.TenantId == tenantId);

        if (original is null)
            throw new InvalidOperationException("فاکتور اصلی پیدا نشد.");

        if (original.Status != InvoiceStatus.Posted)
            throw new InvalidOperationException("فقط فاکتور قطعی‌شده قابل برگشت است.");

        if (original.InvoiceType is not (InvoiceType.Sale or InvoiceType.Purchase))
            throw new InvalidOperationException("فقط فاکتور فروش یا خرید قابل برگشت است.");

        var returnedQuantities = await GetPostedReturnedQuantitiesAsync(
            originalInvoiceId,
            tenantId);

        return original.Items
            .Select(item =>
            {
                returnedQuantities.TryGetValue(item.Id, out var returned);

                var remaining = item.Quantity - returned;

                return new InvoiceReturnableItemDto
                {
                    OriginalInvoiceItemId = item.Id,
                    ProductId = item.ProductId,
                    ProductName = item.Product?.Name ?? string.Empty,
                    Description = item.Description,
                    WarehouseId = item.WarehouseId,
                    OriginalQuantity = item.Quantity,
                    ReturnedQuantity = returned,
                    RemainingQuantity = Math.Max(0, remaining),
                    UnitPrice = item.UnitPrice,
                    DiscountPercent = item.DiscountPercent,
                    TaxRate = item.TaxRate,
                    TrackInventory = item.Product?.TrackInventory ?? false
                };
            })
            .Where(x => x.RemainingQuantity > 0)
            .ToList();
    }

    public Task<Invoice> CreateReturnAsync(
        InvoiceReturnRequest request,
        int tenantId)
    {
        return _context.ExecuteInTransactionAsync(
            IsolationLevel.Serializable,
            async () =>
            {
                if (request is null)
                    throw new InvalidOperationException("اطلاعات برگشت معتبر نیست.");

                if (request.OriginalInvoiceId <= 0)
                    throw new InvalidOperationException("فاکتور اصلی انتخاب نشده است.");

                if (request.Date == default)
                    throw new InvalidOperationException("تاریخ برگشت الزامی است.");

                if (request.Items is null || request.Items.Count == 0)
                    throw new InvalidOperationException("حداقل یک قلم برای برگشت انتخاب کنید.");

                if (request.Items.Any(x =>
                    x.OriginalInvoiceItemId <= 0 || x.Quantity <= 0))
                {
                    throw new InvalidOperationException(
                        "شناسه ردیف اصلی و مقدار برگشتی باید معتبر باشند.");
                }

                if (request.Items
                    .GroupBy(x => x.OriginalInvoiceItemId)
                    .Any(g => g.Count() > 1))
                {
                    throw new InvalidOperationException(
                        "یک ردیف از فاکتور اصلی را فقط یک بار در برگشت وارد کنید.");
                }

                var original = await _context.Invoices
                    .Include(x => x.Items)
                        .ThenInclude(x => x.Product)
                    .FirstOrDefaultAsync(x =>
                        x.Id == request.OriginalInvoiceId &&
                        x.TenantId == tenantId);

                if (original is null)
                    throw new InvalidOperationException("فاکتور اصلی پیدا نشد.");

                if (original.Status != InvoiceStatus.Posted)
                    throw new InvalidOperationException(
                        "فقط فاکتور اصلی قطعی‌شده قابل برگشت است.");

                if (original.InvoiceType is not (InvoiceType.Sale or InvoiceType.Purchase))
                    throw new InvalidOperationException(
                        "فقط فاکتور فروش یا خرید قابل برگشت است.");

                if (!original.ContactId.HasValue)
                    throw new InvalidOperationException(
                        "فاکتور اصلی فاقد طرف حساب معتبر است.");

                if (request.Date < original.Date)
                    throw new InvalidOperationException(
                        "تاریخ برگشت نمی‌تواند قبل از تاریخ فاکتور اصلی باشد.");

                var originalItems = original.Items.ToDictionary(x => x.Id);

                var returnedQuantities = await GetPostedReturnedQuantitiesAsync(
                    original.Id,
                    tenantId);

                var returnItems = new List<InvoiceItem>();

                foreach (var requestedItem in request.Items)
                {
                    if (!originalItems.TryGetValue(
                        requestedItem.OriginalInvoiceItemId,
                        out var originalItem))
                    {
                        throw new InvalidOperationException(
                            $"ردیف {requestedItem.OriginalInvoiceItemId} متعلق به فاکتور اصلی نیست.");
                    }

                    returnedQuantities.TryGetValue(
                        originalItem.Id,
                        out var alreadyReturned);

                    var remaining = originalItem.Quantity - alreadyReturned;

                    if (requestedItem.Quantity != decimal.Round(requestedItem.Quantity, 3))
                        throw new InvalidOperationException("مقدار برگشتی حداکثر می‌تواند سه رقم اعشار داشته باشد.");

                    if (originalItem.Product?.IsDecimalQuantity != true &&
                        requestedItem.Quantity != decimal.Truncate(requestedItem.Quantity))
                    {
                        throw new InvalidOperationException(
                            $"برای کالای «{originalItem.Product?.Name ?? originalItem.ProductId.ToString()}» فقط مقدار صحیح مجاز است.");
                    }

                    if (requestedItem.Quantity > remaining)
                    {
                        throw new InvalidOperationException(
                            $"مقدار قابل برگشت کالای شناسه {originalItem.ProductId} کافی نیست. " +
                            $"مقدار اولیه: {originalItem.Quantity:N3}، " +
                            $"قبلاً برگشت‌شده: {alreadyReturned:N3}، " +
                            $"باقی‌مانده: {Math.Max(0, remaining):N3}، " +
                            $"درخواست فعلی: {requestedItem.Quantity:N3}.");
                    }

                    returnItems.Add(new InvoiceItem
                    {
                        TenantId = tenantId,
                        ProductId = originalItem.ProductId,
                        WarehouseId = originalItem.WarehouseId,
                        ProjectId = originalItem.ProjectId,
                        ReferenceInvoiceItemId = originalItem.Id,
                        Description = originalItem.Description,
                        Quantity = requestedItem.Quantity,
                        UnitPrice = originalItem.UnitPrice,
                        DiscountPercent = originalItem.DiscountPercent,
                        TaxRate = originalItem.TaxRate,
                        IsCapitalAsset = originalItem.IsCapitalAsset
                    });
                }

                var returnType = original.InvoiceType == InvoiceType.Sale
                    ? InvoiceType.SalesReturn
                    : InvoiceType.PurchaseReturn;

                var invoice = new Invoice
                {
                    TenantId = tenantId,
                    Number = 0,
                    Date = request.Date,
                    InvoiceType = returnType,
                    ReferenceInvoiceId = original.Id,
                    ContactId = original.ContactId,
                    ProjectId = original.ProjectId,
                    Status = InvoiceStatus.Draft,
                    Description = string.IsNullOrWhiteSpace(request.Description)
                        ? $"برگشت از فاکتور شماره {original.Number}"
                        : request.Description.Trim(),
                    Items = returnItems
                };

                InvoiceCalculator.Calculate(invoice);

                if (invoice.TotalAmount <= 0)
                    throw new InvalidOperationException(
                        "مبلغ فاکتور برگشت باید بیشتر از صفر باشد.");

                await SaveNewInvoiceAsync(invoice, "ایجاد فاکتور برگشت");

                return invoice;
            });
    }

    /// <summary>
    /// مجموع مقدار برگشت‌شده در برگشت‌های قطعی مربوط به هر ردیف فاکتور اصلی.
    /// </summary>
    private async Task<Dictionary<int, decimal>> GetPostedReturnedQuantitiesAsync(
        int originalInvoiceId,
        int tenantId)
    {
        var rows = await (
            from item in _context.InvoiceItems
            join invoice in _context.Invoices
                on item.InvoiceId equals invoice.Id
            where invoice.TenantId == tenantId
                  && invoice.ReferenceInvoiceId == originalInvoiceId
                  && invoice.Status == InvoiceStatus.Posted
                  && (invoice.InvoiceType == InvoiceType.SalesReturn
                      || invoice.InvoiceType == InvoiceType.PurchaseReturn)
                  && item.ReferenceInvoiceItemId.HasValue
            group item by item.ReferenceInvoiceItemId!.Value into g
            select new
            {
                OriginalItemId = g.Key,
                Quantity = g.Sum(x => x.Quantity)
            })
            .ToListAsync();

        return rows.ToDictionary(x => x.OriginalItemId, x => x.Quantity);
    }

    private async Task ValidateReturnBeforePostingAsync(
        Invoice returnInvoice,
        int tenantId)
    {
        if (!returnInvoice.ReferenceInvoiceId.HasValue)
            throw new InvalidOperationException(
                "فاکتور برگشت باید به فاکتور اصلی متصل باشد.");

        var original = await _context.Invoices
            .Include(x => x.Items)
                .ThenInclude(x => x.Product)
            .FirstOrDefaultAsync(x =>
                x.Id == returnInvoice.ReferenceInvoiceId.Value &&
                x.TenantId == tenantId);

        if (original is null || original.Status != InvoiceStatus.Posted)
            throw new InvalidOperationException(
                "فاکتور اصلی پیدا نشد یا دیگر قطعی نیست.");

        var expectedReturnType = original.InvoiceType == InvoiceType.Sale
            ? InvoiceType.SalesReturn
            : original.InvoiceType == InvoiceType.Purchase
                ? InvoiceType.PurchaseReturn
                : (InvoiceType?)null;

        if (!expectedReturnType.HasValue ||
            returnInvoice.InvoiceType != expectedReturnType.Value)
        {
            throw new InvalidOperationException(
                "نوع فاکتور برگشت با نوع فاکتور اصلی مطابقت ندارد.");
        }

        if (returnInvoice.ContactId != original.ContactId)
            throw new InvalidOperationException(
                "طرف حساب فاکتور برگشت با فاکتور اصلی یکسان نیست.");

        var originalItems = original.Items.ToDictionary(x => x.Id);

        var returnedQuantities = await GetPostedReturnedQuantitiesAsync(
            original.Id,
            tenantId);

        foreach (var item in returnInvoice.Items)
        {
            if (!item.ReferenceInvoiceItemId.HasValue ||
                !originalItems.TryGetValue(
                    item.ReferenceInvoiceItemId.Value,
                    out var originalItem))
            {
                throw new InvalidOperationException(
                    "یکی از ردیف‌های برگشت به ردیف معتبری از فاکتور اصلی متصل نیست.");
            }

            if (item.ProductId != originalItem.ProductId)
                throw new InvalidOperationException(
                    "کالای ردیف برگشت با کالای ردیف اصلی مطابقت ندارد.");

            if (item.Quantity != decimal.Round(item.Quantity, 3))
                throw new InvalidOperationException(
                    "مقدار برگشتی حداکثر می‌تواند سه رقم اعشار داشته باشد.");

            if (originalItem.Product?.IsDecimalQuantity != true &&
                item.Quantity != decimal.Truncate(item.Quantity))
            {
                throw new InvalidOperationException(
                    $"برای کالای «{originalItem.Product?.Name ?? originalItem.ProductId.ToString()}» فقط مقدار صحیح مجاز است.");
            }

            returnedQuantities.TryGetValue(
                originalItem.Id,
                out var alreadyReturned);

            var remaining = originalItem.Quantity - alreadyReturned;

            if (item.Quantity <= 0 || item.Quantity > remaining)
            {
                throw new InvalidOperationException(
                    $"مقدار قابل برگشت کالا کافی نیست. " +
                    $"باقی‌مانده: {Math.Max(0, remaining):N3}، " +
                    $"مقدار این برگشت: {item.Quantity:N3}.");
            }
        }
    }
    /// <summary>
    /// تخصیص خودکار اعتبار برگشت خرید به فاکتور خرید مرجع.
    /// فقط مانده واقعی فاکتور مقصد تخصیص می‌یابد و مازاد اعتبار آزاد می‌ماند.
    /// </summary>
    private async Task AllocatePurchaseReturnToOriginalAsync(
        Invoice returnInvoice,
        int tenantId)
    {
        if (!returnInvoice.ReferenceInvoiceId.HasValue)
            throw new InvalidOperationException(
                "فاکتور برگشت خرید باید به فاکتور خرید اصلی متصل باشد.");

        var originalInvoice = await _context.Invoices
            .FirstOrDefaultAsync(i =>
                i.Id == returnInvoice.ReferenceInvoiceId.Value &&
                i.TenantId == tenantId)
            ?? throw new InvalidOperationException("فاکتور خرید اصلی پیدا نشد.");

        if (originalInvoice.InvoiceType != InvoiceType.Purchase ||
            originalInvoice.Status != InvoiceStatus.Posted ||
            originalInvoice.ContactId != returnInvoice.ContactId)
        {
            throw new InvalidOperationException(
                "فاکتور مرجع برگشت خرید معتبر نیست یا با فروشنده برگشت مطابقت ندارد.");
        }

        var alreadyAllocated = await _context.InvoiceCreditAllocations
            .Where(a =>
                a.TenantId == tenantId &&
                a.CreditInvoiceId == returnInvoice.Id)
            .SumAsync(a => (decimal?)a.Amount) ?? 0m;

        var availableCredit = Math.Max(0m, returnInvoice.TotalAmount - alreadyAllocated);
        var targetRemaining = Math.Max(0m, InvoiceBalance.Remaining(originalInvoice));
        var allocationAmount = Math.Min(availableCredit, targetRemaining);

        if (allocationAmount <= 0)
            return;

        _context.InvoiceCreditAllocations.Add(new InvoiceCreditAllocation
        {
            TenantId = tenantId,
            CreditInvoiceId = returnInvoice.Id,
            TargetInvoiceId = originalInvoice.Id,
            Amount = allocationAmount,
            Description = "تخصیص خودکار اعتبار برگشت خرید به فاکتور اصلی"
        });

        originalInvoice.AppliedCreditAmount += allocationAmount;
    }

    public async Task<List<InvoiceAvailableCreditDto>> GetAvailableCreditsAsync(
        int contactId,
        int tenantId)
    {
        var credits = await _context.Invoices
            .AsNoTracking()
            .Where(i =>
                i.TenantId == tenantId &&
                i.ContactId == contactId &&
                i.InvoiceType == InvoiceType.PurchaseReturn &&
                i.Status == InvoiceStatus.Posted)
            .Select(i => new
            {
                i.Id,
                i.Number,
                i.Date,
                i.TotalAmount,
                AllocatedAmount = _context.InvoiceCreditAllocations
                    .Where(a =>
                        a.TenantId == tenantId &&
                        a.CreditInvoiceId == i.Id)
                    .Sum(a => (decimal?)a.Amount) ?? 0m
            })
            .Where(x => x.TotalAmount > x.AllocatedAmount)
            .OrderBy(x => x.Date)
            .ThenBy(x => x.Number)
            .Select(x => new InvoiceAvailableCreditDto
            {
                CreditInvoiceId = x.Id,
                CreditInvoiceNumber = x.Number,
                CreditInvoiceDate = x.Date,
                CreditAmount = x.TotalAmount,
                AllocatedAmount = x.AllocatedAmount
            })
            .ToListAsync();

        return credits;
    }

    public Task AllocateCreditAsync(
        int creditInvoiceId,
        int targetInvoiceId,
        decimal amount,
        int tenantId,
        string? description = null)
    {
        return _context.ExecuteInTransactionAsync(
            IsolationLevel.Serializable,
            async () =>
            {
                if (creditInvoiceId <= 0)
                    throw new InvalidOperationException("فاکتور برگشت خرید معتبر نیست.");

                if (targetInvoiceId <= 0)
                    throw new InvalidOperationException("فاکتور خرید مقصد معتبر نیست.");

                if (creditInvoiceId == targetInvoiceId)
                    throw new InvalidOperationException("فاکتور منبع و مقصد نمی‌توانند یکسان باشند.");

                if (amount <= 0)
                    throw new InvalidOperationException("مبلغ تخصیص باید بیشتر از صفر باشد.");

                // دریافت فاکتور برگشت خرید (منبع اعتبار)
                var creditInvoice = await _context.Invoices
                    .FirstOrDefaultAsync(i =>
                        i.Id == creditInvoiceId &&
                        i.TenantId == tenantId)
                    ?? throw new InvalidOperationException("فاکتور برگشت خرید پیدا نشد.");

                if (creditInvoice.InvoiceType != InvoiceType.PurchaseReturn)
                    throw new InvalidOperationException("منبع اعتبار باید فاکتور برگشت از خرید باشد.");

                if (creditInvoice.Status != InvoiceStatus.Posted)
                    throw new InvalidOperationException("فاکتور برگشت خرید باید قطعی شده باشد.");

                // دریافت فاکتور خرید مقصد
                var targetInvoice = await _context.Invoices
                    .FirstOrDefaultAsync(i =>
                        i.Id == targetInvoiceId &&
                        i.TenantId == tenantId)
                    ?? throw new InvalidOperationException("فاکتور خرید مقصد پیدا نشد.");

                if (targetInvoice.InvoiceType != InvoiceType.Purchase)
                    throw new InvalidOperationException("فاکتور مقصد باید از نوع خرید باشد.");

                if (targetInvoice.Status != InvoiceStatus.Posted)
                    throw new InvalidOperationException("فاکتور خرید مقصد باید قطعی شده باشد.");

                // هر دو فاکتور باید متعلق به یک فروشنده باشند.
                if (creditInvoice.ContactId != targetInvoice.ContactId)
                    throw new InvalidOperationException(
                        "فاکتور برگشت و فاکتور خرید باید متعلق به یک فروشنده باشند.");

                // محاسبه اعتبار قبلاً مصرف‌شده از این برگشت
                var allocatedAmount = await _context.InvoiceCreditAllocations
                    .Where(a =>
                        a.TenantId == tenantId &&
                        a.CreditInvoiceId == creditInvoiceId)
                    .SumAsync(a => (decimal?)a.Amount) ?? 0m;

                var availableAmount = creditInvoice.TotalAmount - allocatedAmount;

                if (amount > availableAmount)
                    throw new InvalidOperationException(
                        $"مبلغ تخصیص بیشتر از اعتبار آزاد برگشت خرید است. اعتبار آزاد: {availableAmount:N0}");

                // بررسی مانده فاکتور مقصد
                var remainingAmount = InvoiceBalance.Remaining(targetInvoice);

                if (remainingAmount <= 0)
                    throw new InvalidOperationException("فاکتور خرید مقصد مانده قابل تسویه ندارد.");

                if (amount > remainingAmount)
                    throw new InvalidOperationException(
                        $"مبلغ تخصیص بیشتر از مانده فاکتور خرید است. مانده فعلی: {remainingAmount:N0}");

                // ثبت تخصیص اعتبار
                var allocation = new InvoiceCreditAllocation
                {
                    TenantId = tenantId,
                    CreditInvoiceId = creditInvoiceId,
                    TargetInvoiceId = targetInvoiceId,
                    Amount = amount,
                    Description = string.IsNullOrWhiteSpace(description)
                        ? null
                        : description.Trim()
                };

                _context.InvoiceCreditAllocations.Add(allocation);

                // به‌روزرسانی مانده اعتباری فاکتور مقصد
                targetInvoice.AppliedCreditAmount += amount;

                await _context.SaveChangesAsync();
            });
    }

    public Task CancelCreditAllocationAsync(
    int allocationId,
    int tenantId)
    {
        return _context.ExecuteInTransactionAsync(
            IsolationLevel.Serializable,
            async () =>
            {
                if (allocationId <= 0)
                    throw new InvalidOperationException("تخصیص اعتبار معتبر نیست.");

                var allocation = await _context.InvoiceCreditAllocations
                    .Include(a => a.CreditInvoice)
                    .Include(a => a.TargetInvoice)
                    .FirstOrDefaultAsync(a =>
                        a.Id == allocationId &&
                        a.TenantId == tenantId)
                    ?? throw new InvalidOperationException(
                        "تخصیص اعتبار پیدا نشد یا قبلاً لغو شده است.");

                var creditInvoice = allocation.CreditInvoice;
                var targetInvoice = allocation.TargetInvoice;

                if (creditInvoice.Status != InvoiceStatus.Posted)
                    throw new InvalidOperationException(
                        "فاکتور برگشت خرید منبع باید قطعی باشد.");

                if (targetInvoice.Status != InvoiceStatus.Posted)
                    throw new InvalidOperationException(
                        "فاکتور خرید مقصد باید قطعی باشد.");

                if (targetInvoice.AppliedCreditAmount < allocation.Amount)
                    throw new InvalidOperationException(
                        "مبلغ اعتبار تخصیص‌یافته با اطلاعات فاکتور مقصد مغایرت دارد.");

                // آزادسازی اعتبار از فاکتور مقصد
                targetInvoice.AppliedCreditAmount -= allocation.Amount;

                // لغو نرم تخصیص و ثبت اطلاعات ممیزی
                allocation.IsDeleted = true;
                allocation.DeletedAt = _timeProvider.GetUtcNow().UtcDateTime;
                allocation.DeletedBy = _currentUser.UserId;

                await _context.SaveChangesAsync();
            });
    }
}
