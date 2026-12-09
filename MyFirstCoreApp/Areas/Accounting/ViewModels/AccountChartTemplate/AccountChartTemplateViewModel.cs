namespace MyFirstCoreApp.Areas.Accounting.ViewModels.AccountChartTemplate;

public class AccountChartTemplateViewModel
{
    public string TemplateName { get; set; } = "الگوی پایه کدینگ حسابداری";
    public int TotalCount { get; set; }
    public int NewCount { get; set; }
    public int ExistingCount { get; set; }
    public int UpdateCount { get; set; }
    public int ConflictCount { get; set; }
    public bool SettingsReady { get; set; }
    public bool CanImport { get; set; }
    public string? BlockReason { get; set; }
    public List<string> Conflicts { get; set; } = new();
    public List<AccountChartTemplateRowViewModel> Rows { get; set; } = new();
}

public class AccountChartTemplateRowViewModel
{
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public int LevelNumber { get; set; }
    public string? ParentCode { get; set; }
    public string NatureName { get; set; } = string.Empty;
    public string Status { get; set; } = string.Empty;
    public bool IsConflict { get; set; }
}
