using MyFirstCoreApp.Domain.Common;

namespace MyFirstCoreApp.Domain.Entities.Tenancy;

public sealed class TenantSmsSetting : BaseEntity
{
    public int TenantId { get; set; }
    public Tenant Tenant { get; set; } = null!;
    public string? ProtectedApiKey { get; set; }
    public string LineNumber { get; set; } = "90008361";
    public string? PortalLinkPatternCode { get; set; }
    public bool ChequeReminderEnabled { get; set; }
    public bool ChequeReminderDayBeforeEnabled { get; set; }
    public bool ChequeReminderDueDayEnabled { get; set; }
    public TimeOnly ChequeReminderTime { get; set; } = new(9, 0);
    public string? ChequeReminderMobile { get; set; }    
    public string? ChequeReminderPatternCode { get; set; }
    public bool InstallmentReminderEnabled { get; set; }
    public bool InstallmentReminderDayBeforeEnabled { get; set; }
    public bool InstallmentReminderDueDayEnabled { get; set; }
    public TimeOnly InstallmentReminderTime { get; set; } = new(9, 0);
    public string? InstallmentReminderMobile { get; set; }
    public string? InstallmentReminderPatternCode { get; set; }
}
