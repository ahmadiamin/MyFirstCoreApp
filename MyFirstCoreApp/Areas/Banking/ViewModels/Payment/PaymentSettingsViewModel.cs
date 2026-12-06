using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc.Rendering;
using MyFirstCoreApp.Domain.Enums;

namespace MyFirstCoreApp.Areas.Banking.ViewModels.Payment;

public sealed class PaymentSettingsViewModel
{
    [Display(Name = "روش پرداخت پیش‌فرض پرداخت‌های خروجی")]
    public PaymentMethod DefaultOutgoingPaymentMethod { get; set; } = PaymentMethod.Pos;

    [Display(Name = "حساب هزینه کارمزد نقد")]
    public int? CashFeeExpenseAccountId { get; set; }
    [Display(Name = "حساب هزینه کارمزد انتقال بانکی")]
    public int? BankTransferFeeExpenseAccountId { get; set; }
    [Display(Name = "حساب هزینه کارمزد کارت‌به‌کارت")]
    public int? CardFeeExpenseAccountId { get; set; }
    [Display(Name = "حساب هزینه کارمزد کارت‌خوان")]
    public int? PosFeeExpenseAccountId { get; set; }
    [Display(Name = "حساب هزینه کارمزد پرداخت اینترنتی")]
    public int? InternetFeeExpenseAccountId { get; set; }
    [Display(Name = "حساب هزینه کارمزد سایر روش‌ها")]
    public int? OtherFeeExpenseAccountId { get; set; }

    public List<SelectListItem> ExpenseAccountOptions { get; set; } = new();
}
