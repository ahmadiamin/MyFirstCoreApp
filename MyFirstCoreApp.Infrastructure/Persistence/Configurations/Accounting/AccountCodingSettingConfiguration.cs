using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using MyFirstCoreApp.Domain.Entities.Accounting;

namespace MyFirstCoreApp.Infrastructure.Persistence.Configurations.Accounting;

public sealed class AccountCodingSettingConfiguration : IEntityTypeConfiguration<AccountCodingSetting>
{
    public void Configure(EntityTypeBuilder<AccountCodingSetting> builder)
    {
        builder.ToTable("AccountCodingSettings");
        builder.HasKey(x => x.Id);

        builder.HasIndex(x => x.TenantId).IsUnique();

        builder.HasOne<MyFirstCoreApp.Domain.Entities.Tenancy.Tenant>()
            .WithMany()
            .HasForeignKey(x => x.TenantId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasMany(x => x.Levels)
            .WithOne(x => x.AccountCodingSetting)
            .HasForeignKey(x => x.AccountCodingSettingId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
