using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using MyFirstCoreApp.Domain.Entities.Accounting;

namespace MyFirstCoreApp.Infrastructure.Persistence.Configurations.Accounting;

public sealed class AccountCodingLevelConfiguration : IEntityTypeConfiguration<AccountCodingLevel>
{
    public void Configure(EntityTypeBuilder<AccountCodingLevel> builder)
    {
        builder.ToTable("AccountCodingLevels");
        builder.HasKey(x => x.Id);

        builder.Property(x => x.Title).IsRequired().HasMaxLength(100);
        builder.HasIndex(x => new { x.TenantId, x.LevelNumber }).IsUnique().HasFilter("[IsDeleted] = 0");

        builder.HasOne(x => x.AccountCodingSetting)
            .WithMany(x => x.Levels)
            .HasForeignKey(x => x.AccountCodingSettingId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne<MyFirstCoreApp.Domain.Entities.Tenancy.Tenant>()
            .WithMany()
            .HasForeignKey(x => x.TenantId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
