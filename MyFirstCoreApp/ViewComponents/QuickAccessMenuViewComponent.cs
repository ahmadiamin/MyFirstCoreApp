using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using MyFirstCoreApp.Domain.Entities.Identity;
using MyFirstCoreApp.Services;
using MyFirstCoreApp.Services.Interfaces;

namespace MyFirstCoreApp.ViewComponents;

public sealed class QuickAccessMenuViewComponent : ViewComponent
{
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly IMenuService _menuService;

    public QuickAccessMenuViewComponent(
        UserManager<ApplicationUser> userManager,
        IMenuService menuService)
    {
        _userManager = userManager;
        _menuService = menuService;
    }

    public async Task<IViewComponentResult> InvokeAsync()
    {
        if (HttpContext.User.Identity?.IsAuthenticated != true)
            return Content(string.Empty);

        var user = await _userManager.GetUserAsync(HttpContext.User);
        if (user == null || !int.TryParse(HttpContext.User.FindFirst("TenantId")?.Value, out var tenantId))
            return Content(string.Empty);

        var claimType = QuickAccessCatalog.ClaimPrefix + tenantId;
        var claims = await _userManager.GetClaimsAsync(user);
        var saved = claims.FirstOrDefault(x => x.Type == claimType)?.Value;
        var selected = QuickAccessCatalog.ReadSelection(saved).ToHashSet(StringComparer.Ordinal);

        var available = QuickAccessCatalog.Flatten(
            await _menuService.GetUserMenusAsync(HttpContext.User));

        var items = available.Where(x => selected.Contains(x.Key)).ToList();
        ViewData["QuickAccessItems"] = items;
        return View();
    }
}
