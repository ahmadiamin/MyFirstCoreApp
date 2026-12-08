using MyFirstCoreApp.Models.ViewModels;

namespace MyFirstCoreApp.Services;

public static class QuickAccessCatalog
{
    public const string ClaimPrefix = "QuickAccessMenu:";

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
