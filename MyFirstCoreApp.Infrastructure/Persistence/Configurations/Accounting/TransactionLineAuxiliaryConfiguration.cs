using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using MyFirstCoreApp.Domain.Entities.Accounting;

namespace MyFirstCoreApp.Infrastructure.Persistence.Configurations.Accounting;

public sealed class TransactionLineAuxiliaryConfiguration : IEntityTypeConfiguration<TransactionLineAuxiliary>
{
    public void Configure(EntityTypeBuilder<TransactionLineAuxiliary> builder)
    {
        builder.ToTable("TransactionLineAuxiliaries");
        builder.HasKey(x => x.Id);

        builder.HasIndex(x => new { x.TenantId, x.TransactionLineId, x.AuxiliaryDimensionId }).IsUnique();

        builder.HasOne(x => x.TransactionLine)
            .WithMany(x => x.AuxiliaryDetails)
            .HasForeignKey(x => x.TransactionLineId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne(x => x.AuxiliaryDimension)
            .WithMany()
            .HasForeignKey(x => x.AuxiliaryDimensionId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(x => x.AuxiliaryDimensionValue)
            .WithMany()
            .HasForeignKey(x => x.AuxiliaryDimensionValueId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<MyFirstCoreApp.Domain.Entities.Tenancy.Tenant>()
            .WithMany()
            .HasForeignKey(x => x.TenantId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
