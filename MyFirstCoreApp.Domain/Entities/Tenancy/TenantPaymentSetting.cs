using MyFirstCoreApp.Domain.Common;
using MyFirstCoreApp.Domain.Enums;

namespace MyFirstCoreApp.Domain.Entities.Tenancy;

/// <summary>
/// تنظیمات روش پرداخت و حساب هزینه کارمزد برای هر شرکت.
/// </summary>
public sealed class TenantPaymentSetting : TenantEntity
{
    public Tenant Tenant { get; set; } = null!;
    /// <summary>روش پیش‌فرض پرداخت‌های خروجی شرکت.</summary>
    public PaymentMethod DefaultOutgoingPaymentMethod { get; set; } = PaymentMethod.Pos;

    public int? CashFeeExpenseAccountId { get; set; }
    public int? BankTransferFeeExpenseAccountId { get; set; }
    public int? CardFeeExpenseAccountId { get; set; }
    public int? PosFeeExpenseAccountId { get; set; }
    public int? InternetFeeExpenseAccountId { get; set; }
    public int? OtherFeeExpenseAccountId { get; set; }
}
