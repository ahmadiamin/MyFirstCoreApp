using MyFirstCoreApp.Domain.Common;

namespace MyFirstCoreApp.Domain.Entities.Banking;

/// <summary>
/// تخصیص بخشی از یک پرداخت تسهیلات به یک قسط.
/// </summary>
public class BankFinancingPaymentAllocation : TenantEntity
{
    public int BankFinancingInstallmentId { get; set; }
    public BankFinancingInstallment Installment { get; set; } = null!;

    public int BankFinancingPaymentId { get; set; }
    public BankFinancingPayment BankFinancingPayment { get; set; } = null!;

    public decimal Amount { get; set; }
    public decimal PrincipalAmount { get; set; }
    public decimal InterestAmount { get; set; }
    public decimal LateFeeAmount { get; set; }
    public string? Description { get; set; }
}
