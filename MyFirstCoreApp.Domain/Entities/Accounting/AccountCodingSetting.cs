using MyFirstCoreApp.Domain.Common;

namespace MyFirstCoreApp.Domain.Entities.Accounting;

/// <summary>تنظیمات کدینگ حسابداری مستقل برای هر شرکت.</summary>
public class AccountCodingSetting : TenantEntity
{
    public bool AutoGenerateCodes { get; set; } = true;
    public bool AllowManualCodeEdit { get; set; } = true;
    public ICollection<AccountCodingLevel> Levels { get; set; } = new List<AccountCodingLevel>();
}
