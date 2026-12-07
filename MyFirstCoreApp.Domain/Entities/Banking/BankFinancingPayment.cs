using MyFirstCoreApp.Domain.Common;
using MyFirstCoreApp.Domain.Entities.Accounting;
using MyFirstCoreApp.Domain.Enums;

namespace MyFirstCoreApp.Domain.Entities.Banking;

/// <summary>
/// پرداخت مربوط به تسهیلات بانکی؛ مستقل از پرداخت‌های فاکتوری.
/// در پرداخت چکی، تا زمان پاس‌شدن چک وضعیت Pending باقی می‌ماند.
/// </summary>
public class BankFinancingPayment : TenantEntity
{
    public int BankFinancingId { get; set; }
    public BankFinancing BankFinancing { get; set; } = null!;

    public DateOnly Date { get; set; }
    public decimal Amount { get; set; }
    public decimal BankFee { get; set; }
    public PaymentMethod PaymentMethod { get; set; }
    public BankFinancingPaymentStatus Status { get; set; } = BankFinancingPaymentStatus.Pending;

    public int? BankAccountId { get; set; }
    public Account? BankAccount { get; set; }

    public int? ChequeId { get; set; }
    public Cheque? Cheque { get; set; }

    /// <summary>سند ثبت تسویه واقعی قسط؛ برای چک پس از پاس‌شدن ایجاد می‌شود.</summary>
    public int? TransactionId { get; set; }
    public Transaction? Transaction { get; set; }

    public string? Reference { get; set; }
    public string? Description { get; set; }

    public ICollection<BankFinancingPaymentAllocation> Allocations { get; set; }
        = new List<BankFinancingPaymentAllocation>();
}
