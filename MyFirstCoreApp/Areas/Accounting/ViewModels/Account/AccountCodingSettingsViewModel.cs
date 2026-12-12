using System.ComponentModel.DataAnnotations;

namespace MyFirstCoreApp.Areas.Accounting.ViewModels.Account;

public class AccountCodingSettingsViewModel
{
    [Display(Name = "تولید خودکار کد")]
    public bool AutoGenerateCodes { get; set; } = true;

    [Display(Name = "امکان ویرایش دستی کد")]
    public bool AllowManualCodeEdit { get; set; } = false;

    public List<AccountCodingLevelInputModel> Levels { get; set; } = new();
}

public class AccountCodingLevelInputModel
{
    public int LevelNumber { get; set; }

    [Required(ErrorMessage = "عنوان سطح الزامی است")]
    [MaxLength(100)]
    [Display(Name = "عنوان سطح")]
    public string Title { get; set; } = string.Empty;

    [Range(1, 18, ErrorMessage = "طول کد باید بین ۱ تا ۱۸ رقم باشد")]
    [Display(Name = "طول کد")]
    public int CodeLength { get; set; } = 2;

    [Display(Name = "ثبت سند در این سطح مجاز باشد")]
    public bool IsPostingAllowedByDefault { get; set; }
}
