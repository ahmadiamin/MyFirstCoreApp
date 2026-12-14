using System.ComponentModel.DataAnnotations;
using MyFirstCoreApp.Domain.Enums;

namespace MyFirstCoreApp.Areas.Banking.ViewModels.Payment;

public sealed class PaymentSettingsViewModel
{
    [Display(Name = "روش پرداخت پیش‌فرض پرداخت‌های خروجی")]
    public PaymentMethod DefaultOutgoingPaymentMethod { get; set; } = PaymentMethod.Pos;
}
