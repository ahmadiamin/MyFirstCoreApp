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
    private readonly IAuthorizationService _authorizationService;

    public QuickAccessController(
        UserManager<ApplicationUser> userManager,
        IMenuService menuService,
        IAuthorizationService authorizationService)
    {
        _userManager = userManager;
        _menuService = menuService;
        _authorizationService = authorizationService;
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
        var available = await QuickAccessCatalog.BuildAsync(
            await _menuService.GetUserMenusAsync(User), User, _authorizationService);
        var titleClaim = claims.FirstOrDefault(x => x.Type == claimType + ":Titles")?.Value;
        var customTitles = QuickAccessCatalog.ReadCustomTitles(titleClaim);

        foreach (var item in available)
            item.CustomTitle = customTitles.TryGetValue(item.Key, out var customTitle)
                ? customTitle
                : item.Title;

        return View(new QuickAccessConfigureViewModel
        {
            AvailableItems = available,
            SelectedItems = QuickAccessCatalog.ReadSelection(saved)
                .Where(key => available.Any(x => x.Key == key))
                .Distinct(StringComparer.Ordinal)
                .ToList(),
            CustomTitles = customTitles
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
        var available = await QuickAccessCatalog.BuildAsync(
            await _menuService.GetUserMenusAsync(User), User, _authorizationService);
        var allowedKeys = available.Select(x => x.Key).ToHashSet(StringComparer.Ordinal);
        var selected = (model.SelectedItems ?? new List<string>())
            .Where(allowedKeys.Contains)
            .Distinct(StringComparer.Ordinal)
            .ToList();

        var claimType = QuickAccessCatalog.ClaimPrefix + tenantId;
        var titles = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var item in available.Where(x => selected.Contains(x.Key)))
        {
            var submitted = model.CustomTitles != null &&
                model.CustomTitles.TryGetValue(item.Key, out var value)
                    ? value?.Trim()
                    : null;
            var title = string.IsNullOrWhiteSpace(submitted) ? item.Title : submitted;
            titles[item.Key] = title.Length > 60 ? title[..60] : title;
        }

        var oldClaims = (await _userManager.GetClaimsAsync(user))
            .Where(x => x.Type == claimType || x.Type == claimType + ":Titles").ToList();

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

        var titleResult = await _userManager.AddClaimAsync(
            user, new Claim(claimType + ":Titles", JsonSerializer.Serialize(titles)));

        if (!titleResult.Succeeded)
            return StatusCode(500, "ذخیره نام‌های دسترسی سریع انجام نشد.");

        TempData["Success"] = "منوی دسترسی سریع ذخیره شد.";
        return RedirectToAction(nameof(Configure));
    }
}
