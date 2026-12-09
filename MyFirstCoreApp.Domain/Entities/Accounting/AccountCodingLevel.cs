using MyFirstCoreApp.Domain.Common;

namespace MyFirstCoreApp.Domain.Entities.Accounting;

/// <summary>تعریف یک سطح قابل تنظیم در ساختار کدینگ شرکت.</summary>
public class AccountCodingLevel : TenantEntity
{
    public int AccountCodingSettingId { get; set; }
    public AccountCodingSetting AccountCodingSetting { get; set; } = null!;

    public int LevelNumber { get; set; }
    public string Title { get; set; } = string.Empty;
    public int CodeLength { get; set; }
    public bool IsPostingAllowedByDefault { get; set; }
}
