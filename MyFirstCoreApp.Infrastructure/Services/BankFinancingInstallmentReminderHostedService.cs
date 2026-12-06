using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using MyFirstCoreApp.Application.Interfaces;
using MyFirstCoreApp.Domain.Entities.Banking;
using MyFirstCoreApp.Domain.Entities.Tenancy;
using MyFirstCoreApp.Domain.Enums;
using MyFirstCoreApp.Infrastructure.Persistence;

namespace MyFirstCoreApp.Infrastructure.Services;

public sealed class BankFinancingInstallmentReminderHostedService : BackgroundService
{
    private static readonly TimeSpan PollInterval = TimeSpan.FromMinutes(1);
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<BankFinancingInstallmentReminderHostedService> _logger;

    public BankFinancingInstallmentReminderHostedService(IServiceScopeFactory scopeFactory,
        TimeProvider timeProvider, ILogger<BankFinancingInstallmentReminderHostedService> logger)
    {
        _scopeFactory = scopeFactory;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(PollInterval);
        do
        {
            try { await ProcessRemindersAsync(stoppingToken); }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            catch (Exception exception) { _logger.LogError(exception, "پردازش یادآوری اقساط تسهیلات با شکست مواجه شد."); }
        } while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    private async Task ProcessRemindersAsync(CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var sms = scope.ServiceProvider.GetRequiredService<IFarazSmsService>();
        var localNow = _timeProvider.GetLocalNow();
        var today = DateOnly.FromDateTime(localNow.DateTime);
        var utcNow = _timeProvider.GetUtcNow().UtcDateTime;

        var settings = await context.TenantSmsSettings.IgnoreQueryFilters().AsNoTracking()
            .Where(x => !x.IsDeleted && x.InstallmentReminderEnabled &&
                (x.InstallmentReminderDayBeforeEnabled || x.InstallmentReminderDueDayEnabled) &&
                x.ProtectedApiKey != null && x.ProtectedApiKey != "" &&
                x.InstallmentReminderMobile != null && x.InstallmentReminderPatternCode != null && x.InstallmentReminderPatternCode != "")
            .ToListAsync(cancellationToken);

        foreach (var setting in settings)
        {
            var installments = await context.BankFinancingInstallments.IgnoreQueryFilters().AsNoTracking()
                .Where(x => x.TenantId == setting.TenantId && !x.IsDeleted &&
                    x.BankFinancing.TenantId == setting.TenantId && !x.BankFinancing.IsDeleted && !x.BankFinancing.IsClosed &&
                    ((setting.InstallmentReminderDayBeforeEnabled &&
                      (x.DueDate == today.AddDays(1) ||
                       (x.DueDate == today && context.BankFinancingInstallmentSmsReminderDispatches
                           .IgnoreQueryFilters().Any(d => d.TenantId == setting.TenantId &&
                               d.InstallmentId == x.Id && d.DueDate == x.DueDate &&
                               d.Kind == InstallmentSmsReminderKind.DayBefore &&
                               d.Status != InstallmentSmsReminderStatus.Accepted && !d.IsDeleted)))) ||
                     (setting.InstallmentReminderDueDayEnabled && x.DueDate == today)))
                .Select(x => new ReminderInstallment(
                    x.Id, x.TenantId, x.BankFinancing.Title, x.InstallmentNumber, x.DueDate, x.Amount + x.LateFeeAmount,
                    x.PaymentAllocations.Where(a => a.TenantId == setting.TenantId && !a.IsDeleted &&
                        !a.BankFinancingPayment.IsDeleted && a.BankFinancingPayment.TenantId == setting.TenantId &&
                        a.BankFinancingPayment.Status == BankFinancingPaymentStatus.Settled)
                        .Select(a => (decimal?)a.Amount).Sum() ?? 0m))
                .ToListAsync(cancellationToken);

            foreach (var installment in installments)
            {
                var remaining = Math.Max(0m, installment.Amount - installment.PaidAmount);
                if (remaining <= 0m) continue;

                if (setting.InstallmentReminderDayBeforeEnabled && installment.DueDate == today.AddDays(1))
                    await SendOnceAsync(context, sms, setting, installment, remaining,
                        InstallmentSmsReminderKind.DayBefore, "یک روز مانده به سررسید", utcNow, cancellationToken);

                // اگر ارسال روز قبل ناموفق مانده باشد، در روز سررسید نیز فقط همان ارسال ناموفق را پیگیری می‌کنیم.
                if (setting.InstallmentReminderDayBeforeEnabled && installment.DueDate == today)
                {
                    var hasPendingDayBeforeDispatch = await context.BankFinancingInstallmentSmsReminderDispatches
                        .IgnoreQueryFilters().AnyAsync(d => d.TenantId == installment.TenantId &&
                            d.InstallmentId == installment.Id && d.DueDate == installment.DueDate &&
                            d.Kind == InstallmentSmsReminderKind.DayBefore &&
                            d.Status != InstallmentSmsReminderStatus.Accepted && !d.IsDeleted,
                            cancellationToken);
                    if (hasPendingDayBeforeDispatch)
                        await SendOnceAsync(context, sms, setting, installment, remaining,
                            InstallmentSmsReminderKind.DayBefore, "پیگیری یادآوری روز قبل", utcNow, cancellationToken);
                }

                if (setting.InstallmentReminderDueDayEnabled && installment.DueDate == today)
                    await SendOnceAsync(context, sms, setting, installment, remaining,
                        InstallmentSmsReminderKind.DueDay, "امروز", utcNow, cancellationToken);
            }
        }
    }

    private async Task SendOnceAsync(ApplicationDbContext context, IFarazSmsService sms,
        TenantSmsSetting setting, ReminderInstallment installment, decimal remaining,
        InstallmentSmsReminderKind kind, string label, DateTime utcNow, CancellationToken cancellationToken)
    {
        var dispatch = await context.BankFinancingInstallmentSmsReminderDispatches.IgnoreQueryFilters()
            .FirstOrDefaultAsync(x => x.TenantId == installment.TenantId &&
                x.InstallmentId == installment.Id && x.DueDate == installment.DueDate && x.Kind == kind,
                cancellationToken);

        if (dispatch is null)
        {
            dispatch = new BankFinancingInstallmentSmsReminderDispatch
            {
                TenantId = installment.TenantId,
                InstallmentId = installment.Id,
                DueDate = installment.DueDate,
                Kind = kind,
                Status = InstallmentSmsReminderStatus.Pending,
                CreatedAt = utcNow,
                CreatedBy = "system"
            };
            context.BankFinancingInstallmentSmsReminderDispatches.Add(dispatch);
            try { await context.SaveChangesAsync(cancellationToken); }
            catch (DbUpdateException)
            {
                context.ChangeTracker.Clear();
                return;
            }
        }
        // در این نقطه رکورد یا از قبل وجود داشته یا در بالا ساخته و ذخیره شده است.
        // این بررسی صریح، قرارداد غیر null بودن رکورد را برای ادامه متد تضمین می‌کند.
        var activeDispatch = dispatch
            ?? throw new InvalidOperationException("رکورد پیگیری ارسال یادآور قسط ایجاد نشد.");

        var recipientChanged = !string.Equals(activeDispatch.RecipientMobile,
            setting.InstallmentReminderMobile, StringComparison.Ordinal);
        if (activeDispatch.Status == InstallmentSmsReminderStatus.Accepted && !recipientChanged)
            return;
        if (!recipientChanged && (activeDispatch.AttemptCount >= 3 ||
                 (activeDispatch.Status == InstallmentSmsReminderStatus.Pending && activeDispatch.LastAttemptAtUtc > utcNow.AddMinutes(-10)) ||
                 (activeDispatch.NextAttemptAtUtc.HasValue && activeDispatch.NextAttemptAtUtc > utcNow)))
            return;
        if (recipientChanged)
        {
            activeDispatch.AttemptCount = 0;
            activeDispatch.NextAttemptAtUtc = null;
        }

        var localNow = _timeProvider.GetLocalNow();
        utcNow = _timeProvider.GetUtcNow().UtcDateTime;
        var targetTime = DateOnly.FromDateTime(localNow.DateTime).ToDateTime(setting.InstallmentReminderTime);
        var scheduledFor = targetTime > localNow.DateTime.AddMinutes(5) ? targetTime : (DateTime?)null;

        activeDispatch.Status = InstallmentSmsReminderStatus.Pending;
        activeDispatch.RecipientMobile = setting.InstallmentReminderMobile;
        activeDispatch.AttemptCount++;
        activeDispatch.LastAttemptAtUtc = utcNow;
        activeDispatch.NextAttemptAtUtc = null;
        await context.SaveChangesAsync(cancellationToken);

        var result = await sms.SendInstallmentReminderAsync(installment.TenantId,
            setting.InstallmentReminderMobile!, installment.FinancingTitle, installment.InstallmentNumber,
            remaining, installment.DueDate, label, scheduledFor, cancellationToken);

        activeDispatch.Status = result.IsAccepted ? InstallmentSmsReminderStatus.Accepted : InstallmentSmsReminderStatus.Failed;
        activeDispatch.ProviderRequestId = result.RequestId;
        activeDispatch.ScheduledAtLocal = scheduledFor;
        activeDispatch.LastError = result.IsAccepted ? null : result.Message;
        activeDispatch.NextAttemptAtUtc = result.IsAccepted || activeDispatch.AttemptCount >= 3 ? null : utcNow.AddHours(1);
        await context.SaveChangesAsync(cancellationToken);
    }

    private sealed record ReminderInstallment(int Id, int TenantId, string FinancingTitle,
        int InstallmentNumber, DateOnly DueDate, decimal Amount, decimal PaidAmount);
}
