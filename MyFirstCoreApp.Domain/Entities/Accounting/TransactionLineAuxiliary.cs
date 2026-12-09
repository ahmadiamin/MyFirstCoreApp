using MyFirstCoreApp.Domain.Common;

namespace MyFirstCoreApp.Domain.Entities.Accounting;

/// <summary>اتصال چند بُعد تفصیلی شناور به یک سطر سند.</summary>
public class TransactionLineAuxiliary : TenantEntity
{
    public int TransactionLineId { get; set; }
    public TransactionLine TransactionLine { get; set; } = null!;

    public int AuxiliaryDimensionId { get; set; }
    public AuxiliaryDimension AuxiliaryDimension { get; set; } = null!;

    public int AuxiliaryDimensionValueId { get; set; }
    public AuxiliaryDimensionValue AuxiliaryDimensionValue { get; set; } = null!;
}
