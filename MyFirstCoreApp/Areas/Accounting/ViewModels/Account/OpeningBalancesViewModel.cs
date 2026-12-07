using System.ComponentModel.DataAnnotations;

namespace MyFirstCoreApp.Areas.Accounting.ViewModels.Account;

public class OpeningBalancesViewModel
{
    [Required(ErrorMessage = "تاریخ افتتاحیه الزامی است.")]
    [Display(Name = "تاریخ افتتاحیه")]
    public string OpeningDate { get; set; } = string.Empty;

    public bool HasExistingOpening { get; set; }

    public List<OpeningBalanceRowViewModel> Rows { get; set; } = new();
}

public class OpeningBalanceRowViewModel
{
    public int AccountId { get; set; }
    public string AccountName { get; set; } = string.Empty;
    public string? AccountCode { get; set; }
    public string AccountTypeName { get; set; } = string.Empty;

    // Amount is text so Persian digits and thousands separators can be accepted.
    public string AmountText { get; set; } = "0";

    // true = debit, false = credit
    public bool IsDebit { get; set; } = true;
}
