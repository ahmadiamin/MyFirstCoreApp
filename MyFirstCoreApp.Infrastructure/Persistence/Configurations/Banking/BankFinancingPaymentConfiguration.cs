using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using MyFirstCoreApp.Domain.Entities.Banking;

namespace MyFirstCoreApp.Infrastructure.Persistence.Configurations.Banking;

public class BankFinancingPaymentConfiguration : IEntityTypeConfiguration<BankFinancingPayment>
{
    public void Configure(EntityTypeBuilder<BankFinancingPayment> builder)
    {
        builder.ToTable("BankFinancingPayments");
        builder.HasKey(x => x.Id);

        builder.Property(x => x.Amount).HasPrecision(18, 0);
        builder.Property(x => x.BankFee).HasPrecision(18, 0);
        builder.Property(x => x.Reference).HasMaxLength(200);
        builder.Property(x => x.Description).HasMaxLength(2000);

        builder.HasOne(x => x.BankFinancing)
            .WithMany()
            .HasForeignKey(x => x.BankFinancingId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(x => x.BankAccount)
            .WithMany()
            .HasForeignKey(x => x.BankAccountId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(x => x.Cheque)
            .WithMany()
            .HasForeignKey(x => x.ChequeId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(x => x.Transaction)
            .WithMany()
            .HasForeignKey(x => x.TransactionId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(x => new { x.TenantId, x.BankFinancingId, x.Date });
        builder.HasIndex(x => x.BankAccountId);
        builder.HasIndex(x => x.ChequeId);
        builder.HasIndex(x => x.TransactionId);
    }
}
