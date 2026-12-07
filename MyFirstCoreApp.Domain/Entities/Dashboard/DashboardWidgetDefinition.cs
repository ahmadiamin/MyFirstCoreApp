using MyFirstCoreApp.Domain.Common;

namespace MyFirstCoreApp.Domain.Entities.Dashboard;

/// <summary>تعریف مرکزی ویجت‌های قابل استفاده در داشبورد.</summary>
public sealed class DashboardWidgetDefinition : BaseEntity
{
    public string Key { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string Icon { get; set; } = "fa-solid fa-chart-simple";
    /// <summary>Kpi, Mixed, List, Chart, Table</summary>
    public string OutputType { get; set; } = "Kpi";
    /// <summary>sm, md, lg, full</summary>
    public string DefaultSize { get; set; } = "md";
    public string? RequiredPermission { get; set; }
    public int SortOrder { get; set; }
    public bool IsActive { get; set; } = true;
    public ICollection<TenantDashboardWidget> TenantWidgets { get; set; } = new List<TenantDashboardWidget>();
}

/// <summary>چیدمان و تنظیمات هر ویجت برای یک شرکت.</summary>
public sealed class TenantDashboardWidget : TenantEntity
{
    public int WidgetDefinitionId { get; set; }
    public DashboardWidgetDefinition WidgetDefinition { get; set; } = null!;
    public string? TitleOverride { get; set; }
    public string? IconOverride { get; set; }
    public string? OutputTypeOverride { get; set; }
    public string Size { get; set; } = "md";
    public int SortOrder { get; set; }
    public bool IsEnabled { get; set; } = true;
    public string? ConfigurationJson { get; set; }
}
