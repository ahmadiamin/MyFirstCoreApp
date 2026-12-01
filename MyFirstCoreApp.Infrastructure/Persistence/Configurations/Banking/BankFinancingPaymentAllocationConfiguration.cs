using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using MyFirstCoreApp.Domain.Entities.Banking;

namespace MyFirstCoreApp.Infrastructure.Persistence.Configurations.Banking;

public class BankFinancingPaymentAllocationConfiguration : IEntityTypeConfiguration<BankFinancingPaymentAllocation>
{
    public void Configure(EntityTypeBuilder<BankFinancingPaymentAllocation> builder)
    {
        builder.ToTable("BankFinancingPaymentAllocations");
        builder.HasKey(x => x.Id);

        builder.Property(x => x.Amount).HasPrecision(18, 0);
        builder.Property(x => x.PrincipalAmount).HasPrecision(18, 0);
        builder.Property(x => x.InterestAmount).HasPrecision(18, 0);
        builder.Property(x => x.LateFeeAmount).HasPrecision(18, 0);
        builder.Property(x => x.Description).HasMaxLength(1000);

        builder.HasOne(x => x.Installment)
            .WithMany(x => x.PaymentAllocations)
            .HasForeignKey(x => x.BankFinancingInstallmentId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(x => x.BankFinancingPayment)
            .WithMany(x => x.Allocations)
            .HasForeignKey(x => x.BankFinancingPaymentId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(x => new { x.TenantId, x.BankFinancingPaymentId });
        builder.HasIndex(x => new { x.TenantId, x.BankFinancingInstallmentId });
    }
}
