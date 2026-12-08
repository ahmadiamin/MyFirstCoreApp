using Microsoft.AspNetCore.Mvc;
using MyFirstCoreApp.Services.Interfaces;

namespace MyFirstCoreApp.ViewComponents
{
    public class TopNavbarMenuViewComponent : ViewComponent
    {
        private readonly IMenuService _menuService;

        public TopNavbarMenuViewComponent(IMenuService menuService)
        {
            _menuService = menuService;
        }

        public async Task<IViewComponentResult> InvokeAsync()
        {
            var menus = await _menuService.GetUserMenusAsync(ViewContext.HttpContext.User);
            return View(menus);
        }
    }
}