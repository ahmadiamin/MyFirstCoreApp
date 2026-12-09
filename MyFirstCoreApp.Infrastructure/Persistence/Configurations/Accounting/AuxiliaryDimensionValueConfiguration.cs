using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using MyFirstCoreApp.Domain.Entities.Accounting;

namespace MyFirstCoreApp.Infrastructure.Persistence.Configurations.Accounting;

public sealed class AuxiliaryDimensionValueConfiguration : IEntityTypeConfiguration<AuxiliaryDimensionValue>
{
    public void Configure(EntityTypeBuilder<AuxiliaryDimensionValue> builder)
    {
        builder.ToTable("AuxiliaryDimensionValues");
        builder.HasKey(x => x.Id);

        builder.Property(x => x.Code).IsRequired().HasMaxLength(50);
        builder.Property(x => x.Name).IsRequired().HasMaxLength(200);
        builder.Property(x => x.ReferenceType).HasMaxLength(50);
        builder.HasIndex(x => new { x.TenantId, x.AuxiliaryDimensionId, x.Code }).IsUnique().HasFilter("[IsDeleted] = 0");

        builder.HasOne(x => x.AuxiliaryDimension)
            .WithMany(x => x.Values)
            .HasForeignKey(x => x.AuxiliaryDimensionId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<MyFirstCoreApp.Domain.Entities.Tenancy.Tenant>()
            .WithMany()
            .HasForeignKey(x => x.TenantId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
