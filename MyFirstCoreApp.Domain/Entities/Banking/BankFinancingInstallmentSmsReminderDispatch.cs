using MyFirstCoreApp.Domain.Common;

namespace MyFirstCoreApp.Domain.Entities.Banking;

public sealed class BankFinancingInstallmentSmsReminderDispatch : TenantEntity
{
    public int InstallmentId { get; set; }
    public DateOnly DueDate { get; set; }
    public InstallmentSmsReminderKind Kind { get; set; }
    public InstallmentSmsReminderStatus Status { get; set; }
    public string? RecipientMobile { get; set; }
    public string? ProviderRequestId { get; set; }
    public DateTime? ScheduledAtLocal { get; set; }
    public DateTime LastAttemptAtUtc { get; set; }
    public DateTime? NextAttemptAtUtc { get; set; }
    public int AttemptCount { get; set; }
    public string? LastError { get; set; }
}

public enum InstallmentSmsReminderKind
{
    DayBefore = 1,
    DueDay = 2
}

public enum InstallmentSmsReminderStatus
{
    Pending = 1,
    Accepted = 2,
    Failed = 3
}
