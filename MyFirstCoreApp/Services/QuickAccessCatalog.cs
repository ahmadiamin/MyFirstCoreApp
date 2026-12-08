using MyFirstCoreApp.Models.ViewModels;

namespace MyFirstCoreApp.Services;

public static class QuickAccessCatalog
{
    public const string ClaimPrefix = "QuickAccessMenu:";

    public static readonly IReadOnlyList<QuickAccessItem> Items = new List<QuickAccessItem>
    {
        new() { Key = "invoice-sale", Title = "ثبت فاکتور فروش", Icon = "fa fa-file-invoice-dollar", Url = "/Invoicing/Invoices/Create?invoiceType=Sale", Permission = "Invoice.Create" },
        new() { Key = "invoice-purchase", Title = "ثبت فاکتور خرید", Icon = "fa fa-cart-shopping", Url = "/Invoicing/Invoices/Create?invoiceType=Purchase", Permission = "Invoice.Create" },
        new() { Key = "expense", Title = "ثبت هزینه", Icon = "fa fa-receipt", Url = "/Accounting/Expenses/Create", Permission = "ProjectExpense.Create" }
    };

    public static List<string> DefaultSelection => new() { "invoice-sale", "expense" };

    public static QuickAccessItem? Find(string key)
        => Items.FirstOrDefault(x => string.Equals(x.Key, key, StringComparison.OrdinalIgnoreCase));
}
