using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using MyFirstCoreApp.Domain.Entities.Banking;

namespace MyFirstCoreApp.Infrastructure.Persistence.Configurations.Banking;

public sealed class BankAccountTransferConfiguration : IEntityTypeConfiguration<BankAccountTransfer>
{
    public void Configure(EntityTypeBuilder<BankAccountTransfer> builder)
    {
        builder.ToTable("BankAccountTransfers");
        builder.HasKey(x => x.Id);

        builder.Property(x => x.Amount).HasPrecision(18, 0);
        builder.Property(x => x.BankFee).HasPrecision(18, 0);
        builder.Property(x => x.Reference).HasMaxLength(200);
        builder.Property(x => x.Description).HasMaxLength(2000);

        builder.HasOne(x => x.FromBankAccount).WithMany()
            .HasForeignKey(x => x.FromBankAccountId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(x => x.ToBankAccount).WithMany()
            .HasForeignKey(x => x.ToBankAccountId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(x => x.Transaction).WithMany()
            .HasForeignKey(x => x.TransactionId).OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(x => new { x.TenantId, x.Number })
            .IsUnique().HasFilter("[IsDeleted] = 0");
        builder.HasIndex(x => new { x.TenantId, x.Date });
        builder.HasQueryFilter(x => !x.IsDeleted);
    }
}
