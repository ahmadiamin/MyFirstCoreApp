using MyFirstCoreApp.Domain.Common;

namespace MyFirstCoreApp.Domain.Entities.Accounting;

/// <summary>تعریف بُعد تفصیلی شناور مانند طرف حساب یا پروژه.</summary>
public class AuxiliaryDimension : TenantEntity
{
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public bool IsRequired { get; set; }
    public bool IsActive { get; set; } = true;
    public int SortOrder { get; set; }

    public ICollection<AuxiliaryDimensionValue> Values { get; set; } = new List<AuxiliaryDimensionValue>();
}
