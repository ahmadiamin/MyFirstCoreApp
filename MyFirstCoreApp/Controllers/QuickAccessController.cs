using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using MyFirstCoreApp.Domain.Entities.Identity;
using MyFirstCoreApp.Models.ViewModels;
using MyFirstCoreApp.Services;

namespace MyFirstCoreApp.Controllers;

[Authorize]
public sealed class QuickAccessController : Controller
{
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly IAuthorizationService _authorization;

    public QuickAccessController(
        UserManager<ApplicationUser> userManager,
        IAuthorizationService authorization)
    {
        _userManager = userManager;
        _authorization = authorization;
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
        var selected = string.IsNullOrWhiteSpace(saved)
            ? QuickAccessCatalog.DefaultSelection
            : JsonSerializer.Deserialize<List<string>>(saved) ?? new List<string>();

        var available = new List<QuickAccessItem>();
        foreach (var item in QuickAccessCatalog.Items)
        {
            if ((await _authorization.AuthorizeAsync(User, null, item.Permission)).Succeeded)
                available.Add(item);
        }

        return View(new QuickAccessConfigureViewModel
        {
            AvailableItems = available,
            SelectedItems = selected.Where(key => available.Any(x => x.Key == key)).ToList()
        });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Configure(QuickAccessConfigureViewModel model)
    {
        var user = await _userManager.GetUserAsync(User);
        if (user == null) return Challenge();
        if (!int.TryParse(User.FindFirst("TenantId")?.Value, out var tenantId)) return Forbid();

        var allowed = new List<string>();
        foreach (var key in (model.SelectedItems ?? new List<string>()).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            var item = QuickAccessCatalog.Find(key);
            if (item == null) continue;
            if ((await _authorization.AuthorizeAsync(User, null, item.Permission)).Succeeded)
                allowed.Add(item.Key);
        }

        var claimType = QuickAccessCatalog.ClaimPrefix + tenantId;
        var oldClaims = (await _userManager.GetClaimsAsync(user)).Where(x => x.Type == claimType).ToList();
        if (oldClaims.Count > 0)
        {
            var removed = await _userManager.RemoveClaimsAsync(user, oldClaims);
            if (!removed.Succeeded) return StatusCode(500, "ذخیره تنظیمات منوی سریع انجام نشد.");
        }

        var result = await _userManager.AddClaimAsync(user,
            new Claim(claimType, JsonSerializer.Serialize(allowed)));
        if (!result.Succeeded) return StatusCode(500, "ذخیره تنظیمات منوی سریع انجام نشد.");

        TempData["Success"] = "منوی دسترسی سریع ذخیره شد.";
        return RedirectToAction(nameof(Configure), new { area = "" });
    }
}
