using System.ComponentModel.DataAnnotations;

namespace MyFirstCoreApp.Areas.Tenancy.ViewModels;

public class CreateTenantViewModel
{
    [Required(ErrorMessage = "نام شرکت الزامی است")]
    [Display(Name = "نام شرکت / کسب و کار")]
    [MaxLength(200)]
    public string Name { get; set; } = string.Empty;

    [Display(Name = "نام حقوقی")]
    [MaxLength(300)]
    public string? LegalName { get; set; }

    [Display(Name = "شناسه ملی")]
    [MaxLength(20)]
    public string? NationalId { get; set; }

    [Display(Name = "کد اقتصادی")]
    [MaxLength(14, ErrorMessage = "شماره اقتصادی حداکثر باید ۱۴ رقم باشد.")]
    [RegularExpression(@"^$|^[0-9]{14}$", ErrorMessage = "شماره اقتصادی باید دقیقاً ۱۴ رقم باشد.")]
    public string? EconomicCode { get; set; }

    [Display(Name = "شماره ثبت")]
    [MaxLength(30)]
    public string? RegistrationNumber { get; set; }

    [Display(Name = "کد پستی")]
    [MaxLength(20)]
    public string? PostalCode { get; set; }

    [Display(Name = "تلفن")]
    [MaxLength(20)]
    public string? Phone { get; set; }

    [Display(Name = "آدرس")]
    [MaxLength(1000)]
    public string? Address { get; set; }

    public int? LogoAttachmentId { get; set; }
    public int? StampAttachmentId { get; set; }
    public int? SignatureAttachmentId { get; set; }

    [Display(Name = "کلید API پیامک")]
    [MaxLength(1000)]
    public string? SmsApiKeyInput { get; set; }

    [Display(Name = "شماره خط پیامک")]
    [MaxLength(50)]
    public string SmsLineNumber { get; set; } = "90008361";

    [Display(Name = "کد پترن پیامک لینک پرتال")]
    [MaxLength(50)]
    public string? PortalLinkPatternCode { get; set; }

    public bool SmsApiKeyConfigured { get; set; }
    public bool ClearSmsApiKey { get; set; }

    [Display(Name = "فعال‌سازی یادآوری سررسید چک‌ها")]
    public bool SmsChequeReminderEnabled { get; set; }

    [Display(Name = "ارسال یک روز قبل")]
    public bool SmsChequeReminderDayBeforeEnabled { get; set; }

    [Display(Name = "ارسال در روز سررسید")]
    public bool SmsChequeReminderDueDayEnabled { get; set; }

    [Display(Name = "ساعت ارسال")]
    public string SmsChequeReminderTime { get; set; } = "09:00";

    [Display(Name = "موبایل دریافت‌کنندهٔ یادآوری‌ها")]
    [MaxLength(30)]
    public string? SmsChequeReminderMobile { get; set; }

    [MaxLength(100)]
    [Display(Name = "کد الگوی پیامک یادآوری چک")]
    public string? SmsChequeReminderPatternCode { get; set; }

    [Display(Name = "فعال‌سازی یادآوری سررسید اقساط")]
    public bool SmsInstallmentReminderEnabled { get; set; }
    public bool SmsInstallmentReminderDayBeforeEnabled { get; set; }
    public bool SmsInstallmentReminderDueDayEnabled { get; set; }
    public string SmsInstallmentReminderTime { get; set; } = "09:00";
    [MaxLength(30)]
    public string? SmsInstallmentReminderMobile { get; set; }
    [MaxLength(100)]
    [Display(Name = "کد الگوی پیامک یادآوری قسط")]
    public string? SmsInstallmentReminderPatternCode { get; set; }
}
