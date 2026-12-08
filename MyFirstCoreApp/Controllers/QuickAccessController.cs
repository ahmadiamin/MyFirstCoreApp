using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using MyFirstCoreApp.Domain.Entities.Identity;
using MyFirstCoreApp.Models.ViewModels;
using MyFirstCoreApp.Services;
using MyFirstCoreApp.Services.Interfaces;

namespace MyFirstCoreApp.Controllers;

[Authorize]
public sealed class QuickAccessController : Controller
{
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly IMenuService _menuService;

    public QuickAccessController(
        UserManager<ApplicationUser> userManager,
        IMenuService menuService)
    {
        _userManager = userManager;
        _menuService = menuService;
    }

    [HttpGet]
    public async Task<IActionResult> Configure()
    {
        var user = await _userManager.GetUserAsync(User);
        if (user == null) return Challenge();
        if (!int.TryParse(User.FindFirst("TenantId")?.Value, out var tenantId)) return Forbid();

        var claimType = QuickAccessCatalog.ClaimPrefix + tenantId;
        var claims = await _userManager.GetClaimsAsync(user);
        var saved = claims.FirstOrDefault(x => x.Type == claimType)?.Value;
        var available = QuickAccessCatalog.Flatten(await _menuService.GetUserMenusAsync(User));

        return View(new QuickAccessConfigureViewModel
        {
            AvailableItems = available,
            SelectedItems = QuickAccessCatalog.ReadSelection(saved)
                .Where(key => available.Any(x => x.Key == key))
                .Distinct(StringComparer.Ordinal)
                .ToList()
        });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Configure(QuickAccessConfigureViewModel model)
    {
        var user = await _userManager.GetUserAsync(User);
        if (user == null) return Challenge();
        if (!int.TryParse(User.FindFirst("TenantId")?.Value, out var tenantId)) return Forbid();

        // انتخاب‌های ارسالی دوباره با منوهای مجاز همین کاربر تطبیق داده می‌شوند.
        var available = QuickAccessCatalog.Flatten(await _menuService.GetUserMenusAsync(User));
        var allowedKeys = available.Select(x => x.Key).ToHashSet(StringComparer.Ordinal);
        var selected = (model.SelectedItems ?? new List<string>())
            .Where(allowedKeys.Contains)
            .Distinct(StringComparer.Ordinal)
            .ToList();

        var claimType = QuickAccessCatalog.ClaimPrefix + tenantId;
        var oldClaims = (await _userManager.GetClaimsAsync(user))
            .Where(x => x.Type == claimType).ToList();

        if (oldClaims.Count > 0)
        {
            var removed = await _userManager.RemoveClaimsAsync(user, oldClaims);
            if (!removed.Succeeded)
                return StatusCode(500, "ذخیره تنظیمات منوی سریع انجام نشد.");
        }

        var result = await _userManager.AddClaimAsync(
            user, new Claim(claimType, JsonSerializer.Serialize(selected)));

        if (!result.Succeeded)
            return StatusCode(500, "ذخیره تنظیمات منوی سریع انجام نشد.");

        TempData["Success"] = "منوی دسترسی سریع ذخیره شد.";
        return RedirectToAction(nameof(Configure));
    }
}
