using MyFirstCoreApp.Domain.Common;

namespace MyFirstCoreApp.Domain.Entities.Banking;

/// <summary>
/// تخصیص بخشی از یک پرداخت ثبت‌شده به یک قسط تسهیلات.
/// چرخه قطعی/ابطال پرداخت از موجودیت Payment موجود پیروی می‌کند.
/// </summary>
public class BankFinancingPaymentAllocation : TenantEntity
{
    public int BankFinancingInstallmentId { get; set; }
    public BankFinancingInstallment Installment { get; set; } = null!;

    public int BankFinancingPaymentId { get; set; }
    public BankFinancingPayment Payment { get; set; } = null!;

    public decimal Amount { get; set; }
    public decimal PrincipalAmount { get; set; }
    public decimal InterestAmount { get; set; }
    public decimal LateFeeAmount { get; set; }
    public string? Description { get; set; }
}
