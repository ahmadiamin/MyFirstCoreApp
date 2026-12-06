using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using MyFirstCoreApp.Domain.Entities.Tenancy;

namespace MyFirstCoreApp.Infrastructure.Persistence.Configurations.Tenancy;

public sealed class TenantPaymentSettingConfiguration : IEntityTypeConfiguration<TenantPaymentSetting>
{
    public void Configure(EntityTypeBuilder<TenantPaymentSetting> builder)
    {
        builder.ToTable("TenantPaymentSettings");
        builder.HasKey(x => x.Id);

        builder.Property(x => x.DefaultOutgoingPaymentMethod).HasConversion<int>();

        builder.HasIndex(x => x.TenantId).IsUnique();

        builder.HasOne(x => x.Tenant)
            .WithMany()
            .HasForeignKey(x => x.TenantId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<MyFirstCoreApp.Domain.Entities.Accounting.Account>()
            .WithMany()
            .HasForeignKey(x => x.CashFeeExpenseAccountId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<MyFirstCoreApp.Domain.Entities.Accounting.Account>()
            .WithMany()
            .HasForeignKey(x => x.BankTransferFeeExpenseAccountId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<MyFirstCoreApp.Domain.Entities.Accounting.Account>()
            .WithMany()
            .HasForeignKey(x => x.CardFeeExpenseAccountId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<MyFirstCoreApp.Domain.Entities.Accounting.Account>()
            .WithMany()
            .HasForeignKey(x => x.PosFeeExpenseAccountId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<MyFirstCoreApp.Domain.Entities.Accounting.Account>()
            .WithMany()
            .HasForeignKey(x => x.InternetFeeExpenseAccountId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<MyFirstCoreApp.Domain.Entities.Accounting.Account>()
            .WithMany()
            .HasForeignKey(x => x.OtherFeeExpenseAccountId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
