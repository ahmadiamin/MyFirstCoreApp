namespace MyFirstCoreApp.Models.ViewModels;

public sealed class DashboardWidgetSettingItem
{
    public int Id { get; set; }
    public string Key { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string? TitleOverride { get; set; }
    public string Icon { get; set; } = string.Empty;
    public string? IconOverride { get; set; }
    public string OutputType { get; set; } = string.Empty;
    public string Size { get; set; } = "md";
    public int SortOrder { get; set; }
    public bool IsEnabled { get; set; }
    public string? RequiredPermission { get; set; }
}

public sealed class DashboardConfigureViewModel
{
    public List<DashboardWidgetSettingItem> Widgets { get; set; } = new();
}
