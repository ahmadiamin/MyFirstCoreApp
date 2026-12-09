using System.ComponentModel.DataAnnotations;

namespace MyFirstCoreApp.Areas.Accounting.ViewModels.Account;

public class AuxiliaryDimensionFormViewModel
{
    public int Id { get; set; }

    [Required(ErrorMessage = "کد بُعد الزامی است")]
    [MaxLength(50)]
    [Display(Name = "کد بُعد")]
    public string Code { get; set; } = string.Empty;

    [Required(ErrorMessage = "نام بُعد الزامی است")]
    [MaxLength(150)]
    [Display(Name = "عنوان بُعد")]
    public string Name { get; set; } = string.Empty;

    [Display(Name = "در سطر سند اجباری باشد")]
    public bool IsRequired { get; set; }

    [Display(Name = "فعال")]
    public bool IsActive { get; set; } = true;

    [Display(Name = "ترتیب نمایش")]
    public int SortOrder { get; set; }

    public List<AuxiliaryDimensionValueInputModel> Values { get; set; } = new();
}

public class AuxiliaryDimensionValueInputModel
{
    public int Id { get; set; }

    [Required(ErrorMessage = "کد مقدار الزامی است")]
    [MaxLength(50)]
    public string Code { get; set; } = string.Empty;

    [Required(ErrorMessage = "عنوان مقدار الزامی است")]
    [MaxLength(200)]
    public string Name { get; set; } = string.Empty;

    public bool IsActive { get; set; } = true;
}

public class AuxiliaryDimensionListItemViewModel
{
    public int Id { get; set; }
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public int ValuesCount { get; set; }
    public bool IsRequired { get; set; }
    public bool IsActive { get; set; }
}
