using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using MyFirstCoreApp.Domain.Entities.Tenancy;

namespace MyFirstCoreApp.Infrastructure.Persistence.Configurations.Tenancy;

public sealed class TenantSmsSettingConfiguration : IEntityTypeConfiguration<TenantSmsSetting>
{
    public void Configure(EntityTypeBuilder<TenantSmsSetting> builder)
    {
        builder.ToTable("TenantSmsSettings");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.ProtectedApiKey).HasMaxLength(2000);
        builder.Property(x => x.LineNumber).HasMaxLength(50).IsRequired();
        builder.Property(x => x.PortalLinkPatternCode).HasMaxLength(50);
        builder.Property(x => x.ChequeReminderTime).HasDefaultValue(new TimeOnly(9, 0));
        builder.Property(x => x.ChequeReminderMobile).HasMaxLength(30);
        builder.HasIndex(x => x.TenantId).IsUnique();
        builder.Property(x => x.ChequeReminderPatternCode).HasMaxLength(100);
        builder.Property(x => x.InstallmentReminderTime).HasDefaultValue(new TimeOnly(9, 0));
        builder.Property(x => x.InstallmentReminderMobile).HasMaxLength(30);
        builder.Property(x => x.InstallmentReminderPatternCode).HasMaxLength(100);

        builder.HasOne(x => x.Tenant)
            .WithMany()
            .HasForeignKey(x => x.TenantId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
