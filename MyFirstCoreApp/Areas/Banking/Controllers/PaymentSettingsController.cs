using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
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
                DefaultOutgoingPaymentMethod = setting.DefaultOutgoingPaymentMethod,
                CashFeeExpenseAccountId = setting.CashFeeExpenseAccountId,
                BankTransferFeeExpenseAccountId = setting.BankTransferFeeExpenseAccountId,
                CardFeeExpenseAccountId = setting.CardFeeExpenseAccountId,
                PosFeeExpenseAccountId = setting.PosFeeExpenseAccountId,
                InternetFeeExpenseAccountId = setting.InternetFeeExpenseAccountId,
                OtherFeeExpenseAccountId = setting.OtherFeeExpenseAccountId
            };

        await PopulateOptionsAsync(model, tenantId.Value);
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

        var accountIds = new[]
        {
            model.CashFeeExpenseAccountId,
            model.BankTransferFeeExpenseAccountId,
            model.CardFeeExpenseAccountId,
            model.PosFeeExpenseAccountId,
            model.InternetFeeExpenseAccountId,
            model.OtherFeeExpenseAccountId
        }.Where(x => x.HasValue).Select(x => x!.Value).Distinct().ToList();

        if (accountIds.Count > 0)
        {
            var validCount = await _context.Accounts.CountAsync(a =>
                a.TenantId == tenantId.Value &&
                a.IsActive &&
                ((a.LevelNumber > 0 && a.IsPostingAllowed && a.Code != null && a.Code.StartsWith("8")) ||
                 (a.LevelNumber == 0 && a.AccountType == AccountType.Expense)) &&
                accountIds.Contains(a.Id));

            if (validCount != accountIds.Count)
                ModelState.AddModelError("", "یک یا چند حساب هزینه انتخاب‌شده معتبر یا فعال نیست.");
        }

        if (!ModelState.IsValid)
        {
            await PopulateOptionsAsync(model, tenantId.Value);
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
        setting.CashFeeExpenseAccountId = model.CashFeeExpenseAccountId;
        setting.BankTransferFeeExpenseAccountId = model.BankTransferFeeExpenseAccountId;
        setting.CardFeeExpenseAccountId = model.CardFeeExpenseAccountId;
        setting.PosFeeExpenseAccountId = model.PosFeeExpenseAccountId;
        setting.InternetFeeExpenseAccountId = model.InternetFeeExpenseAccountId;
        setting.OtherFeeExpenseAccountId = model.OtherFeeExpenseAccountId;
        setting.UpdatedBy = _currentUser.UserId;

        await _context.SaveChangesAsync();
        TempData["Success"] = "تنظیمات پرداخت شرکت ذخیره شد.";
        return RedirectToAction(nameof(Index));
    }

    private async Task PopulateOptionsAsync(PaymentSettingsViewModel model, int tenantId)
    {
        model.ExpenseAccountOptions = await _context.Accounts
            .Where(a => a.TenantId == tenantId && a.IsActive &&
                ((a.LevelNumber > 0 && a.IsPostingAllowed && a.Code != null && a.Code.StartsWith("8")) ||
                 (a.LevelNumber == 0 && a.AccountType == AccountType.Expense)))
            .OrderBy(a => a.Name)
            .Select(a => new SelectListItem
            {
                Value = a.Id.ToString(),
                Text = a.Name
            })
            .ToListAsync();
    }
}
