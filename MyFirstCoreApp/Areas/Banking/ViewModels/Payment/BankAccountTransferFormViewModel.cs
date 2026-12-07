using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc.Rendering;
using MyFirstCoreApp.Domain.Enums;

namespace MyFirstCoreApp.Areas.Banking.ViewModels.Payment;

public sealed class BankAccountTransferFormViewModel
{
    public int Id { get; set; }
    [Display(Name = "شماره")]
    public int Number { get; set; }

    [Required(ErrorMessage = "تاریخ الزامی است")]
    [Display(Name = "تاریخ انتقال")]
    public string Date { get; set; } = string.Empty;

    [Display(Name = "حساب مبدأ")]
    [Range(1, int.MaxValue, ErrorMessage = "حساب مبدأ را انتخاب کنید")]
    public int FromBankAccountId { get; set; }

    [Display(Name = "حساب مقصد")]
    [Range(1, int.MaxValue, ErrorMessage = "حساب مقصد را انتخاب کنید")]
    public int ToBankAccountId { get; set; }

    [Display(Name = "مبلغ انتقال (ریال)")]
    [Range(1, long.MaxValue, ErrorMessage = "مبلغ باید بیشتر از صفر باشد")]
    public decimal Amount { get; set; }

    [Display(Name = "کارمزد بانکی (ریال)")]
    [Range(0, long.MaxValue, ErrorMessage = "کارمزد نمی‌تواند منفی باشد")]
    public decimal BankFee { get; set; }

    [Display(Name = "روش پرداخت کارمزد")]
    public PaymentMethod PaymentMethod { get; set; } = PaymentMethod.BankTransfer;

    [Display(Name = "شماره پیگیری")]
    [MaxLength(200)]
    public string? Reference { get; set; }

    [Display(Name = "توضیحات")]
    [MaxLength(2000)]
    public string? Description { get; set; }

    public List<SelectListItem> BankAccountOptions { get; set; } = new();
}
