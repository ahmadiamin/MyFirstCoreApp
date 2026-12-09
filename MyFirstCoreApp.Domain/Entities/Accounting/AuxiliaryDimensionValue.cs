using MyFirstCoreApp.Domain.Common;

namespace MyFirstCoreApp.Domain.Entities.Accounting;

/// <summary>مقدار قابل انتخاب برای یک بُعد تفصیلی شناور.</summary>
public class AuxiliaryDimensionValue : TenantEntity
{
    public int AuxiliaryDimensionId { get; set; }
    public AuxiliaryDimension AuxiliaryDimension { get; set; } = null!;

    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string? ReferenceType { get; set; }
    public int? ReferenceId { get; set; }
    public bool IsActive { get; set; } = true;
}
