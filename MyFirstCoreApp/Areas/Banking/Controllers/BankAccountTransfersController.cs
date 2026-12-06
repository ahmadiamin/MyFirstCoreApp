using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using MyFirstCoreApp.Application.Banking;
using MyFirstCoreApp.Application.Common.Interfaces;
using MyFirstCoreApp.Application.Common.Utilities;
using MyFirstCoreApp.Areas.Banking.ViewModels.Payment;
using MyFirstCoreApp.Domain.Entities.Banking;
using MyFirstCoreApp.Domain.Enums;
using MyFirstCoreApp.Infrastructure.Persistence;

namespace MyFirstCoreApp.Areas.Banking.Controllers;

[Area("Banking")]
[Authorize]
public sealed class BankAccountTransfersController : Controller
{
    private readonly ApplicationDbContext _context;
    private readonly ICurrentTenant _currentTenant;
    private readonly IBankAccountTransferService _service;
    private readonly TimeProvider _timeProvider;

    public BankAccountTransfersController(
        ApplicationDbContext context,
        ICurrentTenant currentTenant,
        IBankAccountTransferService service,
        TimeProvider timeProvider)
    {
        _context = context;
        _currentTenant = currentTenant;
        _service = service;
        _timeProvider = timeProvider;
    }

    [Authorize(Policy = "Payment.View")]
    public IActionResult Index() => View();

    [HttpGet]
    [Authorize(Policy = "Payment.View")]
    public async Task<IActionResult> GetData()
    {
        var tenantId = _currentTenant.TenantId;
        if (!tenantId.HasValue) return Forbid();

        var rows = await _context.BankAccountTransfers
            .Where(x => x.TenantId == tenantId.Value)
            .OrderByDescending(x => x.Date).ThenByDescending(x => x.Number)
            .Select(x => new
            {
                x.Id,
                x.Number,
                x.Date,
                FromAccount = x.FromBankAccount.Name,
                ToAccount = x.ToBankAccount.Name,
                x.Amount,
                x.BankFee,
                x.PaymentMethod,
                x.Status
            }).ToListAsync();

        return Json(new
        {
            success = true,
            rows = rows.Select(x => new
            {
                x.Id,
                x.Number,
                Date = PersianDate.Format(x.Date),
                x.FromAccount,
                x.ToAccount,
                x.Amount,
                x.BankFee,
                TotalOutflow = x.Amount + x.BankFee,
                PaymentMethod = MethodName(x.PaymentMethod),
                Status = x.Status == PaymentStatus.Posted ? "قطعی" : "پیش‌نویس",
                IsPosted = x.Status == PaymentStatus.Posted
            })
        });
    }

    [Authorize(Policy = "Payment.Create")]
    public async Task<IActionResult> Create()
    {
        var tenantId = _currentTenant.TenantId;
        if (!tenantId.HasValue) return Forbid();

        var model = new BankAccountTransferFormViewModel
        {
            Number = await _service.GetNextNumberAsync(tenantId.Value),
            Date = PersianDate.Format(_timeProvider.Today()),
            PaymentMethod = await GetTransferDefaultMethodAsync(tenantId.Value)
        };
        await PopulateOptionsAsync(model, tenantId.Value);
        ViewBag.FormAction = nameof(Create);
        return View("Form", model);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Policy = "Payment.Create")]
    public async Task<IActionResult> Create(BankAccountTransferFormViewModel model)
    {
        var tenantId = _currentTenant.TenantId;
        if (!tenantId.HasValue) return Forbid();

        if (!PersianDate.TryParse(model.Date, out var date))
            ModelState.AddModelError(nameof(model.Date), "تاریخ نامعتبر است.");

        if (!ModelState.IsValid)
            return await ReturnFormAsync(model, tenantId.Value, nameof(Create));

        try
        {
            var transfer = new BankAccountTransfer
            {
                TenantId = tenantId.Value,
                Date = date,
                FromBankAccountId = model.FromBankAccountId,
                ToBankAccountId = model.ToBankAccountId,
                Amount = model.Amount,
                BankFee = model.BankFee,
                PaymentMethod = model.PaymentMethod,
                Reference = model.Reference?.Trim(),
                Description = model.Description?.Trim()
            };
            await _service.CreateAsync(transfer);
            TempData["Success"] = $"انتقال شماره {transfer.Number} ثبت شد.";
            return RedirectToAction(nameof(Details), new { id = transfer.Id });
        }
        catch (InvalidOperationException ex)
        {
            ModelState.AddModelError("", ex.Message);
            return await ReturnFormAsync(model, tenantId.Value, nameof(Create));
        }
    }

    [Authorize(Policy = "Payment.Edit")]
    public async Task<IActionResult> Edit(int id)
    {
        var tenantId = _currentTenant.TenantId;
        if (!tenantId.HasValue) return Forbid();

        var entity = await _context.BankAccountTransfers
            .FirstOrDefaultAsync(x => x.Id == id && x.TenantId == tenantId.Value);
        if (entity is null) return NotFound();
        if (entity.Status != PaymentStatus.Draft) return BadRequest("فقط انتقال پیش‌نویس قابل ویرایش است.");

        var model = new BankAccountTransferFormViewModel
        {
            Id = entity.Id,
            Number = entity.Number,
            Date = PersianDate.Format(entity.Date),
            FromBankAccountId = entity.FromBankAccountId,
            ToBankAccountId = entity.ToBankAccountId,
            Amount = entity.Amount,
            BankFee = entity.BankFee,
            PaymentMethod = entity.PaymentMethod,
            Reference = entity.Reference,
            Description = entity.Description
        };
        await PopulateOptionsAsync(model, tenantId.Value);
        ViewBag.FormAction = nameof(Edit);
        return View("Form", model);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Policy = "Payment.Edit")]
    public async Task<IActionResult> Edit(int id, BankAccountTransferFormViewModel model)
    {
        var tenantId = _currentTenant.TenantId;
        if (!tenantId.HasValue) return Forbid();
        if (id != model.Id) return BadRequest();

        if (!PersianDate.TryParse(model.Date, out var date))
            ModelState.AddModelError(nameof(model.Date), "تاریخ نامعتبر است.");

        if (!ModelState.IsValid)
            return await ReturnFormAsync(model, tenantId.Value, nameof(Edit));

        try
        {
            await _service.UpdateAsync(new BankAccountTransfer
            {
                Id = id,
                TenantId = tenantId.Value,
                Date = date,
                FromBankAccountId = model.FromBankAccountId,
                ToBankAccountId = model.ToBankAccountId,
                Amount = model.Amount,
                BankFee = model.BankFee,
                PaymentMethod = model.PaymentMethod,
                Reference = model.Reference?.Trim(),
                Description = model.Description?.Trim()
            });
            TempData["Success"] = "انتقال ویرایش شد.";
            return RedirectToAction(nameof(Details), new { id });
        }
        catch (InvalidOperationException ex)
        {
            ModelState.AddModelError("", ex.Message);
            return await ReturnFormAsync(model, tenantId.Value, nameof(Edit));
        }
    }

    [Authorize(Policy = "Payment.View")]
    public async Task<IActionResult> Details(int id)
    {
        var tenantId = _currentTenant.TenantId;
        if (!tenantId.HasValue) return Forbid();

        var transfer = await _context.BankAccountTransfers
            .Include(x => x.FromBankAccount)
            .Include(x => x.ToBankAccount)
            .FirstOrDefaultAsync(x => x.Id == id && x.TenantId == tenantId.Value);
        return transfer is null ? NotFound() : View(transfer);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Policy = "Payment.Post")]
    public async Task<IActionResult> Post(int id)
    {
        var tenantId = _currentTenant.TenantId;
        if (!tenantId.HasValue) return Forbid();
        try { await _service.PostAsync(id, tenantId.Value); TempData["Success"] = "انتقال قطعی شد."; }
        catch (InvalidOperationException ex) { TempData["Error"] = ex.Message; }
        return RedirectToAction(nameof(Details), new { id });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Policy = "Payment.Post")]
    public async Task<IActionResult> Unpost(int id)
    {
        var tenantId = _currentTenant.TenantId;
        if (!tenantId.HasValue) return Forbid();
        try { await _service.UnpostAsync(id, tenantId.Value); TempData["Success"] = "انتقال به پیش‌نویس برگشت."; }
        catch (InvalidOperationException ex) { TempData["Error"] = ex.Message; }
        return RedirectToAction(nameof(Details), new { id });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Policy = "Payment.Delete")]
    public async Task<IActionResult> Delete(int id)
    {
        var tenantId = _currentTenant.TenantId;
        if (!tenantId.HasValue) return Forbid();
        try { await _service.DeleteAsync(id, tenantId.Value); TempData["Success"] = "انتقال حذف شد."; }
        catch (InvalidOperationException ex) { TempData["Error"] = ex.Message; }
        return RedirectToAction(nameof(Index));
    }

    private async Task<IActionResult> ReturnFormAsync(
        BankAccountTransferFormViewModel model, int tenantId, string action)
    {
        await PopulateOptionsAsync(model, tenantId);
        ViewBag.FormAction = action;
        return View("Form", model);
    }

    private async Task PopulateOptionsAsync(BankAccountTransferFormViewModel model, int tenantId)
    {
        model.BankAccountOptions = await _context.Accounts
            .Where(a => a.TenantId == tenantId && a.IsActive && a.AccountType == AccountType.Bank)
            .OrderBy(a => a.Name)
            .Select(a => new SelectListItem { Value = a.Id.ToString(), Text = a.Name })
            .ToListAsync();
    }

    private async Task<PaymentMethod> GetDefaultOutgoingPaymentMethodAsync(int tenantId)
    {
        var setting = await _context.TenantPaymentSettings
            .FirstOrDefaultAsync(x => x.TenantId == tenantId);
        if (setting is null)
        {
            setting = new MyFirstCoreApp.Domain.Entities.Tenancy.TenantPaymentSetting { TenantId = tenantId };
            _context.TenantPaymentSettings.Add(setting);
            await _context.SaveChangesAsync();
        }
        return setting.DefaultOutgoingPaymentMethod;
    }

    private async Task<PaymentMethod> GetTransferDefaultMethodAsync(int tenantId)
    {
        var method = await GetDefaultOutgoingPaymentMethodAsync(tenantId);
        return method == PaymentMethod.Cheque ? PaymentMethod.BankTransfer : method;
    }

    private static string MethodName(PaymentMethod method) => method switch
    {
        PaymentMethod.Cash => "نقد",
        PaymentMethod.BankTransfer => "انتقال بانکی",
        PaymentMethod.Card => "کارت‌به‌کارت",
        PaymentMethod.Pos => "کارت‌خوان",
        PaymentMethod.Internet => "اینترنتی",
        PaymentMethod.Cheque => "چک",
        _ => "سایر"
    };
}
