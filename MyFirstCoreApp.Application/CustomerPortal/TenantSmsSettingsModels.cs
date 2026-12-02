namespace MyFirstCoreApp.Application.CustomerPortal;

public sealed record TenantSmsSettingsSummary(
    bool ApiKeyConfigured,
    string LineNumber,
    string? PortalLinkText,
    bool ChequeReminderEnabled,
    bool ChequeReminderDayBeforeEnabled,
    bool ChequeReminderDueDayEnabled,
    TimeOnly ChequeReminderTime,
    string? ChequeReminderMobile,
    string? ChequeReminderPatternCode,
    bool InstallmentReminderEnabled,
    bool InstallmentReminderDayBeforeEnabled,
    bool InstallmentReminderDueDayEnabled,
    TimeOnly InstallmentReminderTime,
    string? InstallmentReminderMobile,
    string? InstallmentReminderPatternCode);

public sealed record TenantSmsConfiguration(
    string ApiKey,
    string LineNumber,
    string? PortalLinkPatternCode,
    string? ChequeReminderMobile,
    string? ChequeReminderPatternCode,
    string? InstallmentReminderMobile,
    string? InstallmentReminderPatternCode);
