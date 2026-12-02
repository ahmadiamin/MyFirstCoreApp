using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using MyFirstCoreApp.Domain.Entities.Banking;

namespace MyFirstCoreApp.Infrastructure.Persistence.Configurations.Banking;

public sealed class BankFinancingInstallmentSmsReminderDispatchConfiguration
    : IEntityTypeConfiguration<BankFinancingInstallmentSmsReminderDispatch>
{
    public void Configure(EntityTypeBuilder<BankFinancingInstallmentSmsReminderDispatch> builder)
    {
        builder.ToTable("BankFinancingInstallmentSmsReminderDispatches");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.RecipientMobile).HasMaxLength(30);
        builder.Property(x => x.ProviderRequestId).HasMaxLength(100);
        builder.Property(x => x.LastError).HasMaxLength(2000);
        builder.HasIndex(x => new { x.TenantId, x.InstallmentId, x.DueDate, x.Kind }).IsUnique();
        builder.HasIndex(x => new { x.Status, x.NextAttemptAtUtc });
    }
}
