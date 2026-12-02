using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using MyFirstCoreApp.Domain.Entities.Banking;

namespace MyFirstCoreApp.Infrastructure.Persistence.Configurations.Banking;

public class BankFinancingInstallmentConfiguration : IEntityTypeConfiguration<BankFinancingInstallment>
{
    public void Configure(EntityTypeBuilder<BankFinancingInstallment> builder)
    {
        builder.ToTable("BankFinancingInstallments");
        builder.HasKey(x => x.Id);

        builder.Property(x => x.Amount).HasPrecision(18, 0);
        builder.Property(x => x.PrincipalAmount).HasPrecision(18, 0);
        builder.Property(x => x.InterestAmount).HasPrecision(18, 0);
        builder.Property(x => x.LateFeeAmount).HasPrecision(18, 0);
        builder.Property(x => x.Notes).HasMaxLength(2000);

        builder.HasOne(x => x.BankFinancing)
            .WithMany(x => x.Installments)
            .HasForeignKey(x => x.BankFinancingId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(x => new { x.TenantId, x.BankFinancingId, x.InstallmentNumber })
            .IsUnique();

        builder.HasIndex(x => new { x.TenantId, x.DueDate });
    }
}
