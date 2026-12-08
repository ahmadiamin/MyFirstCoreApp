using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using MyFirstCoreApp.Domain.Entities.Identity;
using MyFirstCoreApp.Services;

namespace MyFirstCoreApp.ViewComponents;

public sealed class QuickAccessMenuViewComponent : ViewComponent
{
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly IAuthorizationService _authorization;

    public QuickAccessMenuViewComponent(
        UserManager<ApplicationUser> userManager,
        IAuthorizationService authorization)
    {
        _userManager = userManager;
        _authorization = authorization;
    }

    public async Task<IViewComponentResult> InvokeAsync()
    {
        if (UserClaimsPrincipal.Identity?.IsAuthenticated != true)
            return Content(string.Empty);

        var user = await _userManager.GetUserAsync(UserClaimsPrincipal);
        if (user == null || !int.TryParse(UserClaimsPrincipal.FindFirst("TenantId")?.Value, out var tenantId))
            return Content(string.Empty);

        var claimType = QuickAccessCatalog.ClaimPrefix + tenantId;
        var claims = await _userManager.GetClaimsAsync(user);
        var saved = claims.FirstOrDefault(x => x.Type == claimType)?.Value;
        var selected = string.IsNullOrWhiteSpace(saved)
            ? QuickAccessCatalog.DefaultSelection
            : JsonSerializer.Deserialize<List<string>>(saved) ?? new List<string>();

        var items = new List<MyFirstCoreApp.Models.ViewModels.QuickAccessItem>();
        foreach (var key in selected.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            var item = QuickAccessCatalog.Find(key);
            if (item == null) continue;
            if ((await _authorization.AuthorizeAsync(UserClaimsPrincipal, null, item.Permission)).Succeeded)
                items.Add(item);
        }

        if (items.Count == 0) return Content(string.Empty);
        ViewData["QuickAccessItems"] = items;
        return View();
    }
}
