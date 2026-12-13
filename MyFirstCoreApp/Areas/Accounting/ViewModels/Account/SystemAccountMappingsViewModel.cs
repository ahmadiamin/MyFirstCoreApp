namespace MyFirstCoreApp.Areas.Accounting.ViewModels.Account;

public sealed class SystemAccountMappingsViewModel
{
    public List<SystemAccountMappingRowViewModel> Rows { get; set; } = new();
    public List<SystemAccountOptionViewModel> Accounts { get; set; } = new();
}

public sealed class SystemAccountMappingRowViewModel
{
    public int Key { get; set; }
    public string Name { get; set; } = string.Empty;
    public int? AccountId { get; set; }
}

public sealed class SystemAccountOptionViewModel
{
    public int Id { get; set; }
    public string Label { get; set; } = string.Empty;
}
