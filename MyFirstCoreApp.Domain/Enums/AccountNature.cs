using System.ComponentModel.DataAnnotations;

namespace MyFirstCoreApp.Domain.Enums;

/// <summary>ماهیت طبیعی حساب در کدینگ حسابداری.</summary>
public enum AccountNature
{
    [Display(Name = "بدهکار")]
    Debit = 1,

    [Display(Name = "بستانکار")]
    Credit = 2,

    [Display(Name = "خنثی")]
    Neutral = 3
}
