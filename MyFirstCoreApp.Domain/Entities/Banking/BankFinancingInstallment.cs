using MyFirstCoreApp.Domain.Common;

namespace MyFirstCoreApp.Domain.Entities.Banking;

/// <summary>
/// یک قسط از جدول اقساط تسهیلات؛ مبلغ و تاریخ ثبت‌شده توسط بانک مرجع قطعی است.
/// </summary>
public class BankFinancingInstallment : TenantEntity
{
    public int BankFinancingId { get; set; }
    public BankFinancing BankFinancing { get; set; } = null!;

    public int InstallmentNumber { get; set; }
    public DateOnly DueDate { get; set; }

    /// <summary>مبلغ کل قسط طبق اعلام بانک.</summary>
    public decimal Amount { get; set; }

    /// <summary>تفکیک اصل؛ اگر بانک اعلام نکرده باشد null می‌ماند.</summary>
    public decimal? PrincipalAmount { get; set; }

    /// <summary>تفکیک سود؛ اگر بانک اعلام نکرده باشد null می‌ماند.</summary>
    public decimal? InterestAmount { get; set; }

    /// <summary>جریمه واقعی اعلام‌شده توسط بانک؛ بدون محاسبه خودکار.</summary>
    public decimal LateFeeAmount { get; set; }

    /// <summary>مشخص می‌کند ردیف از ابزار تولید پیش‌نویس ساخته شده است.</summary>
    public bool IsGenerated { get; set; }

    public string? Notes { get; set; }

    public ICollection<BankFinancingPaymentAllocation> PaymentAllocations { get; set; }
        = new List<BankFinancingPaymentAllocation>();
}
