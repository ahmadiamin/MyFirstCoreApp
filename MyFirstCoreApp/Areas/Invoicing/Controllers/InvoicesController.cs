using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using MyFirstCoreApp.Application.Common.Interfaces;
using MyFirstCoreApp.Application.Common.Models;
using MyFirstCoreApp.Application.Common.Utilities;
using MyFirstCoreApp.Application.Interfaces;
using MyFirstCoreApp.Application.Attachments;
using MyFirstCoreApp.Application.Invoicing;
using MyFirstCoreApp.Areas.Invoicing.ViewModels.Invoice;
using MyFirstCoreApp.Areas.Invoicing.ViewModels.InvoiceReturn;
using MyFirstCoreApp.Domain.Enums;
using MyFirstCoreApp.Infrastructure.Persistence;
using Stimulsoft.Report;
using Stimulsoft.Report.Components;
using System.Data;

namespace MyFirstCoreApp.Areas.Invoicing.Controllers;

[Area("Invoicing")]
[Authorize]
public class InvoicesController : Controller
{
    private const int MaxPageSize = 200;
    private const string InvalidDateMessage = "تاریخ نامعتبر است. نمونه‌ی درست: 1405/01/10";
    private const string NoTenantMessage = "شرکت فعال مشخص نیست.";
    private const string UnexpectedErrorMessage = "خطای غیرمنتظره رخ داد. لطفاً دوباره تلاش کنید.";
    private const string InvoiceImageDescription = "InvoiceImage";

    private readonly ApplicationDbContext _context;
    private readonly ICurrentTenant _currentTenant;
    private readonly IInvoiceService _invoiceService;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<InvoicesController> _logger;
    private readonly IStockBalanceService _stockBalanceService;
    private readonly IAttachmentService _attachments;

    public InvoicesController(
        ApplicationDbContext context,
        ICurrentTenant currentTenant,
        IInvoiceService invoiceService,
        TimeProvider timeProvider,
        ILogger<InvoicesController> logger,
        IStockBalanceService stockBalanceService,
        IAttachmentService attachments)
    {
        _context = context;
        _currentTenant = currentTenant;
        _invoiceService = invoiceService;
        _timeProvider = timeProvider;
        _logger = logger;
        _stockBalanceService = stockBalanceService;
        _attachments = attachments;
    }

    // ============================================
    // Index
    // ============================================

    // GET: /Invoicing/Invoices
    [Authorize(Policy = "Invoice.View")]
    public IActionResult Index(InvoiceType? invoiceType = null)
    {
        ViewBag.InvoiceType = invoiceType;
        return View();
    }

    // POST: /Invoicing/Invoices/GetData
    [HttpPost]
    [Authorize(Policy = "Invoice.View")]
    public async Task<IActionResult> GetData([FromBody] AgGridRequest request, [FromQuery] InvoiceType? invoiceType = null)
    {
        var tenantId = _currentTenant.TenantId;
        if (!tenantId.HasValue) return Json(new { success = false });

        var query = _context.Invoices
            .Where(x => x.TenantId == tenantId.Value);

        if (invoiceType.HasValue)
            query = query.Where(x => x.InvoiceType == invoiceType.Value);

        if (!string.IsNullOrWhiteSpace(request.Search))
        {
            var s = PersianDate.NormalizeDigits(request.Search.Trim());
            query = query.Where(x =>
                x.Number.ToString().Contains(s) ||
                x.DisplayNumber.Contains(s) ||
                (x.Description != null && x.Description.Contains(s)) ||
                (x.Contact != null && x.Contact.Name.Contains(s)));
        }

        var total = await query.CountAsync();

        query = request.SortBy switch
        {
            "number" => request.SortDir == "asc" ? query.OrderBy(x => x.Number) : query.OrderByDescending(x => x.Number),
            "date" => request.SortDir == "asc" ? query.OrderBy(x => x.Date) : query.OrderByDescending(x => x.Date),
            "totalAmount" => request.SortDir == "asc" ? query.OrderBy(x => x.TotalAmount) : query.OrderByDescending(x => x.TotalAmount),
            _ => query.OrderByDescending(x => x.Date).ThenByDescending(x => x.Number)
        };

        var startRow = Math.Max(request.StartRow, 0);
        var pageSize = Math.Clamp(request.EndRow - request.StartRow, 1, MaxPageSize);

        var rows = await query
            .Skip(startRow)
            .Take(pageSize)
            .Select(x => new
            {
                x.Id,
                x.Number,
                x.DisplayNumber,
                x.Date,
                x.DueDate,
                x.InvoiceType,
                ContactName = x.Contact != null ? x.Contact.Name : null,
                x.TotalAmount,
                x.PaidAmount,
                x.SettlementDiscount,
                x.Status,
                x.NextFollowUpDate,
                HistoryCount = x.Histories.Count,
                x.AppliedCreditAmount
            })
            .ToListAsync();

        // تاریخ شمسی و نام‌ها سمت سرور؛ مانده فقط از InvoiceBalance
        // (قبلاً مانده بدون تخفیف تسویه حساب می‌شد)
        var today = _timeProvider.Today();

        var items = rows.Select(x => new
        {
            id = x.Id,
            number = string.IsNullOrWhiteSpace(x.DisplayNumber) ? x.Number.ToString() : x.DisplayNumber,
            date = PersianDate.Format(x.Date),
            dueDate = PersianDate.Format(x.DueDate),
            // معوق = قطعی + دارای باقی‌مانده + سررسید قبل از امروز (بدون سررسید هیچ‌وقت معوق نیست)
            isOverdue = x.Status == InvoiceStatus.Posted
                        && x.DueDate.HasValue
                        && x.DueDate.Value < today
                        && InvoiceBalance.Remaining(
                            x.TotalAmount,
                            x.PaidAmount,
                            x.SettlementDiscount,
                            x.AppliedCreditAmount) > 0,
            invoiceType = (int)x.InvoiceType,
            invoiceTypeName = GetInvoiceTypeName(x.InvoiceType),
            contactName = x.ContactName,
            totalAmount = x.TotalAmount,
            paidAmount = x.PaidAmount,
            remainingAmount = InvoiceBalance.Remaining(
                x.TotalAmount,
                x.PaidAmount,
                x.SettlementDiscount,
                x.AppliedCreditAmount),
            status = (int)x.Status,
            statusName = GetStatusName(x.Status),
            nextFollowUpDate = PersianDate.Format(x.NextFollowUpDate),
            historyCount = x.HistoryCount
        });

        return Json(new { success = true, rows = items, lastRow = total });
    }

    // ============================================
    // Create
    // ============================================

    // GET: /Invoicing/Invoices/Create
    [Authorize(Policy = "Invoice.Create")]
    public async Task<IActionResult> Create(InvoiceType invoiceType = InvoiceType.Sale)
    {
        var tenantId = _currentTenant.TenantId;
        if (!tenantId.HasValue) return Forbid();

        var productOptions = await GetProductOptionsAsync();

        var model = new InvoiceFormViewModel
        {
            // فقط نمایشی؛ شماره‌ی نهایی هنگام ذخیره تعیین می‌شود
            Number = await _invoiceService.GetNextNumberAsync(tenantId.Value, invoiceType, _timeProvider.Today()),
            Date = PersianDate.Format(_timeProvider.Today()),
            InvoiceType = invoiceType,
            ContactOptions = await GetContactOptionsAsync(),
            ProjectOptions = await GetProjectOptionsAsync(tenantId.Value),
            InvoiceTypeOptions = GetInvoiceTypeOptions(),
            WarehouseOptions = await GetWarehouseOptionsAsync(tenantId.Value),
            Items = new List<InvoiceItemViewModel>
            {
                new() { ProductOptions = productOptions, Quantity = 1 }
            }
        };
        model.DefaultWarehouseId = GetDefaultWarehouseId(model.WarehouseOptions);

        if (model.Id > 0 && tenantId.HasValue)
            await PopulateOriginalPurchaseSummaryAsync(model, tenantId.Value);

        return View(model);
    }

    // POST: /Invoicing/Invoices/Create
    [HttpPost]
    [ValidateAntiForgeryToken]
    [RequestSizeLimit(6 * 1024 * 1024)]
    [Authorize(Policy = "Invoice.Create")]
    public async Task<IActionResult> Create(InvoiceFormViewModel model)
    {
        var tenantId = _currentTenant.TenantId;
        if (!tenantId.HasValue) return Forbid();
        
        if ((!model.ContactId.HasValue || model.ContactId.Value <= 0) && string.IsNullOrWhiteSpace(model.ContactName))
        {
            ModelState.AddModelError("", "لطفاً طرف حساب را انتخاب کنید.");
        }

        if (!PersianDate.TryParse(model.Date, out var date))
            ModelState.AddModelError(nameof(model.Date), InvalidDateMessage);

        var dueDate = ParseDueDate(model);

        if (!ModelState.IsValid)
        {
            await ReloadOptionsAsync(model);
            return View(model);
        }

        try
        {
            // طرف‌حساب/کالای جدید داخل همان تراکنش سرویس ساخته می‌شود؛
            // با خطا، هیچ رکورد یتیمی باقی نمی‌ماند.
            var preparedImage = await PrepareInvoiceImageAsync(model.InvoiceImage);
            var invoice = await _invoiceService.CreateAsync(ToRequest(model, date, dueDate), tenantId.Value);

            if (preparedImage != null)
            {
                try
                {
                    await SaveInvoiceImageAsync(invoice.Id, preparedImage);
                }
                catch
                {
                    await _invoiceService.DeleteAsync(invoice.Id, tenantId.Value);
                    throw;
                }
            }

            TempData["Success"] = $"فاکتور شماره {invoice.Number} با موفقیت ثبت شد.";
            if (invoice.InvoiceType == InvoiceType.Sale || invoice.InvoiceType == InvoiceType.Purchase)
                return RedirectToAction(nameof(Details), new { id = invoice.Id });

            return RedirectToAction(nameof(Index), new { invoiceType = (int)invoice.InvoiceType });
        }
        catch (InvalidOperationException ex)
        {
            ModelState.AddModelError("", ex.Message);
            await ReloadOptionsAsync(model);
            return View(model);
        }
    }

    // GET: /Invoicing/Invoices/Duplicate/5
    // کپی فقط فرم یک فاکتور جدید را آماده می‌کند؛ هیچ سند مالی یا پیوستی کپی نمی‌شود.
    [Authorize(Policy = "Invoice.Create")]
    public async Task<IActionResult> Duplicate(int id, InvoiceType? targetType = null)
    {
        var tenantId = _currentTenant.TenantId;
        if (!tenantId.HasValue) return Forbid();

        var source = await _context.Invoices
            .AsNoTracking()
            .Include(i => i.Items)
                .ThenInclude(i => i.Product)
            .Include(i => i.Contact)
            .FirstOrDefaultAsync(i => i.Id == id && i.TenantId == tenantId.Value);

        if (source == null) return NotFound();

        // فاکتور برگشتی مرجع برگشت را با خود حمل نمی‌کند؛ کپی آن به نوع عادی متناظر تبدیل می‌شود.
        var defaultType = source.InvoiceType switch
        {
            InvoiceType.SalesReturn => InvoiceType.Sale,
            InvoiceType.PurchaseReturn => InvoiceType.Purchase,
            _ => source.InvoiceType
        };
        var newType = targetType ?? defaultType;
        if (newType != InvoiceType.PreInvoice &&
            newType != InvoiceType.Sale &&
            newType != InvoiceType.Purchase)
            return BadRequest("نوع فاکتور مقصد برای کپی معتبر نیست.");

        var productOptions = await GetProductOptionsAsync();
        var warehouseOptions = await GetWarehouseOptionsAsync(tenantId.Value);

        var model = new InvoiceFormViewModel
        {
            Id = 0,
            Number = await _invoiceService.GetNextNumberAsync(tenantId.Value, newType),
            Date = PersianDate.Format(_timeProvider.Today()),
            DueDate = null,
            InvoiceType = newType,
            ContactId = source.ContactId,
            ContactName = source.Contact?.Name,
            ProjectId = source.ProjectId,
            // شماره فاکتور فروشنده و تصویر فاکتور خرید تکرار نمی‌شوند.
            SupplierInvoiceNumber = null,
            Description = source.Description,
            ContactOptions = await GetContactOptionsAsync(),
            ProjectOptions = await GetProjectOptionsAsync(tenantId.Value),
            InvoiceTypeOptions = GetInvoiceTypeOptions()
                .Where(x => x.Value == "1" || x.Value == "2" || x.Value == "3")
                .ToList(),
            WarehouseOptions = warehouseOptions,
            Items = source.Items.Select(item => new InvoiceItemViewModel
            {
                Id = 0,
                OriginalInvoiceItemId = 0,
                ProductId = item.ProductId,
                ProductName = item.Product?.Name,
                TrackInventory = item.Product?.TrackInventory,
                IsDecimalQuantity = item.Product?.IsDecimalQuantity ?? false,
                WarehouseId = item.WarehouseId,
                ProjectId = item.ProjectId,
                Description = item.Description,
                Quantity = item.Quantity,
                UnitPrice = item.UnitPrice,
                DiscountPercent = item.DiscountPercent,
                TaxRate = item.TaxRate,
                ProductOptions = productOptions
            }).ToList()
        };

        if (model.Items.Count == 0)
            model.Items.Add(new InvoiceItemViewModel { ProductOptions = productOptions, Quantity = 1 });

        model.DefaultWarehouseId = GetDefaultWarehouseId(warehouseOptions);
        ViewBag.IsCopyMode = true;
        ViewBag.CopySourceNumber = source.Number;
        return View("Create", model);
    }

    // ============================================
    // Edit
    // ============================================

    // GET: /Invoicing/Invoices/Edit/5
    [Authorize(Policy = "Invoice.Edit")]
    public async Task<IActionResult> Edit(int id)
    {
        var tenantId = _currentTenant.TenantId;
        if (!tenantId.HasValue) return Forbid();

        var entity = await _context.Invoices
            .Include(i => i.Items)
                .ThenInclude(it => it.Product)
            .Include(i => i.Contact)
            .FirstOrDefaultAsync(i => i.Id == id && i.TenantId == tenantId.Value);

        if (entity == null) return NotFound();

        if (entity.Status == InvoiceStatus.Posted)
        {
            TempData["Error"] = "فاکتور قطعی قابل ویرایش نیست.";
            return RedirectToAction(nameof(Index), new { invoiceType = (int)entity.InvoiceType });
        }

        // فقط Draft یا Revised قابل ویرایش
        if (entity.Status != InvoiceStatus.Draft && entity.Status != InvoiceStatus.Revised)
        {
            TempData["Error"] = "فقط فاکتور پیش‌نویس یا پیش‌فاکتور اصلاح‌شده قابل ویرایش است.";
            return RedirectToAction(nameof(Index), new { invoiceType = (int)entity.InvoiceType });
        }

        var productOptions = await GetProductOptionsAsync();

        var model = new InvoiceFormViewModel
        {
            Id = entity.Id,
            Number = entity.Number,
            DisplayNumber = entity.DisplayNumber,
            Date = PersianDate.Format(entity.Date),
            DueDate = entity.DueDate.HasValue ? PersianDate.Format(entity.DueDate.Value) : null,
            InvoiceType = entity.InvoiceType,
            ContactId = entity.ContactId,
            ProjectId = entity.ProjectId,
            ContactName = entity.Contact?.Name,
            SupplierInvoiceNumber = entity.SupplierInvoiceNumber,
            Description = entity.Description,
            ContactOptions = await GetContactOptionsAsync(),
            ProjectOptions = await GetProjectOptionsAsync(tenantId.Value),
            InvoiceTypeOptions = GetInvoiceTypeOptions(),
            Items = entity.Items.Select(it => new InvoiceItemViewModel
            {
                Id = it.Id,
                OriginalInvoiceItemId = it.ReferenceInvoiceItemId ?? 0,
                ProductId = it.ProductId,
                WarehouseId = it.WarehouseId,
                ProjectId = it.ProjectId,
                TrackInventory = it.Product?.TrackInventory,
                IsDecimalQuantity = it.Product?.IsDecimalQuantity ?? false,
                ProductName = it.Product?.Name,
                Description = it.Description,
                Quantity = it.Quantity,
                UnitPrice = it.UnitPrice,
                DiscountPercent = it.DiscountPercent,
                TaxRate = it.TaxRate,
                ProductOptions = productOptions
            }).ToList(),
            WarehouseOptions = await GetWarehouseOptionsAsync(tenantId.Value)
        };
        model.DefaultWarehouseId = GetDefaultWarehouseId(model.WarehouseOptions);
        await PopulateOriginalPurchaseSummaryAsync(model, tenantId.Value);
        ViewBag.InvoiceImageExists = await GetInvoiceImageAttachmentAsync(entity.Id) != null;

        return View(model);
    }

    // POST: /Invoicing/Invoices/Edit/5
    [HttpPost]
    [ValidateAntiForgeryToken]
    [RequestSizeLimit(6 * 1024 * 1024)]
    [Authorize(Policy = "Invoice.Edit")]
    public async Task<IActionResult> Edit(int id, InvoiceFormViewModel model)
    {
        var tenantId = _currentTenant.TenantId;
        if (!tenantId.HasValue) return Forbid();
        if ((!model.ContactId.HasValue || model.ContactId.Value <= 0) && string.IsNullOrWhiteSpace(model.ContactName))
        {
            ModelState.AddModelError("", "لطفاً طرف حساب را انتخاب کنید.");
        }

        if (id != model.Id) return BadRequest();

        // مرجع برگشت از خرید از خود رکورد موجود خوانده می‌شود؛
        // هیچ مقدار ارسالی از مرورگر نمی‌تواند آن را تغییر دهد یا دور بزند.
        var existingInvoice = await _context.Invoices
            .AsNoTracking()
            .Where(i => i.Id == id && i.TenantId == tenantId.Value)
            .Select(i => new { i.InvoiceType, i.ReferenceInvoiceId })
            .FirstOrDefaultAsync();

        if (existingInvoice == null) return NotFound();

        var isPurchaseReturn = existingInvoice.InvoiceType == InvoiceType.PurchaseReturn;

        if (isPurchaseReturn)
        {
            var hasValidPurchaseReference = existingInvoice.ReferenceInvoiceId.HasValue &&
                await _context.Invoices.AnyAsync(i =>
                    i.Id == existingInvoice.ReferenceInvoiceId.Value &&
                    i.TenantId == tenantId.Value &&
                    i.InvoiceType == InvoiceType.Purchase);

            if (!hasValidPurchaseReference)
                ModelState.AddModelError("", "فاکتور برگشت از خرید به فاکتور خرید مرجع معتبر متصل نیست؛ ویرایش آن امکان‌پذیر نیست.");
        }

        if (!PersianDate.TryParse(model.Date, out var date))
            ModelState.AddModelError(nameof(model.Date), InvalidDateMessage);

        var dueDate = ParseDueDate(model);

        if (!ModelState.IsValid)
        {
            await ReloadOptionsAsync(model);
            return View(model);
        }

        try
        {
            // سرویس: وضعیت قابل ویرایش، ثابت بودن نوع فاکتور، اعتبارسنجی، محاسبه و ذخیره‌ی اتمیک
            var preparedImage = await PrepareInvoiceImageAsync(model.InvoiceImage);
            var updateRequest = ToRequest(model, date, dueDate);
            if (isPurchaseReturn)
                await _invoiceService.UpdateReturnAsync(updateRequest, tenantId.Value);
            else
                await _invoiceService.UpdateAsync(updateRequest, tenantId.Value);
            if (preparedImage != null)
                await SaveInvoiceImageAsync(id, preparedImage);

            TempData["Success"] = $"فاکتور شماره {model.Number} با موفقیت ویرایش شد.";
            return RedirectToAction(nameof(Index), new { invoiceType = (int)model.InvoiceType });
        }
        catch (InvalidOperationException ex)
        {
            ModelState.AddModelError("", ex.Message);
            await ReloadOptionsAsync(model);
            return View(model);
        }
    }

    // ============================================
    // Details
    // ============================================

    // GET: /Invoicing/Invoices/Details/5
    [Authorize(Policy = "Invoice.View")]
    public async Task<IActionResult> Details(int id)
    {
        var tenantId = _currentTenant.TenantId;
        if (!tenantId.HasValue) return Forbid();

        var entity = await _context.Invoices
            .Include(i => i.Contact)
            .Include(i => i.Items)
                .ThenInclude(it => it.Product)
            .Include(i => i.Items)
                .ThenInclude(it => it.Warehouse)
            .Include(i => i.Items)
                .ThenInclude(it => it.Project)
            .Include(i => i.Project)
            .Include(i => i.Transaction)
            .Include(i => i.Histories)
            .Include(i => i.ReferenceInvoice)
            .FirstOrDefaultAsync(i => i.Id == id && i.TenantId == tenantId.Value);

        if (entity == null) return NotFound();

        var productIds = entity.Items.Select(x => x.ProductId).Distinct().ToList();
        var productImageRows = await _context.Attachments
            .AsNoTracking()
            .Where(a => a.TenantId == tenantId.Value &&
                        a.EntityType == AttachmentEntityType.Product &&
                        productIds.Contains(a.EntityId) && a.ContentType.StartsWith("image/"))
            .OrderBy(a => a.Id)
            .Select(a => new { ProductId = a.EntityId, AttachmentId = a.Id })
            .ToListAsync();
        ViewBag.ProductImageUrls = productImageRows
            .GroupBy(x => x.ProductId)
            .ToDictionary(
                x => x.Key,
                x => Url.Action("Download", "Attachments", new { area = "", id = x.First().AttachmentId })!);

        // فاکتورهای برگشتی مرتبط با فاکتور اصلی (محدود به همان مستأجر)
        ViewBag.ReturnInvoices = await _context.Invoices
            .AsNoTracking()
            .Where(i => i.TenantId == tenantId.Value && i.ReferenceInvoiceId == entity.Id)
            .OrderByDescending(i => i.Date)
            .ThenByDescending(i => i.Number)
            .ToListAsync();

        // اعتبارهای تخصیص‌یافته به فاکتور خرید فعلی
        ViewBag.CreditAllocations = await _context.InvoiceCreditAllocations
            .AsNoTracking()
            .Include(a => a.CreditInvoice)
            .Where(a =>
                a.TenantId == tenantId.Value &&
                a.TargetInvoiceId == entity.Id)
            .OrderByDescending(a => a.Id)
            .ToListAsync();

        return View(entity);
    }

    // ============================================
    // برگشت از فروش / برگشت از خرید
    // ============================================

    // GET: /Invoicing/Invoices/Return/5
    [HttpGet]
    [Authorize(Policy = "Invoice.Create")]
    public async Task<IActionResult> Return(int id)
    {
        var tenantId = _currentTenant.TenantId;
        if (!tenantId.HasValue) return Forbid();

        try
        {
            var model = await BuildReturnViewModelAsync(
                id,
                PersianDate.Format(_timeProvider.Today()),
                null,
                null,
                tenantId.Value);

            if (model.Items.Count == 0)
            {
                TempData["Error"] = "تمام اقلام این فاکتور قبلاً برگشت داده شده‌اند.";
                return RedirectToAction(nameof(Details), new { id });
            }

            return View(model);
        }
        catch (InvalidOperationException ex)
        {
            TempData["Error"] = ex.Message;
            return RedirectToAction(nameof(Details), new { id });
        }
    }
    // POST: /Invoicing/Invoices/Return
    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Policy = "Invoice.Create")]
    public async Task<IActionResult> Return(InvoiceReturnViewModel model)
    {
        var tenantId = _currentTenant.TenantId;
        if (!tenantId.HasValue) return Forbid();

        if (!PersianDate.TryParse(model.Date, out var date))
            ModelState.AddModelError(nameof(model.Date), InvalidDateMessage);

        var requestedItems = model.Items?
            .Where(x => x.ReturnQuantity > 0)
            .Select(x => new InvoiceReturnItemRequest
            {
                OriginalInvoiceItemId = x.OriginalInvoiceItemId,
                Quantity = x.ReturnQuantity
            })
            .ToList() ?? new List<InvoiceReturnItemRequest>();

        if (requestedItems.Count == 0)
            ModelState.AddModelError(nameof(model.Items), "برای حداقل یک قلم، مقدار برگشتی وارد کنید.");

        if (!ModelState.IsValid)
        {
            model = await BuildReturnViewModelAsync(
                model.OriginalInvoiceId,
                model.Date,
                model.Description,
                model.Items,
                tenantId.Value);
            return View(model);
        }

        try
        {
            var invoice = await _invoiceService.CreateReturnAsync(
                new InvoiceReturnRequest
                {
                    OriginalInvoiceId = model.OriginalInvoiceId,
                    Date = date,
                    Description = model.Description,
                    Items = requestedItems
                },
                tenantId.Value);

            TempData["Success"] = $"پیش‌نویس برگشت شماره {invoice.Number} ایجاد شد.";
            return RedirectToAction(nameof(Details), new { id = invoice.Id });
        }
        catch (InvalidOperationException ex)
        {
            ModelState.AddModelError("", ex.Message);
            model = await BuildReturnViewModelAsync(
                model.OriginalInvoiceId,
                model.Date,
                model.Description,
                model.Items,
                tenantId.Value);
            return View(model);
        }
    }

    private async Task<InvoiceReturnViewModel> BuildReturnViewModelAsync(
        int originalInvoiceId,
        string? date,
        string? description,
        IEnumerable<InvoiceReturnItemViewModel>? submittedItems,
        int tenantId)
    {
        var original = await _context.Invoices
            .AsNoTracking()
            .Include(x => x.Contact)
            .FirstOrDefaultAsync(x =>
                x.Id == originalInvoiceId &&
                x.TenantId == tenantId)
            ?? throw new InvalidOperationException("فاکتور اصلی پیدا نشد.");

        var returnableItems = await _invoiceService.GetReturnableItemsAsync(
            originalInvoiceId,
            tenantId);

        var submittedQuantities = submittedItems?
            .GroupBy(x => x.OriginalInvoiceItemId)
            .ToDictionary(g => g.Key, g => g.First().ReturnQuantity)
            ?? new Dictionary<int, decimal>();

        return new InvoiceReturnViewModel
        {
            OriginalInvoiceId = original.Id,
            OriginalInvoiceNumber = original.Number,
            ContactName = original.Contact?.Name ?? "",
            OriginalInvoiceAmount = original.TotalAmount,
            OriginalInvoiceRemainingAmount = Math.Max(0m, InvoiceBalance.Remaining(original)),
            ReturnTypeName = original.InvoiceType == InvoiceType.Sale
                ? "برگشت از فروش"
                : "برگشت از خرید",
            Date = string.IsNullOrWhiteSpace(date)
                ? PersianDate.Format(_timeProvider.Today())
                : date,
            Description = description,
            Items = returnableItems.Select(x => new InvoiceReturnItemViewModel
            {
                OriginalInvoiceItemId = x.OriginalInvoiceItemId,
                ProductName = x.ProductName,
                OriginalQuantity = x.OriginalQuantity,
                ReturnedQuantity = x.ReturnedQuantity,
                RemainingQuantity = x.RemainingQuantity,
                IsDecimalQuantity = x.IsDecimalQuantity,
                UnitPrice = x.UnitPrice,
                DiscountPercent = x.DiscountPercent,
                TaxRate = x.TaxRate,
                ReturnQuantity = submittedQuantities.GetValueOrDefault(x.OriginalInvoiceItemId)
            }).ToList()
        };
    }

    // ============================================
    // Delete / Post / Unpost / Convert / Settle  (AJAX)
    // ============================================

    // POST: /Invoicing/Invoices/Delete
    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Policy = "Invoice.Delete")]
    public Task<IActionResult> Delete(int id)
        => RunAjaxAsync(tenantId => _invoiceService.DeleteAsync(id, tenantId), "فاکتور با موفقیت حذف شد.");

    // POST: /Invoicing/Invoices/Post
    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Policy = "Invoice.Post")]
    public Task<IActionResult> Post(int id)
        => RunAjaxAsync(tenantId => _invoiceService.PostAsync(id, tenantId), "فاکتور قطعی شد.");

    // POST: /Invoicing/Invoices/Unpost
    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Policy = "Invoice.Post")]
    public Task<IActionResult> Unpost(int id)
        => RunAjaxAsync(tenantId => _invoiceService.UnpostAsync(id, tenantId), "فاکتور به پیش‌نویس برگشت.");

    // POST: /Invoicing/Invoices/Convert
    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Policy = "Invoice.Create")]
    public async Task<IActionResult> Convert(int id)
    {
        var tenantId = _currentTenant.TenantId;
        if (!tenantId.HasValue)
            return Json(new { success = false, message = NoTenantMessage });

        try
        {
            var saleInvoice = await _invoiceService.ConvertToInvoiceAsync(id, tenantId.Value);
            return Json(new { success = true, newId = saleInvoice.Id, message = "پیش‌فاکتور به فاکتور فروش تبدیل شد." });
        }
        catch (InvalidOperationException ex)
        {
            return Json(new { success = false, message = ex.Message });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Invoice conversion failed");
            return Json(new { success = false, message = UnexpectedErrorMessage });
        }
    }

    // POST: /Invoicing/Invoices/SettleWithDiscount
    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Policy = "Invoice.Edit")]
    public Task<IActionResult> SettleWithDiscount(int id, decimal discountAmount)
        => RunAjaxAsync(
            tenantId => _invoiceService.SettleWithDiscountAsync(id, tenantId, discountAmount),
            "تسویه با تخفیف با موفقیت انجام شد.");
    // ============================================
    // تخصیص اعتبار برگشت خرید
    // ============================================

    // GET: /Invoicing/Invoices/GetAvailableCredits?contactId=5
    [HttpGet]
    [Authorize(Policy = "Invoice.View")]
    public async Task<IActionResult> GetAvailableCredits(int contactId)
    {
        var tenantId = _currentTenant.TenantId;

        if (!tenantId.HasValue)
            return Json(new { success = false, message = NoTenantMessage });

        try
        {
            if (contactId <= 0)
                return Json(new { success = false, message = "طرف حساب معتبر نیست." });

            var credits = await _invoiceService.GetAvailableCreditsAsync(
                contactId,
                tenantId.Value);
            return Json(new
            {
                success = true,
                data = credits.Select(x => new
                {
                    x.CreditInvoiceId,
                    x.CreditInvoiceNumber,
                    CreditInvoiceDate = PersianDate.Format(x.CreditInvoiceDate),
                    x.CreditAmount,
                    x.AllocatedAmount,
                    x.AvailableAmount
                })
            });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to get available invoice credits");
            return Json(new { success = false, message = UnexpectedErrorMessage });
        }
    }

    // POST: /Invoicing/Invoices/AllocateCredit
    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Policy = "Invoice.Edit")]
    public Task<IActionResult> AllocateCredit(
        int creditInvoiceId,
        int targetInvoiceId,
        decimal amount,
        string? description)
    {
        return RunAjaxAsync(
            tenantId => _invoiceService.AllocateCreditAsync(
                creditInvoiceId,
                targetInvoiceId,
                amount,
                tenantId,
                description),
            "اعتبار با موفقیت به فاکتور خرید تخصیص داده شد.");
    }

    // POST: /Invoicing/Invoices/CancelCreditAllocation
    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Policy = "Invoice.Edit")]
    public Task<IActionResult> CancelCreditAllocation(int id)
    {
        return RunAjaxAsync(
            tenantId => _invoiceService.CancelCreditAllocationAsync(id, tenantId),
            "تخصیص اعتبار با موفقیت لغو شد و اعتبار مجدداً آزاد گردید.");
    }
    // ============================================
    // تمدید سررسید  (AJAX)
    // ============================================

    // POST: /Invoicing/Invoices/ExtendDueDate
    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Policy = "Invoice.Edit")]
    public Task<IActionResult> ExtendDueDate(int id, string? newDueDate, string? reason)
    {
        DateOnly? due = null;
        if (!string.IsNullOrWhiteSpace(newDueDate))
        {
            if (!PersianDate.TryParse(newDueDate, out var parsed))
                return Task.FromResult<IActionResult>(Json(new { success = false, message = InvalidDateMessage }));
            due = parsed;
        }

        return RunAjaxAsync(
            tenantId => _invoiceService.ExtendDueDateAsync(id, tenantId, due, reason),
            due.HasValue ? "سررسید فاکتور تغییر کرد." : "تاریخ سررسید فاکتور حذف شد.");
    }

    // ============================================
    // گردش کار پیش‌فاکتور  (AJAX)
    // ============================================

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Policy = "Invoice.Edit")]
    public Task<IActionResult> MarkAsSent(int id)
        => RunAjaxAsync(tenantId => _invoiceService.MarkAsSentAsync(id, tenantId), "پیش‌فاکتور به مشتری ارسال شد.");

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Policy = "Invoice.Edit")]
    public Task<IActionResult> MarkAsRevised(int id, string? description)
        => RunAjaxAsync(tenantId => _invoiceService.MarkAsRevisedAsync(id, tenantId, description), "پیش‌فاکتور اصلاح شد.");

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Policy = "Invoice.Edit")]
    public Task<IActionResult> MarkAsApproved(int id, string? description)
        => RunAjaxAsync(tenantId => _invoiceService.MarkAsApprovedAsync(id, tenantId, description), "پیش‌فاکتور تایید شد.");

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Policy = "Invoice.Edit")]
    public Task<IActionResult> MarkAsRejected(int id, string? reason)
        => RunAjaxAsync(tenantId => _invoiceService.MarkAsRejectedAsync(id, tenantId, reason), "پیش‌فاکتور رد شد.");

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Policy = "Invoice.Edit")]
    public Task<IActionResult> MarkAsPostponed(int id, string nextFollowUpDate, string? reason)
    {
        // تاریخ نامعتبر دیگر بی‌صدا به «امروز» تبدیل نمی‌شود
        if (!PersianDate.TryParse(nextFollowUpDate, out var nextDate))
            return Task.FromResult<IActionResult>(Json(new { success = false, message = "تاریخ پیگیری نامعتبر است." }));

        return RunAjaxAsync(
            tenantId => _invoiceService.MarkAsPostponedAsync(id, tenantId, nextDate, reason),
            "پیش‌فاکتور به تعویق افتاد.");
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Policy = "Invoice.Edit")]
    public Task<IActionResult> MarkAsCancelled(int id, string? reason)
        => RunAjaxAsync(tenantId => _invoiceService.MarkAsCancelledAsync(id, tenantId, reason), "پیش‌فاکتور لغو شد.");

    // ============================================
    // AJAX: جستجو و قیمت
    // ============================================

    // GET: /Invoicing/Invoices/GetProductPrice?id=5
    [HttpGet]
    [Authorize(Policy = "Invoice.Create")]
    public async Task<IActionResult> GetProductPrice(int id)
    {
        var tenantId = _currentTenant.TenantId;
        if (!tenantId.HasValue) return Json(new { success = false });

        var product = await _context.Products
            .FirstOrDefaultAsync(p => p.Id == id && p.TenantId == tenantId.Value);

        if (product == null) return Json(new { success = false });

        return Json(new
        {
            success = true,
            salePrice = product.SalePrice,
            taxRate = product.TaxRate ?? 0
        });
    }

    // GET: /Invoicing/Invoices/SearchContacts?q=علی
    [HttpGet]
    [Authorize(Policy = "Invoice.View")]
    public async Task<IActionResult> SearchContacts(string q = "", int type = 0)
    {
        var tenantId = _currentTenant.TenantId;
        if (!tenantId.HasValue) return Json(new { success = false });

        var query = _context.Contacts
            .Where(c => c.TenantId == tenantId.Value && c.IsActive);

        if (type == 1)
            query = query.Where(c => c.ContactType == ContactType.Customer || c.ContactType == ContactType.Both);
        else if (type == 2)
            query = query.Where(c => c.ContactType == ContactType.Supplier || c.ContactType == ContactType.Both);

        if (!string.IsNullOrWhiteSpace(q))
        {
            q = PersianDate.NormalizeDigits(q.Trim());
            query = query.Where(c => c.Name.Contains(q) || (c.Mobile != null && c.Mobile.Contains(q)));
        }

        var items = await query
            .OrderBy(c => c.Name)
            .Take(50)
            .Select(c => new
            {
                id = c.Id,
                name = c.Name,
                mobile = c.Mobile
            })
            .ToListAsync();

        return Json(new { success = true, data = items });
    }

    // GET: /Invoicing/Invoices/SearchProducts?q=لپ
    [HttpGet]
    [Authorize(Policy = "Invoice.View")]
    public async Task<IActionResult> SearchProducts(
        string q = "",
        InvoiceType? invoiceType = null,
        int? warehouseId = null)
    {
        var tenantId = _currentTenant.TenantId;
        if (!tenantId.HasValue)
            return Json(new { success = false });

        var query = _context.Products
            .Where(p => p.TenantId == tenantId.Value && p.IsActive);

        if (invoiceType is InvoiceType.Sale or InvoiceType.PreInvoice)
            query = query.Where(p => p.IsSaleable);

        if (!string.IsNullOrWhiteSpace(q))
        {
            q = PersianDate.NormalizeDigits(q.Trim());

            query = query.Where(p =>
                p.Name.Contains(q) ||
                (p.Code != null && p.Code.Contains(q)) ||
                (p.Barcode != null && p.Barcode.Contains(q)));
        }

        var items = await query
            .OrderBy(p => p.Name)
            .Take(50)
            .Select(p => new
            {
                id = p.Id,
                name = p.Name,
                code = p.Code,
                salePrice = invoiceType == InvoiceType.Purchase
                    ? p.LastPurchasePrice
                    : p.SalePrice,
                unitName = p.Unit != null ? p.Unit.Name : "عدد",
                taxRate = p.TaxRate ?? 0,
                trackInventory = p.TrackInventory,
                isDecimalQuantity = p.IsDecimalQuantity
            })
            .ToListAsync();

        var productIds = items.Select(p => p.id).ToList();
        var productImageRows = await _context.Attachments
            .AsNoTracking()
            .Where(a => a.EntityType == AttachmentEntityType.Product && productIds.Contains(a.EntityId) &&
                        a.ContentType.StartsWith("image/"))
            .OrderBy(a => a.Id)
            .Select(a => new { ProductId = a.EntityId, AttachmentId = a.Id })
            .ToListAsync();
        var productImageIds = productImageRows
            .GroupBy(x => x.ProductId)
            .ToDictionary(x => x.Key, x => x.First().AttachmentId);

        var behaviorSetting = await _context.InvoiceBehaviorSettings
            .AsNoTracking()
            .FirstOrDefaultAsync(x => x.TenantId == tenantId.Value);

        var showStock = behaviorSetting?.ShowStockInInvoice ?? true;

        Dictionary<int, decimal> stockBalances = new();
        if (showStock)
        {
            // اگر انبار مشخص نشده، انبار پیش‌فرض شرکت را پیدا کن.
            if (!warehouseId.HasValue || warehouseId.Value <= 0)
            {
                var warehouseOptions = await GetWarehouseOptionsAsync(tenantId.Value);
                warehouseId = GetDefaultWarehouseId(warehouseOptions);
            }

            if (warehouseId.HasValue)
            {
                var balances = await _stockBalanceService.GetWarehouseBalancesAsync(
                    warehouseId.Value,
                    tenantId.Value);

                stockBalances = balances.ToDictionary(
                    x => x.ProductId,
                    x => x.Quantity);
            }
        }

        var data = items.Select(p => new
        {
            p.id,
            p.name,
            p.code,
            p.salePrice,
            p.unitName,
            p.taxRate,
            p.trackInventory,
            p.isDecimalQuantity,
            imageUrl = productImageIds.TryGetValue(p.id, out var imageId)
                ? Url.Action("Download", "Attachments", new { area = "", id = imageId })
                : null,
            stock = showStock && p.trackInventory
                ? stockBalances.GetValueOrDefault(p.id, 0)
                : (decimal?)null
        });

        return Json(new
        {
            success = true,
            showStock,
            data
        });
    }

    // GET: /Invoicing/Invoices/Print/5?showBalance=true
    [Authorize(Policy = "Invoice.View")]
    public async Task<IActionResult> Print(
        int id,
        bool showBalance = true)
    {
        var tenantId = _currentTenant.TenantId;

        if (!tenantId.HasValue)
            return Forbid();

        var invoice = await _context.Invoices
            .AsNoTracking()
            .Include(i => i.Transaction)
            .Include(i => i.Contact)
            .Include(i => i.Items)
                .ThenInclude(i => i.Product)
                    .ThenInclude(p => p.Unit)
            .FirstOrDefaultAsync(i =>
                i.Id == id &&
                i.TenantId == tenantId.Value);

        if (invoice == null)
            return NotFound();

        var tenant = await _context.Tenants
            .AsNoTracking()
            .FirstOrDefaultAsync(t =>
                t.Id == tenantId.Value);

        if (tenant == null)
            return NotFound();

        decimal contactBalance = 0;

        if (showBalance && invoice.ContactId.HasValue)
        {
            var balanceQuery = _context.TransactionLines
                .AsNoTracking()
                .Where(l =>
                    l.TenantId == tenantId.Value &&
                    l.ContactId == invoice.ContactId.Value &&
                    !l.IsDeleted &&
                    !l.Transaction.IsDeleted &&
                    l.Transaction.IsPosted &&
                    l.Transaction.Date <= invoice.Date);

            var debit = await balanceQuery
                .SumAsync(l => (decimal?)l.Debit) ?? 0;

            var credit = await balanceQuery
                .SumAsync(l => (decimal?)l.Credit) ?? 0;

            contactBalance = debit - credit;
        }

        // در مرحله بعد، اطلاعات بالا به قالب Invoice.mrt
        // ارسال و خروجی PDF تولید می‌شود.
        return Ok(new
        {
            InvoiceId = invoice.Id,
            invoice.Number,
            invoice.Date,
            invoice.InvoiceType,
            CompanyName = tenant.LegalName ?? tenant.Name,
            ContactName = invoice.Contact?.Name,
            ItemCount = invoice.Items.Count,
            ShowBalance = showBalance,
            ContactBalance = contactBalance
        });
    }

    [HttpGet]
    [Authorize(Policy = "Invoice.View")]
    public Task<IActionResult> PrintPdf(int id)
        => PrintPdfCore(id, official: false);

    [HttpGet]
    [Authorize(Policy = "Invoice.View")]
    public Task<IActionResult> PrintOfficialPdf(int id)
        => PrintPdfCore(id, official: true);

    private async Task<IActionResult> PrintPdfCore(int id, bool official)
    {
        var tenantId = _currentTenant.TenantId;
        if (!tenantId.HasValue)
            return Forbid();

        var invoice = await _context.Invoices
            .AsNoTracking()
            .Include(i => i.Transaction)
            .Include(i => i.Contact)
            .Include(i => i.Items)
                .ThenInclude(i => i.Product)
                    .ThenInclude(p => p.Unit)
            .FirstOrDefaultAsync(i =>
                i.Id == id &&
                i.TenantId == tenantId.Value);

        if (invoice == null)
            return NotFound();

        var tenant = await _context.Tenants
            .AsNoTracking()
            .FirstOrDefaultAsync(t => t.Id == tenantId.Value);

        if (tenant == null)
            return NotFound();

        // چاپ فاکتور خرید به‌جای قالب گزارش، تصویر اسکن‌شده‌ی فاکتور فروشنده را دانلود می‌کند.
        if (invoice.InvoiceType == InvoiceType.Purchase)
        {
            var image = await GetInvoiceImageAttachmentAsync(invoice.Id);
            if (image == null)
                return NotFound("برای این فاکتور خرید هنوز تصویری بارگذاری نشده است.");

            var imageFile = await _attachments.OpenAsync(image.Id);
            if (imageFile.EntityType != AttachmentEntityType.Invoice ||
                imageFile.EntityId != invoice.Id ||
                !imageFile.ContentType.StartsWith("image/", StringComparison.OrdinalIgnoreCase))
            {
                await imageFile.Content.DisposeAsync();
                return NotFound();
            }

            return File(imageFile.Content, imageFile.ContentType, imageFile.FileName);
        }

        // اطلاعات ردیف‌های فاکتور
        var itemsTable = new DataTable("Invoices");
        itemsTable.Columns.Add("RowNumber", typeof(int));
        itemsTable.Columns.Add("ProductCode", typeof(string));
        itemsTable.Columns.Add("Description", typeof(string));
        itemsTable.Columns.Add("Quantity", typeof(decimal));
        itemsTable.Columns.Add("UnitName", typeof(string));
        itemsTable.Columns.Add("UnitPrice", typeof(decimal));
        itemsTable.Columns.Add("GrossAmount", typeof(decimal));
        itemsTable.Columns.Add("DiscountAmount", typeof(decimal));
        itemsTable.Columns.Add("NetAmount", typeof(decimal));
        itemsTable.Columns.Add("TaxAmount", typeof(decimal));
        itemsTable.Columns.Add("TotalWithTax", typeof(decimal));

        var rowNumber = 0;
        foreach (var item in invoice.Items)
        {
            var grossAmount = item.Quantity * item.UnitPrice;
            var netAmount = grossAmount - item.DiscountAmount;
            itemsTable.Rows.Add(
                ++rowNumber,
                item.Product?.Code ?? "",
                item.Description ?? item.Product?.Name ?? "",
                item.Quantity,
                item.Product?.Unit?.Name ?? "",
                item.UnitPrice,
                grossAmount,
                item.DiscountAmount,
                netAmount,
                item.TaxAmount,
                netAmount + item.TaxAmount);
        }

        var reportFileName = official ? "OfficialInvoice.mrt" : "Invoice.mrt";
        var reportPath = Path.Combine(
            AppContext.BaseDirectory,
            "Reports",
            reportFileName);

        if (!System.IO.File.Exists(reportPath))
            return Problem($"فایل قالب {reportFileName} پیدا نشد.");

        using var report = new StiReport();
        report.Load(reportPath);

        // اتصال اطلاعات ردیف‌ها به Business Object قالب
        report.RegBusinessObject("Invoices", itemsTable);

        // قالب رسمی، تصاویر هویتی همین شرکت را از مخزن امن پیوست‌ها دریافت می‌کند.
        if (official)
        {
            var logoBytes = await ReadTenantBrandingImageAsync(tenant.LogoAttachmentId, tenant.Id);
            var stampBytes = await ReadTenantBrandingImageAsync(tenant.StampAttachmentId, tenant.Id);
            var signatureBytes = await ReadTenantBrandingImageAsync(tenant.SignatureAttachmentId, tenant.Id);

            if (logoBytes is { Length: > 0 } && report.GetComponentByName("ImgLogo") is StiImage logoImage)
                logoImage.ImageBytes = logoBytes;

            if (stampBytes is { Length: > 0 } && report.GetComponentByName("ImgStamp") is StiImage stampImage)
                stampImage.ImageBytes = stampBytes;

            if (signatureBytes is { Length: > 0 } && report.GetComponentByName("ImgSignature") is StiImage signatureImage)
                signatureImage.ImageBytes = signatureBytes;
        }

        // ساختار ستون‌های Business Object از قبل در MRT تعریف شده است.
        report.Compile();

        // اطلاعات شرکت و فاکتور
        report["CompanyName"] = tenant.LegalName ?? tenant.Name ?? "";
        report["CompanyAddress"] = tenant.Address ?? "";
        report["CompanyPhone"] = tenant.Phone ?? "";

        var contact = invoice.Contact;
        var tenantIsBuyer = invoice.InvoiceType is InvoiceType.Purchase or InvoiceType.PurchaseReturn;

        var sellerName = tenantIsBuyer ? contact?.Name : tenant.LegalName ?? tenant.Name;
        var sellerNationalId = tenantIsBuyer ? contact?.NationalId : tenant.NationalId;
        var sellerEconomicCode = tenantIsBuyer ? contact?.EconomicCode : tenant.EconomicCode;
        var sellerRegistrationNumber = tenantIsBuyer ? contact?.RegistrationNumber : tenant.RegistrationNumber;
        var sellerAddress = tenantIsBuyer ? contact?.Address : tenant.Address;
        var sellerPostalCode = tenantIsBuyer ? contact?.PostalCode : tenant.PostalCode;
        var sellerPhone = tenantIsBuyer ? contact?.Phone ?? contact?.Mobile : tenant.Phone;

        var buyerName = tenantIsBuyer ? tenant.LegalName ?? tenant.Name : contact?.Name;
        var buyerNationalId = tenantIsBuyer ? tenant.NationalId : contact?.NationalId;
        var buyerEconomicCode = tenantIsBuyer ? tenant.EconomicCode : contact?.EconomicCode;
        var buyerRegistrationNumber = tenantIsBuyer ? tenant.RegistrationNumber : contact?.RegistrationNumber;
        var buyerAddress = tenantIsBuyer ? tenant.Address : contact?.Address;
        var buyerPostalCode = tenantIsBuyer ? tenant.PostalCode : contact?.PostalCode;
        var buyerPhone = tenantIsBuyer ? tenant.Phone : contact?.Phone ?? contact?.Mobile;

        report["SellerName"] = sellerName ?? "";
        report["SellerNationalId"] = sellerNationalId ?? "";
        report["SellerEconomicCode"] = sellerEconomicCode ?? "";
        report["SellerRegistrationNumber"] = sellerRegistrationNumber ?? "";
        report["SellerAddress"] = sellerAddress ?? "";
        report["SellerPostalCode"] = sellerPostalCode ?? "";
        report["SellerPhone"] = sellerPhone?.Replace("-", "") ?? "";

        report["BuyerName"] = buyerName ?? "";
        report["BuyerNationalId"] = buyerNationalId ?? "";
        report["BuyerEconomicCode"] = buyerEconomicCode ?? "";
        report["BuyerRegistrationNumber"] = buyerRegistrationNumber ?? "";
        report["BuyerAddress"] = buyerAddress ?? "";
        report["BuyerPostalCode"] = buyerPostalCode ?? "";
        report["BuyerPhone"] = buyerPhone?.Replace("-", "") ?? "";

        report["InvoiceTitle"] = invoice.InvoiceType switch
        {
            InvoiceType.PreInvoice => "پیش‌فاکتور",
            InvoiceType.Sale => "فاکتور فروش",
            InvoiceType.Purchase => "فاکتور خرید",
            InvoiceType.SalesReturn => "برگشت از فروش",
            InvoiceType.PurchaseReturn => "برگشت از خرید",
            _ => "فاکتور"
        };

        var invoiceDisplayNumber = string.IsNullOrWhiteSpace(invoice.DisplayNumber) ? invoice.Number.ToString() : invoice.DisplayNumber;
        // Keep the mixed Latin/digit invoice code in left-to-right order inside the RTL Stimulsoft report text.
        report["InvoiceNumber"] = $"\u202A{invoiceDisplayNumber}\u202C";
        // Only show the accounting document label when a real, posted document number exists.
        // Draft/legacy linked transactions can have the default Number = 0.
        var accountingDocumentNumber = invoice.Transaction is { IsPosted: true, Number: > 0 }
            ? Convert.ToString(invoice.Transaction.Number)
            : null;
        report["AccountingDocumentNumber"] = string.IsNullOrWhiteSpace(accountingDocumentNumber)
            ? string.Empty
            : $"شماره سند حسابداری: {accountingDocumentNumber}";
        report["InvoiceDate"] = PersianDate.Format(invoice.Date);

        report["ContactName"] = invoice.Contact?.Name ?? "";
        report["ContactAddress"] = string.IsNullOrWhiteSpace(invoice.Contact?.Address)
            ? ""
            : $"آدرس: {invoice.Contact.Address}";
        report["ContactPhone"] = invoice.Contact?.Mobile?.Replace("-", "") ?? invoice.Contact?.Phone?.Replace("-", "") ?? "";

        report["TotalAmount"] = invoice.TotalAmount;
        var printSettings = await _context.InvoicePrintSettings
            .AsNoTracking()
            .FirstOrDefaultAsync(x =>
                x.TenantId == tenantId.Value &&
                !x.IsDeleted);

        var showBalance = printSettings?.ShowBalance ?? true;

        var poemMode = printSettings?.PoemSelectionMode
            ?? InvoicePoemSelectionMode.Random;

        string poem = string.Empty;

        if (poemMode == InvoicePoemSelectionMode.Selected &&
            printSettings?.SelectedInvoicePoemId is int selectedPoemId)
        {
            poem = await _context.InvoicePoems
                .AsNoTracking()
                .Where(x =>
                    x.Id == selectedPoemId &&
                    x.TenantId == tenantId.Value &&
                    x.IsActive &&
                    !x.IsDeleted)
                .Select(x => x.Text)
                .FirstOrDefaultAsync() ?? string.Empty;
        }
        else if (poemMode == InvoicePoemSelectionMode.Random)
        {
            var poems = await _context.InvoicePoems
                .AsNoTracking()
                .Where(x =>
                    x.TenantId == tenantId.Value &&
                    x.IsActive &&
                    !x.IsDeleted)
                .Select(x => x.Text)
                .ToListAsync();

            if (poems.Count > 0)
                poem = poems[Random.Shared.Next(poems.Count)];
        }

        decimal contactBalance = 0;
        if (showBalance && invoice.ContactId.HasValue)
        {
            var balanceQuery = _context.TransactionLines
                .AsNoTracking()
                .Where(l =>
                    l.TenantId == tenantId.Value &&
                    l.ContactId == invoice.ContactId.Value &&
                    !l.IsDeleted &&
                    !l.Transaction.IsDeleted &&
                    l.Transaction.IsPosted &&
                    l.Transaction.Date <= invoice.Date);

            var debit = await balanceQuery.SumAsync(l => (decimal?)l.Debit) ?? 0;

            var credit = await balanceQuery.SumAsync(l => (decimal?)l.Credit) ?? 0;

            contactBalance = debit - credit;
        }

        var balanceTitle = contactBalance switch
        {
            > 0 => "مانده بدهی ",
            < 0 => "مانده بستانکاری ",
            _ => "حساب تسویه است"
        };

        report["ContactBalanceTitle"] = balanceTitle;
        report["AmountInWords"] = NumToChar.NumToStr(invoice.TotalAmount.ToString()) + " ریال";
        report["Description"] = invoice.InvoiceType switch
        {
            InvoiceType.PreInvoice => printSettings?.Description,
            InvoiceType.Sale => printSettings?.Description,
            InvoiceType.Purchase => "",
            _ => ""
        };
        report["ACouplet"] = poem;
        report["ShowBalance"] = showBalance;

        report["BuyerOrSeller"] = invoice.InvoiceType == InvoiceType.Purchase ? "فروشنده" : "خریدار";
        report["ContactBalance"] = contactBalance;

        report.Render(false);

        using var stream = new MemoryStream();
        report.ExportDocument(StiExportFormat.Pdf, stream);

        return File(
            stream.ToArray(),
            "application/pdf",
            $"{(official ? "OfficialInvoice" : "Invoice")}-{invoice.Number}.pdf");
    }

    // ============================================
    // Helpers
    // ============================================

    private static string FormatPartyDetails(
        string title, string? name, string? nationalId, string? economicCode,
        string? registrationNumber, string? address, string? postalCode, string? phone)
    {
        static string Value(string? value) => string.IsNullOrWhiteSpace(value) ? "—" : value.Trim();
        return $"{title}: {Value(name)}{Environment.NewLine}" +
               $"شناسه ملی: {Value(nationalId)} | کد اقتصادی: {Value(economicCode)} | شماره ثبت: {Value(registrationNumber)}{Environment.NewLine}" +
               $"آدرس: {Value(address)} | کد پستی: {Value(postalCode)} | تلفن: {Value(phone)}";
    }

    private async Task<PreparedAttachment?> PrepareInvoiceImageAsync(IFormFile? file)
    {
        if (file == null || file.Length == 0)
            return null;

        var extension = Path.GetExtension(file.FileName).ToLowerInvariant();
        if (extension is not (".jpg" or ".jpeg" or ".png" or ".webp"))
            throw new InvalidOperationException("تصویر فاکتور باید JPG، PNG یا WEBP باشد.");

        await using var stream = file.OpenReadStream();
        return await _attachments.PrepareAsync(new AttachmentUpload
        {
            FileName = file.FileName,
            Length = file.Length,
            Content = stream,
            Description = InvoiceImageDescription
        });
    }

    private async Task SaveInvoiceImageAsync(int invoiceId, PreparedAttachment prepared)
    {
        var previous = await GetInvoiceImageAttachmentAsync(invoiceId);
        await _attachments.AddAsync(AttachmentEntityType.Invoice, invoiceId, prepared);

        if (previous != null)
        {
            try { await _attachments.DeleteAsync(previous.Id); }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Could not soft-delete previous invoice image {AttachmentId}", previous.Id);
            }
        }
    }

    private async Task<MyFirstCoreApp.Application.Attachments.AttachmentInfo?> GetInvoiceImageAttachmentAsync(int invoiceId)
    {
        var files = await _attachments.ListAsync(AttachmentEntityType.Invoice, invoiceId);
        return files
            .Where(x => x.Description == InvoiceImageDescription &&
                        x.ContentType.StartsWith("image/", StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(x => x.UploadedAt)
            .ThenByDescending(x => x.Id)
            .FirstOrDefault();
    }

    [HttpGet]
    [Authorize(Policy = "Invoice.View")]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public async Task<IActionResult> InvoiceImage(int id)
    {
        var tenantId = _currentTenant.TenantId;
        if (!tenantId.HasValue) return Forbid();

        var exists = await _context.Invoices.AnyAsync(x => x.Id == id && x.TenantId == tenantId.Value);
        if (!exists) return NotFound();

        var image = await GetInvoiceImageAttachmentAsync(id);
        if (image == null) return NotFound();

        var file = await _attachments.OpenAsync(image.Id);
        if (file.EntityType != AttachmentEntityType.Invoice || file.EntityId != id ||
            !file.ContentType.StartsWith("image/", StringComparison.OrdinalIgnoreCase))
        {
            await file.Content.DisposeAsync();
            return NotFound();
        }

        return File(file.Content, file.ContentType);
    }

    private async Task<byte[]?> ReadTenantBrandingImageAsync(int? attachmentId, int tenantId)
    {
        if (!attachmentId.HasValue)
            return null;

        try
        {
            var info = await _attachments.GetInfoAsync(attachmentId.Value);
            if (info.EntityType != AttachmentEntityType.Tenant ||
                info.EntityId != tenantId ||
                !info.ContentType.StartsWith("image/", StringComparison.OrdinalIgnoreCase))
                return null;

            var file = await _attachments.OpenAsync(attachmentId.Value);
            await using (file.Content)
            {
                using var memory = new MemoryStream();
                await file.Content.CopyToAsync(memory);
                return memory.ToArray();
            }
        }
        catch (InvalidOperationException)
        {
            // فایل حذف‌شده یا نامعتبر نباید چاپ فاکتور را متوقف کند.
            return null;
        }
    }

    /// <summary>
    /// خطای کسب‌وکار (InvalidOperationException) پیام فارسی به کاربر می‌دهد.
    /// هر خطای دیگر لاگ می‌شود و پیام عمومی برمی‌گردد (جزئیات داخلی نشت نمی‌کند).
    /// </summary>
    private async Task<IActionResult> RunAjaxAsync(Func<int, Task> action, string successMessage)
    {
        var tenantId = _currentTenant.TenantId;
        if (!tenantId.HasValue)
            return Json(new { success = false, message = NoTenantMessage });

        try
        {
            await action(tenantId.Value);
            return Json(new { success = true, message = successMessage });
        }
        catch (InvalidOperationException ex)
        {
            return Json(new { success = false, message = ex.Message });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Invoice operation failed");
            return Json(new { success = false, message = UnexpectedErrorMessage });
        }
    }

    /// <summary>
    /// سررسید اختیاری است: خالی = بدون سررسید؛ پر ولی نامعتبر = خطای فیلد
    /// (قبلاً تاریخ نامعتبر بی‌صدا نادیده گرفته می‌شد).
    /// </summary>
    private DateOnly? ParseDueDate(InvoiceFormViewModel model)
    {
        if (string.IsNullOrWhiteSpace(model.DueDate))
            return null;

        if (PersianDate.TryParse(model.DueDate, out var due))
            return due;

        ModelState.AddModelError(nameof(model.DueDate), InvalidDateMessage);
        return null;
    }

    /// <summary>
    /// فرم → درخواست. ردیف‌های خالی فرم (بدون کالا یا بدون تعداد) نادیده گرفته می‌شوند؛
    /// بقیه‌ی قواعد (تکراری، مقادیر، ...) در InvoiceService اعمال می‌شود.
    /// </summary>
    private static InvoiceRequest ToRequest(InvoiceFormViewModel model, DateOnly date, DateOnly? dueDate)
    {
        return new InvoiceRequest
        {
            Id = model.Id,
            Date = date,
            DueDate = dueDate,
            InvoiceType = model.InvoiceType,
            SupplierInvoiceNumber = model.SupplierInvoiceNumber,
            ContactId = model.ContactId > 0 ? model.ContactId : null,
            ProjectId = model.ProjectId,
            NewContactName = model.ContactName,
            Description = model.Description,
            Items = model.Items
                .Where(i => (i.ProductId > 0 || !string.IsNullOrWhiteSpace(i.ProductName)) && i.Quantity > 0)
                .Select(i => new InvoiceItemRequest
                {
                    OriginalInvoiceItemId = i.OriginalInvoiceItemId,
                    ProductId = i.ProductId,
                    WarehouseId = i.WarehouseId,
                    ProjectId = i.ProjectId,
                    NewProductName = i.ProductId > 0 ? null : i.ProductName,
                    Description = i.Description,
                    Quantity = i.Quantity,
                    UnitPrice = i.UnitPrice,
                    DiscountPercent = i.DiscountPercent,
                    TaxRate = i.TaxRate
                })
                .ToList()
        };
    }

    private async Task ReloadOptionsAsync(InvoiceFormViewModel model)
    {
        var productOptions = await GetProductOptionsAsync();

        model.ContactOptions = await GetContactOptionsAsync();
        model.InvoiceTypeOptions = GetInvoiceTypeOptions();
        var tenantId = _currentTenant.TenantId;
        model.ProjectOptions = tenantId.HasValue
            ? await GetProjectOptionsAsync(tenantId.Value)
            : new();
        model.WarehouseOptions = tenantId.HasValue
            ? await GetWarehouseOptionsAsync(tenantId.Value)
            : new();
        model.DefaultWarehouseId = GetDefaultWarehouseId(model.WarehouseOptions);

        foreach (var item in model.Items)
        {
            item.ProductOptions = productOptions;
        }

        if (model.Id > 0 && tenantId.HasValue)
            await PopulateOriginalPurchaseSummaryAsync(model, tenantId.Value);

        ViewBag.InvoiceImageExists = model.Id > 0 &&
            await GetInvoiceImageAttachmentAsync(model.Id) != null;

        if (model.Id > 0 && tenantId.HasValue)
            await PopulateOriginalPurchaseSummaryAsync(model, tenantId.Value);
    }

    private async Task PopulateOriginalPurchaseSummaryAsync(InvoiceFormViewModel model, int tenantId)
    {
        model.OriginalPurchaseInvoiceAmount = null;
        model.OriginalPurchaseRemainingAmount = null;

        if (model.InvoiceType != InvoiceType.PurchaseReturn)
            return;

        var referenceInvoiceId = await _context.Invoices
            .AsNoTracking()
            .Where(i => i.Id == model.Id && i.TenantId == tenantId)
            .Select(i => i.ReferenceInvoiceId)
            .FirstOrDefaultAsync();

        if (!referenceInvoiceId.HasValue)
            return;

        var originalPurchase = await _context.Invoices
            .AsNoTracking()
            .FirstOrDefaultAsync(i =>
                i.Id == referenceInvoiceId.Value &&
                i.TenantId == tenantId &&
                i.InvoiceType == InvoiceType.Purchase);

        if (originalPurchase == null)
            return;

        model.OriginalPurchaseInvoiceAmount = originalPurchase.TotalAmount;
        model.OriginalPurchaseRemainingAmount = Math.Max(0m, InvoiceBalance.Remaining(originalPurchase));
    }

    private async Task<List<SelectListItem>> GetWarehouseOptionsAsync(int tenantId)
    {
        var warehouses = await _context.Warehouses
            .Where(w => w.TenantId == tenantId && w.IsActive)
            .OrderByDescending(w => w.IsDefault)
            .ThenBy(w => w.Name)
            .Select(w => new { w.Id, w.Name, w.IsDefault })
            .ToListAsync();

        return warehouses.Select(w => new SelectListItem
        {
            Value = w.Id.ToString(),
            Text = w.Name + (w.IsDefault ? " (پیش‌فرض)" : ""),
            Selected = w.IsDefault
        }).ToList();
    }

    private static int? GetDefaultWarehouseId(List<SelectListItem> options)
        => int.TryParse(options.FirstOrDefault(x => x.Selected)?.Value, out var id)
            ? id
            : null;

    private async Task<List<SelectListItem>> GetProductOptionsAsync()
    {
        var tenantId = _currentTenant.TenantId;
        if (!tenantId.HasValue) return new();

        return await _context.Products
            .Where(p => p.TenantId == tenantId.Value && p.IsActive)
            .OrderBy(p => p.Name)
            .Select(p => new SelectListItem
            {
                Value = p.Id.ToString(),
                Text = p.Name + (p.Code != null ? $" ({p.Code})" : "")
            })
            .ToListAsync();
    }

    private async Task<List<SelectListItem>> GetContactOptionsAsync()
    {
        var tenantId = _currentTenant.TenantId;
        if (!tenantId.HasValue) return new();

        return await _context.Contacts
            .Where(c => c.TenantId == tenantId.Value && c.IsActive)
            .OrderBy(c => c.Name)
            .Select(c => new SelectListItem
            {
                Value = c.Id.ToString(),
                Text = c.Name
            })
            .ToListAsync();
    }

    private async Task<List<SelectListItem>> GetProjectOptionsAsync(int tenantId)
    {
        return await _context.Projects
            .AsNoTracking()
            .Where(x => x.TenantId == tenantId)
            .OrderBy(x => x.Title)
            .Select(x => new SelectListItem
            {
                Value = x.Id.ToString(),
                Text = x.Code == null ? x.Title : x.Title + " (" + x.Code + ")"
            })
            .ToListAsync();
    }

    private static List<SelectListItem> GetInvoiceTypeOptions()
    {
        return new List<SelectListItem>
        {
            new() { Value = "1", Text = "پیش‌فاکتور" },
            new() { Value = "2", Text = "فروش" },
            new() { Value = "3", Text = "خرید" },
            new() { Value = "4", Text = "برگشت از فروش" },
            new() { Value = "5", Text = "برگشت از خرید" }
        };
    }

    private static string GetInvoiceTypeName(InvoiceType type) => type switch
    {
        InvoiceType.Sale => "فروش",
        InvoiceType.Purchase => "خرید",
        InvoiceType.SalesReturn => "برگشت از فروش",
        InvoiceType.PurchaseReturn => "برگشت از خرید",
        _ => "پیش‌فاکتور"
    };

    private static string GetStatusName(InvoiceStatus status) => status switch
    {
        InvoiceStatus.Draft => "پیش‌نویس",
        InvoiceStatus.Sent => "ارسال شده",
        InvoiceStatus.Revised => "اصلاح شده",
        InvoiceStatus.Approved => "تایید شده",
        InvoiceStatus.Rejected => "رد شده",
        InvoiceStatus.Postponed => "به تعویق",
        InvoiceStatus.Converted => "تبدیل شده",
        InvoiceStatus.Cancelled => "لغو شده",
        InvoiceStatus.Posted => "قطعی",
        _ => "نامشخص"
    };
}
