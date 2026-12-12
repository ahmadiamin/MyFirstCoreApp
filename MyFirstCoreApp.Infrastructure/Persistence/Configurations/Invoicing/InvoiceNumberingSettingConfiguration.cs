using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using MyFirstCoreApp.Domain.Entities.Invoicing;

namespace MyFirstCoreApp.Infrastructure.Persistence.Configurations.Invoicing;

public class InvoiceNumberingSettingConfiguration : IEntityTypeConfiguration<InvoiceNumberingSetting>
{
    public void Configure(EntityTypeBuilder<InvoiceNumberingSetting> builder)
    {
        builder.ToTable("InvoiceNumberingSettings");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Prefix).HasMaxLength(50).IsRequired();
        builder.Property(x => x.Suffix).HasMaxLength(50).IsRequired();
        builder.Property(x => x.PaddingLength).HasDefaultValue(5);
        builder.Property(x => x.StartNumber).HasDefaultValue(1);
        builder.HasOne(x => x.FiscalYear)
            .WithMany()
            .HasForeignKey(x => x.FiscalYearId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(x => new { x.TenantId, x.FiscalYearId, x.InvoiceType })
            .IsUnique()
            .HasFilter("[IsDeleted] = 0");
    }
}