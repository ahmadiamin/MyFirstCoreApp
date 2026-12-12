using Microsoft.AspNetCore.Mvc;
using MyFirstCoreApp.Models.ViewModels;
using MyFirstCoreApp.Services.Interfaces;

namespace MyFirstCoreApp.ViewComponents
{
    public class AdminMenuViewComponent : ViewComponent
    {
        private static readonly HashSet<string> HiddenMenuTitles =
            new(StringComparer.Ordinal)
            {
                "پاکسازی حساب‌های قدیمی خالی",
                "بررسی حساب‌های قدیمی"
            };

        private readonly IMenuService _menuService;

        public AdminMenuViewComponent(IMenuService menuService)
        {
            _menuService = menuService;
        }

        public async Task<IViewComponentResult> InvokeAsync()
        {
            var user = ViewContext.HttpContext.User;

            var menus = await _menuService.GetUserMenusAsync(user);

            RemoveLegacyAccountTools(menus);

            return View(menus);
        }

        private static void RemoveLegacyAccountTools(List<MenuViewModel> menus)
        {
            menus.RemoveAll(menu => HiddenMenuTitles.Contains(menu.Title));

            foreach (var menu in menus)
            {
                RemoveLegacyAccountTools(menu.Children);
            }
        }
    }
}
