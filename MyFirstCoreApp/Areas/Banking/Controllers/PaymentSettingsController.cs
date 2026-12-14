using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using MyFirstCoreApp.Application.Common.Interfaces;
using MyFirstCoreApp.Areas.Banking.ViewModels.Payment;
using MyFirstCoreApp.Domain.Entities.Tenancy;
using MyFirstCoreApp.Domain.Enums;
using MyFirstCoreApp.Infrastructure.Persistence;

namespace MyFirstCoreApp.Areas.Banking.Controllers;

[Area("Banking")]
[Authorize]
public sealed class PaymentSettingsController : Controller
{
    private readonly ApplicationDbContext _context;
    private readonly ICurrentTenant _currentTenant;
    private readonly ICurrentUser _currentUser;

    public PaymentSettingsController(
        ApplicationDbContext context,
        ICurrentTenant currentTenant,
        ICurrentUser currentUser)
    {
        _context = context;
        _currentTenant = currentTenant;
        _currentUser = currentUser;
    }

    [Authorize(Policy = "Payment.Edit")]
    public async Task<IActionResult> Index()
    {
        var tenantId = _currentTenant.TenantId;
        if (!tenantId.HasValue) return Forbid();

        var setting = await _context.TenantPaymentSettings
            .FirstOrDefaultAsync(x => x.TenantId == tenantId.Value);

        var model = setting is null
            ? new PaymentSettingsViewModel()
            : new PaymentSettingsViewModel
            {
                DefaultOutgoingPaymentMethod = setting.DefaultOutgoingPaymentMethod
            };

        return View(model);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Policy = "Payment.Edit")]
    public async Task<IActionResult> Index(PaymentSettingsViewModel model)
    {
        var tenantId = _currentTenant.TenantId;
        if (!tenantId.HasValue) return Forbid();

        if (!Enum.IsDefined(model.DefaultOutgoingPaymentMethod))
            ModelState.AddModelError(nameof(model.DefaultOutgoingPaymentMethod), "روش پرداخت پیش‌فرض معتبر نیست.");

        if (!ModelState.IsValid)
        {
            return View(model);
        }

        var setting = await _context.TenantPaymentSettings
            .FirstOrDefaultAsync(x => x.TenantId == tenantId.Value);

        if (setting is null)
        {
            setting = new TenantPaymentSetting { TenantId = tenantId.Value };
            _context.TenantPaymentSettings.Add(setting);
        }

        setting.DefaultOutgoingPaymentMethod = model.DefaultOutgoingPaymentMethod;
        setting.UpdatedBy = _currentUser.UserId;

        await _context.SaveChangesAsync();
        TempData["Success"] = "تنظیمات پرداخت شرکت ذخیره شد.";
        return RedirectToAction(nameof(Index));
    }

    
}
