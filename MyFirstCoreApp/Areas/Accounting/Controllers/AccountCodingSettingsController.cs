using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using MyFirstCoreApp.Application.Common.Interfaces;
using MyFirstCoreApp.Areas.Accounting.ViewModels.Account;
using MyFirstCoreApp.Domain.Entities.Accounting;
using MyFirstCoreApp.Infrastructure.Persistence;

namespace MyFirstCoreApp.Areas.Accounting.Controllers;

[Area("Accounting")]
[Authorize]
public class AccountCodingSettingsController : Controller
{
    private readonly ApplicationDbContext _context;
    private readonly ICurrentTenant _currentTenant;

    public AccountCodingSettingsController(ApplicationDbContext context, ICurrentTenant currentTenant)
    {
        _context = context;
        _currentTenant = currentTenant;
    }

    [HttpGet]
    [Authorize(Policy = "Account.Edit")]
    public async Task<IActionResult> Edit()
    {
        var tenantId = _currentTenant.TenantId;
        if (!tenantId.HasValue) return Forbid();

        var setting = await _context.AccountCodingSettings
            .Include(x => x.Levels)
            .SingleOrDefaultAsync(x => x.TenantId == tenantId.Value);

        if (setting == null)
            return View(CreateDefaultModel());

        return View(new AccountCodingSettingsViewModel
        {
            AutoGenerateCodes = setting.AutoGenerateCodes,
            AllowManualCodeEdit = setting.AllowManualCodeEdit,
            Levels = setting.Levels
                .OrderBy(x => x.LevelNumber)
                .Select(x => new AccountCodingLevelInputModel
                {
                    LevelNumber = x.LevelNumber,
                    Title = x.Title,
                    CodeLength = x.CodeLength,
                    IsPostingAllowedByDefault = x.IsPostingAllowedByDefault
                })
                .ToList()
        });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Policy = "Account.Edit")]
    public async Task<IActionResult> Edit(AccountCodingSettingsViewModel model)
    {
        var tenantId = _currentTenant.TenantId;
        if (!tenantId.HasValue) return Forbid();

        model.Levels ??= new List<AccountCodingLevelInputModel>();

        if (model.Levels.Count is < 2 or > 10)
            ModelState.AddModelError(nameof(model.Levels), "تعداد سطوح کدینگ باید بین ۲ تا ۱۰ سطح باشد.");

        if (!model.AutoGenerateCodes && !model.AllowManualCodeEdit)
            ModelState.AddModelError(nameof(model.AllowManualCodeEdit), "حداقل یکی از روش‌های تولید خودکار یا ورود دستی کد باید فعال باشد.");

        var orderedLevels = model.Levels.OrderBy(x => x.LevelNumber).ToList();
        if (orderedLevels.Select(x => x.LevelNumber).Distinct().Count() != orderedLevels.Count ||
            orderedLevels.Where((x, index) => x.LevelNumber != index + 1).Any())
            ModelState.AddModelError(nameof(model.Levels), "شماره سطوح باید از ۱ شروع شده و بدون فاصله باشد.");

        if (orderedLevels.Sum(x => x.CodeLength) > 50)
            ModelState.AddModelError(nameof(model.Levels), "مجموع طول کد سطوح نباید بیشتر از ۵۰ رقم باشد.");

        if (orderedLevels.Count > 0 && !orderedLevels.Any(x => x.IsPostingAllowedByDefault))
            ModelState.AddModelError(nameof(model.Levels), "حداقل یک سطح باید امکان ثبت سند داشته باشد.");

        var setting = await _context.AccountCodingSettings
            .Include(x => x.Levels)
            .SingleOrDefaultAsync(x => x.TenantId == tenantId.Value);

        if (setting != null)
        {
            var persistedByNumber = setting.Levels.ToDictionary(x => x.LevelNumber);
            foreach (var level in orderedLevels)
            {
                if (!persistedByNumber.TryGetValue(level.LevelNumber, out var existing))
                    continue;

                var hasAccounts = await _context.Accounts.AnyAsync(
                    x => x.TenantId == tenantId.Value && x.LevelNumber == level.LevelNumber);

                if (hasAccounts && existing.CodeLength != level.CodeLength)
                    ModelState.AddModelError(nameof(model.Levels),
                        $"طول کد سطح «{existing.Title}» قابل تغییر نیست؛ چون حساب‌هایی با این سطح ثبت شده‌اند.");
            }

            var retainedNumbers = orderedLevels.Select(x => x.LevelNumber).ToHashSet();
            var removedNumbers = setting.Levels.Where(x => !retainedNumbers.Contains(x.LevelNumber))
                .Select(x => x.LevelNumber).ToList();

            if (removedNumbers.Count > 0 && await _context.Accounts.AnyAsync(
                    x => x.TenantId == tenantId.Value && removedNumbers.Contains(x.LevelNumber)))
                ModelState.AddModelError(nameof(model.Levels),
                    "سطحی که حساب ثبت‌شده دارد قابل حذف نیست.");
        }

        if (!ModelState.IsValid)
            return View(model);

        if (setting == null)
        {
            setting = new AccountCodingSetting
            {
                TenantId = tenantId.Value,
                AutoGenerateCodes = model.AutoGenerateCodes,
                AllowManualCodeEdit = model.AllowManualCodeEdit
            };
            _context.AccountCodingSettings.Add(setting);
        }
        else
        {
            setting.AutoGenerateCodes = model.AutoGenerateCodes;
            setting.AllowManualCodeEdit = model.AllowManualCodeEdit;
            setting.UpdatedAt = DateTime.UtcNow;
        }

        var currentLevels = setting.Levels.ToDictionary(x => x.LevelNumber);
        var incomingNumbers = orderedLevels.Select(x => x.LevelNumber).ToHashSet();

        foreach (var removed in setting.Levels.Where(x => !incomingNumbers.Contains(x.LevelNumber)).ToList())
            _context.AccountCodingLevels.Remove(removed);

        foreach (var input in orderedLevels)
        {
            if (currentLevels.TryGetValue(input.LevelNumber, out var level))
            {
                level.Title = input.Title.Trim();
                level.CodeLength = input.CodeLength;
                level.IsPostingAllowedByDefault = input.IsPostingAllowedByDefault;
                level.UpdatedAt = DateTime.UtcNow;
            }
            else
            {
                setting.Levels.Add(new AccountCodingLevel
                {
                    TenantId = tenantId.Value,
                    LevelNumber = input.LevelNumber,
                    Title = input.Title.Trim(),
                    CodeLength = input.CodeLength,
                    IsPostingAllowedByDefault = input.IsPostingAllowedByDefault
                });
            }
        }

        await _context.SaveChangesAsync();

        TempData["Success"] = "تنظیمات کدینگ با موفقیت ذخیره شد.";
        return RedirectToAction(nameof(Edit));
    }

    private static AccountCodingSettingsViewModel CreateDefaultModel()
    {
        return new AccountCodingSettingsViewModel
        {
            AutoGenerateCodes = true,
            AllowManualCodeEdit = true,
            Levels = new List<AccountCodingLevelInputModel>
            {
                new() { LevelNumber = 1, Title = "گروه", CodeLength = 1, IsPostingAllowedByDefault = false },
                new() { LevelNumber = 2, Title = "کل", CodeLength = 2, IsPostingAllowedByDefault = false },
                new() { LevelNumber = 3, Title = "معین سطح اول", CodeLength = 2, IsPostingAllowedByDefault = false },
                new() { LevelNumber = 4, Title = "معین سطح دوم", CodeLength = 2, IsPostingAllowedByDefault = true }
            }
        };
    }
}
