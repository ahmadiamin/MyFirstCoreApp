using Microsoft.AspNetCore.Authorization;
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
    private readonly IAuthorizationService _authorizationService;

    public QuickAccessMenuViewComponent(
        UserManager<ApplicationUser> userManager,
        IMenuService menuService,
        IAuthorizationService authorizationService)
    {
        _userManager = userManager;
        _menuService = menuService;
        _authorizationService = authorizationService;
    }

    public async Task<IViewComponentResult> InvokeAsync()
    {
        var currentUser = ViewContext.HttpContext.User;
        if (currentUser.Identity?.IsAuthenticated != true)
            return Content(string.Empty);

        var user = await _userManager.GetUserAsync(currentUser);
        if (user == null || !int.TryParse(currentUser.FindFirst("TenantId")?.Value, out var tenantId))
            return Content(string.Empty);

        var claimType = QuickAccessCatalog.ClaimPrefix + tenantId;
        var claims = await _userManager.GetClaimsAsync(user);
        var saved = claims.FirstOrDefault(x => x.Type == claimType)?.Value;
        var titleClaim = claims.FirstOrDefault(x => x.Type == claimType + ":Titles")?.Value;
        var selected = QuickAccessCatalog.ReadSelection(saved).ToHashSet(StringComparer.Ordinal);
        var customTitles = QuickAccessCatalog.ReadCustomTitles(titleClaim);

        var available = await QuickAccessCatalog.BuildAsync(
            await _menuService.GetUserMenusAsync(currentUser),
            currentUser,
            _authorizationService);

        var items = available.Where(x => selected.Contains(x.Key)).ToList();
        foreach (var item in items)
            if (customTitles.TryGetValue(item.Key, out var title))
                item.CustomTitle = title;
        ViewData["QuickAccessItems"] = items;
        return View();
    }
}
