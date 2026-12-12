using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using MyFirstCoreApp.Application.Common.Interfaces;
using MyFirstCoreApp.Application.Common.Utilities;
using MyFirstCoreApp.Areas.Invoicing.ViewModels.InvoiceNumbering;
using MyFirstCoreApp.Domain.Entities.Invoicing;
using MyFirstCoreApp.Domain.Enums;
using MyFirstCoreApp.Infrastructure.Persistence;

namespace MyFirstCoreApp.Areas.Invoicing.Controllers;

[Area("Invoicing")]
[Authorize]
public class InvoiceNumberingSettingsController : Controller
{
    private readonly ApplicationDbContext _context;
    private readonly ICurrentTenant _currentTenant;

    public InvoiceNumberingSettingsController(ApplicationDbContext context, ICurrentTenant currentTenant)
    {
        _context = context;
        _currentTenant = currentTenant;
    }

    [HttpGet]
    [Authorize(Policy = "InvoiceSetting.View")]
    public async Task<IActionResult> Index(int? fiscalYearId)
    {
        if (!_currentTenant.TenantId.HasValue) return Forbid();
        var tenantId = _currentTenant.TenantId.Value;

        var years = await _context.FiscalYears.AsNoTracking()
            .Where(x => x.TenantId == tenantId)
            .OrderByDescending(x => x.StartDate)
            .ToListAsync();

        if (years.Count == 0)
        {
            TempData["Error"] = "ابتدا یک سال مالی تعریف کنید تا شماره‌گذاری فاکتورها به آن متصل شود.";
            return RedirectToAction("Index", "FiscalYears", new { area = "Accounting" });
        }

        var year = years.FirstOrDefault(x => x.Id == fiscalYearId) ?? years[0];
        var settings = await _context.InvoiceNumberingSettings.AsNoTracking()
            .Where(x => x.TenantId == tenantId && x.FiscalYearId == year.Id)
            .ToListAsync();

        var model = new InvoiceNumberingSettingsViewModel
        {
            FiscalYearId = year.Id,
            FiscalYearName = year.Name,
            FiscalYears = years.Select(x => new SelectListItem(x.Name, x.Id.ToString(), x.Id == year.Id)).ToList()
        };

        foreach (var type in GetInvoiceTypes())
        {
            var setting = settings.FirstOrDefault(x => x.InvoiceType == type.Type);
            var maxNumber = await _context.Invoices.IgnoreQueryFilters()
                .Where(x => x.TenantId == tenantId && x.FiscalYearId == year.Id && x.InvoiceType == type.Type)
                .MaxAsync(x => (int?)x.Number) ?? 0;
            var start = setting?.StartNumber ?? 1;
            var next = Math.Max(maxNumber + 1, start);
            var prefix = setting?.Prefix ?? "{YEAR}-{TYPE}-";
            var suffix = setting?.Suffix ?? string.Empty;
            var padding = setting?.PaddingLength ?? 5;
            var yearToken = PersianDate.ToParts(year.StartDate).Year;
            var preview = prefix.Replace("{YEAR}", yearToken.ToString())
                .Replace("{TYPE}", type.Code)
                + next.ToString("D" + Math.Clamp(padding, 1, 12))
                + suffix;

            model.Rows.Add(new InvoiceNumberingRowViewModel
            {
                InvoiceType = type.Type,
                TypeTitle = type.Title,
                Prefix = prefix,
                Suffix = suffix,
                PaddingLength = padding,
                StartNumber = start,
                NextNumber = next,
                Preview = preview
            });
        }

        return View("Index", model);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Policy = "InvoiceSetting.Edit")]
    public async Task<IActionResult> Save(InvoiceNumberingSettingsViewModel model)
    {
        if (!_currentTenant.TenantId.HasValue) return Forbid();
        var tenantId = _currentTenant.TenantId.Value;

        var yearExists = await _context.FiscalYears.AnyAsync(x =>
            x.Id == model.FiscalYearId && x.TenantId == tenantId);
        if (!yearExists) return NotFound();

        var validTypes = GetInvoiceTypes().Select(x => x.Type).ToHashSet();
        if (model.Rows == null || model.Rows.Count != validTypes.Count ||
            model.Rows.Select(x => x.InvoiceType).Distinct().Count() != validTypes.Count ||
            model.Rows.Any(x => !validTypes.Contains(x.InvoiceType)))
            ModelState.AddModelError(nameof(model.Rows), "تنظیمات هر پنج نوع فاکتور باید دقیقاً یک‌بار ارسال شود.");

        foreach (var row in model.Rows ?? new())
        {
            if (row.PaddingLength is < 1 or > 12)
                ModelState.AddModelError("", $"تعداد ارقام برای {row.TypeTitle} باید بین ۱ تا ۱۲ باشد.");
            if (row.StartNumber < 1)
                ModelState.AddModelError("", $"شماره شروع برای {row.TypeTitle} باید حداقل ۱ باشد.");
            if ((row.Prefix?.Length ?? 0) > 50 || (row.Suffix?.Length ?? 0) > 50)
                ModelState.AddModelError("", $"طول پیشوند یا پسوند {row.TypeTitle} بیش از حد مجاز است.");
        }

        if (!ModelState.IsValid)
            return await Index(model.FiscalYearId);

        foreach (var row in model.Rows)
        {
            var setting = await _context.InvoiceNumberingSettings.FirstOrDefaultAsync(x =>
                x.TenantId == tenantId && x.FiscalYearId == model.FiscalYearId && x.InvoiceType == row.InvoiceType);
            if (setting == null)
            {
                setting = new InvoiceNumberingSetting
                {
                    TenantId = tenantId,
                    FiscalYearId = model.FiscalYearId,
                    InvoiceType = row.InvoiceType
                };
                _context.InvoiceNumberingSettings.Add(setting);
            }

            setting.Prefix = row.Prefix ?? string.Empty;
            setting.Suffix = row.Suffix ?? string.Empty;
            setting.PaddingLength = row.PaddingLength;
            setting.StartNumber = row.StartNumber;
        }

        await _context.SaveChangesAsync();
        TempData["Success"] = "تنظیمات شماره‌گذاری فاکتورها ذخیره شد. شماره فاکتورهای قبلی تغییر نمی‌کنند.";
        return RedirectToAction(nameof(Index), new { fiscalYearId = model.FiscalYearId });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Policy = "InvoiceSetting.Edit")]
    public async Task<IActionResult> ApplyToExisting(int fiscalYearId)
    {
        if (!_currentTenant.TenantId.HasValue) return Forbid();
        var tenantId = _currentTenant.TenantId.Value;

        var year = await _context.FiscalYears
            .AsNoTracking()
            .FirstOrDefaultAsync(x => x.Id == fiscalYearId && x.TenantId == tenantId);
        if (year == null) return NotFound();

        var settings = await _context.InvoiceNumberingSettings
            .AsNoTracking()
            .Where(x => x.TenantId == tenantId && x.FiscalYearId == fiscalYearId)
            .ToDictionaryAsync(x => x.InvoiceType);

        var invoices = await _context.Invoices
            .Where(x => x.TenantId == tenantId && x.FiscalYearId == fiscalYearId)
            .ToListAsync();

        var typeCodes = GetInvoiceTypes().ToDictionary(x => x.Type, x => x.Code);
        var yearToken = PersianDate.ToParts(year.StartDate).Year;

        foreach (var invoice in invoices)
        {
            settings.TryGetValue(invoice.InvoiceType, out var setting);
            var prefix = (setting?.Prefix ?? "{YEAR}-{TYPE}-")
                .Replace("{YEAR}", yearToken.ToString())
                .Replace("{TYPE}", typeCodes[invoice.InvoiceType]);
            var suffix = setting?.Suffix ?? string.Empty;
            var padding = Math.Clamp(setting?.PaddingLength ?? 5, 1, 12);

            // شماره عددی و تمام ارتباطات مالی دست‌نخورده می‌مانند؛ فقط شماره نمایشی اصلاح می‌شود.
            invoice.DisplayNumber = prefix
                + invoice.Number.ToString("D" + padding)
                + suffix;
        }

        await _context.SaveChangesAsync();
        TempData["Success"] = $"شماره نمایشی {invoices.Count} فاکتور قبلی بر اساس تنظیمات فعلی اصلاح شد. شماره عددی و اسناد حسابداری تغییر نکردند.";
        return RedirectToAction(nameof(Index), new { fiscalYearId });
    }

    private static (InvoiceType Type, string Title, string Code)[] GetInvoiceTypes() =>
    [
        (InvoiceType.PreInvoice, "پیش‌فاکتور", "PI"),
        (InvoiceType.Sale, "فاکتور فروش", "S"),
        (InvoiceType.Purchase, "فاکتور خرید", "P"),
        (InvoiceType.SalesReturn, "برگشت از فروش", "SR"),
        (InvoiceType.PurchaseReturn, "برگشت از خرید", "PR")
    ];
}