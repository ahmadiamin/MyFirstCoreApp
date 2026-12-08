using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using MyFirstCoreApp.Models.ViewModels;

namespace MyFirstCoreApp.Services;

public static class QuickAccessCatalog
{
    public const string ClaimPrefix = "QuickAccessMenu:";

    // عملیات پرتکرار مستقل از منوی درختی؛ فقط برای کاربران دارای مجوز نمایش داده می‌شوند.
    private static readonly QuickAccessItem[] ActionItems =
    {
        new()
        {
            Key = "action:contact:create",
            Title = "ثبت طرف حساب",
            Icon = "fa fa-address-card",
            Url = "/Contacts/Contacts/Create",
            Permission = "Contact.Create"
        },
        new()
        {
            Key = "action:account:create",
            Title = "ثبت حساب",
            Icon = "fa fa-wallet",
            Url = "/Accounting/Accounts/Create",
            Permission = "Account.Create"
        },
        new()
        {
            Key = "action:warehouse:create",
            Title = "ثبت انبار",
            Icon = "fa fa-warehouse",
            Url = "/Inventory/Warehouses/Create",
            Permission = "Warehouse.Create"
        },
        new()
        {
            Key = "action:cheque:create",
            Title = "ثبت چک",
            Icon = "fa fa-money-check",
            Url = "/Banking/Cheques/Create",
            Permission = "Cheque.Create"
        },
        new()
        {
            Key = "action:product:create",
            Title = "ثبت کالا",
            Icon = "fa fa-cube",
            Url = "/Inventory/Products/Create",
            Permission = "Product.Create"
        },
        new()
        {
            Key = "action:expense:create",
            Title = "ثبت هزینه",
            Icon = "fa fa-receipt",
            Url = "/Accounting/Expenses/Create",
            Permission = "ProjectExpense.Create"
        },
        new()
        {
            Key = "action:invoice:create-sale",
            Title = "ثبت فاکتور فروش",
            Icon = "fa fa-file-invoice",
            Url = "/Invoicing/Invoices/Create?invoiceType=2",
            Permission = "Invoice.Create"
        },
        new()
        {
            Key = "action:invoice:create-purchase",
            Title = "ثبت فاکتور خرید",
            Icon = "fa fa-cart-plus",
            Url = "/Invoicing/Invoices/Create?invoiceType=3",
            Permission = "Invoice.Create"
        },
        new()
        {
            Key = "action:invoice:create-preinvoice",
            Title = "ثبت پیش‌فاکتور",
            Icon = "fa fa-file-circle-plus",
            Url = "/Invoicing/Invoices/Create?invoiceType=1",
            Permission = "Invoice.Create"
        },
        new()
        {
            Key = "action:payment:create-received",
            Title = "ثبت دریافت",
            Icon = "fa fa-hand-holding-dollar",
            Url = "/Banking/Payments/Create?paymentType=1",
            Permission = "Payment.Create"
        },
        new()
        {
            Key = "action:payment:create-paid",
            Title = "ثبت پرداخت",
            Icon = "fa fa-money-bill-transfer",
            Url = "/Banking/Payments/Create?paymentType=2",
            Permission = "Payment.Create"
        }
    };

    public static async Task<List<QuickAccessItem>> BuildAsync(
        IEnumerable<MenuViewModel> menus,
        ClaimsPrincipal user,
        IAuthorizationService authorizationService)
    {
        var result = Flatten(menus);

        foreach (var action in ActionItems)
        {
            var authorization = await authorizationService.AuthorizeAsync(user, action.Permission);
            if (authorization.Succeeded)
                result.Add(new QuickAccessItem
                {
                    Key = action.Key,
                    Title = action.Title,
                    CustomTitle = action.Title,
                    Icon = action.Icon,
                    Url = action.Url,
                    Permission = action.Permission
                });
        }

        return result;
    }

    // منوها از ساختار اصلی منوی برنامه می‌آیند؛ بنابراین فهرست ثابت و ناقص نداریم.
    public static List<QuickAccessItem> Flatten(IEnumerable<MenuViewModel> menus)
    {
        var result = new List<QuickAccessItem>();
        foreach (var menu in menus)
            AddMenu(result, menu, null);

        return result;
    }

    private static void AddMenu(
        ICollection<QuickAccessItem> result,
        MenuViewModel menu,
        string? parentTitle)
    {
        var title = string.IsNullOrWhiteSpace(parentTitle)
            ? menu.Title
            : $"{parentTitle} / {menu.Title}";

        // فقط گزینه‌هایی که مقصد واقعی دارند قابل افزودن به دسترسی سریع هستند.
        if (!string.IsNullOrWhiteSpace(menu.Url) &&
            !string.Equals(menu.Url.Trim(), "#", StringComparison.Ordinal))
        {
            result.Add(new QuickAccessItem
            {
                Key = menu.Id.ToString(),
                Title = title,
                Icon = string.IsNullOrWhiteSpace(menu.Icon) ? "fa fa-link" : menu.Icon,
                Url = menu.Url
            });
        }

        foreach (var child in menu.Children)
            AddMenu(result, child, title);
    }


    public static Dictionary<string, string> ReadCustomTitles(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return new Dictionary<string, string>(StringComparer.Ordinal);

        try
        {
            return System.Text.Json.JsonSerializer.Deserialize<Dictionary<string, string>>(value)
                ?? new Dictionary<string, string>(StringComparer.Ordinal);
        }
        catch (System.Text.Json.JsonException)
        {
            return new Dictionary<string, string>(StringComparer.Ordinal);
        }
    }

    public static List<string> ReadSelection(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return new List<string>();

        try
        {
            return System.Text.Json.JsonSerializer.Deserialize<List<string>>(value)
                ?? new List<string>();
        }
        catch (System.Text.Json.JsonException)
        {
            return new List<string>();
        }
    }
}
