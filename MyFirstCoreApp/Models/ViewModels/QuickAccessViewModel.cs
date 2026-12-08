namespace MyFirstCoreApp.Models.ViewModels;

public sealed class QuickAccessItem
{
    public string Key { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string CustomTitle { get; set; } = string.Empty;
    public string Icon { get; set; } = "fa fa-bolt";
    public string Url { get; set; } = "#";
    public string Permission { get; set; } = string.Empty;
}

public sealed class QuickAccessConfigureViewModel
{
    public List<QuickAccessItem> AvailableItems { get; set; } = new();
    public List<string> SelectedItems { get; set; } = new();
    public Dictionary<string, string> CustomTitles { get; set; } = new(StringComparer.Ordinal);
}
