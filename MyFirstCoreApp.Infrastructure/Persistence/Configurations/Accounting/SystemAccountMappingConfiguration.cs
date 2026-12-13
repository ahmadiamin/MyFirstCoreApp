using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using MyFirstCoreApp.Domain.Entities.Accounting;

namespace MyFirstCoreApp.Infrastructure.Persistence.Configurations.Accounting;

public sealed class SystemAccountMappingConfiguration : IEntityTypeConfiguration<SystemAccountMapping>
{
    public void Configure(EntityTypeBuilder<SystemAccountMapping> builder)
    {
        builder.ToTable("SystemAccountMappings");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Key).HasConversion<int>();
        builder.HasIndex(x => new { x.TenantId, x.Key }).IsUnique().HasFilter("[IsDeleted] = 0");
        builder.HasIndex(x => new { x.TenantId, x.AccountId }).IsUnique().HasFilter("[IsDeleted] = 0");

        builder.HasOne(x => x.Account)
            .WithMany()
            .HasForeignKey(x => x.AccountId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<MyFirstCoreApp.Domain.Entities.Tenancy.Tenant>()
            .WithMany()
            .HasForeignKey(x => x.TenantId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
