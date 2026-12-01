using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using MyFirstCoreApp.Domain.Entities.Banking;

namespace MyFirstCoreApp.Infrastructure.Persistence.Configurations.Banking;

public class BankFinancingConfiguration : IEntityTypeConfiguration<BankFinancing>
{
    public void Configure(EntityTypeBuilder<BankFinancing> builder)
    {
        builder.ToTable("BankFinancings");
        builder.HasKey(x => x.Id);

        builder.Property(x => x.Title).IsRequired().HasMaxLength(200);
        builder.Property(x => x.ContractNumber).HasMaxLength(100);
        builder.Property(x => x.OriginalPrincipalAmount).HasPrecision(18, 0);
        builder.Property(x => x.Description).HasMaxLength(2000);

        builder.HasOne(x => x.BankContact)
            .WithMany()
            .HasForeignKey(x => x.BankContactId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(x => x.DisbursementAccount)
            .WithMany()
            .HasForeignKey(x => x.DisbursementAccountId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(x => x.LiabilityAccount)
            .WithMany()
            .HasForeignKey(x => x.LiabilityAccountId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(x => x.InterestExpenseAccount)
            .WithMany()
            .HasForeignKey(x => x.InterestExpenseAccountId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(x => x.LateFeeExpenseAccount)
            .WithMany()
            .HasForeignKey(x => x.LateFeeExpenseAccountId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(x => x.DisbursementTransaction)
            .WithMany()
            .HasForeignKey(x => x.DisbursementTransactionId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasMany(x => x.Installments)
            .WithOne(x => x.BankFinancing)
            .HasForeignKey(x => x.BankFinancingId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(x => new { x.TenantId, x.ContractNumber });
        builder.HasIndex(x => new { x.TenantId, x.ContractDate });
    }
}
