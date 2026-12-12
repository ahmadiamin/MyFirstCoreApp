using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc.Rendering;
using MyFirstCoreApp.Domain.Enums;

namespace MyFirstCoreApp.Areas.Accounting.ViewModels.Account;

public class AccountFormViewModel
{
    public int Id { get; set; }

    [Required(ErrorMessage = "نام حساب الزامی است")]
    [Display(Name = "نام حساب")]
    [MaxLength(200)]
    public string Name { get; set; } = string.Empty;

    [Display(Name = "کد حساب")]
    [MaxLength(50)]
    public string? Code { get; set; }

    [Display(Name = "سطح حساب")]
    public int LevelNumber { get; set; }

    [Display(Name = "حساب والد")]
    public int? ParentId { get; set; }

    [Display(Name = "ماهیت حساب")]
    public AccountNature Nature { get; set; } = AccountNature.Neutral;

    [Display(Name = "ثبت سند مستقیم مجاز باشد")]
    public bool IsPostingAllowed { get; set; } = true;

    [Required(ErrorMessage = "دسته‌بندی حساب الزامی است")]
    [Display(Name = "دسته‌بندی حساب")]
    public int AccountCategoryId { get; set; }

    [Required(ErrorMessage = "نوع حساب الزامی است")]
    [Display(Name = "نوع حساب")]
    public AccountType AccountType { get; set; } = AccountType.Bank;

    // ---- اطلاعات بانکی ----

    [Display(Name = "نام بانک")]
    [MaxLength(200)]
    public string? BankName { get; set; }

    [Display(Name = "شماره حساب")]
    [MaxLength(50)]
    public string? AccountNumber { get; set; }

    [Display(Name = "شماره کارت")]
    [MaxLength(30)]
    public string? CardNumber { get; set; }

    [Display(Name = "شماره شبا")]
    [MaxLength(32)]
    public string? ShebaNumber { get; set; }

    [Display(Name = "مالکیت بانک یا صندوق")]
    public AccountingScope BankOwnershipScope { get; set; } = AccountingScope.Unclassified;

    // ---- مالی ----

    // ---- وضعیت ----

    [Display(Name = "حساب پیش‌فرض این نوع")]
    public bool IsDefault { get; set; }

    [Display(Name = "فعال")]
    public bool IsActive { get; set; } = true;

    [Display(Name = "توضیحات")]
    [MaxLength(1000)]
    public string? Description { get; set; }

    // ---- Dropdown ----

    public List<SelectListItem> CategoryOptions { get; set; } = new();
    public List<SelectListItem> AccountTypeOptions { get; set; } = new();
    public List<SelectListItem> LevelOptions { get; set; } = new();
    public List<SelectListItem> ParentOptions { get; set; } = new();
    public List<SelectListItem> NatureOptions { get; set; } = new();
    public Dictionary<int, bool> LevelPostingDefaults { get; set; } = new();
    public Dictionary<int, ParentLevelInfo> ParentLevelMap { get; set; } = new();
}

public class ParentLevelInfo
{
    public int LevelNumber { get; set; }
    public bool IsPostingAllowed { get; set; }
    public bool CanBeParent { get; set; }
    public string? ParentBlockReason { get; set; }
    public int AccountCategoryId { get; set; }
    public int AccountType { get; set; }
    public int Nature { get; set; }
}
