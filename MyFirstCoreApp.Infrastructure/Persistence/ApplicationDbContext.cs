using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using MyFirstCoreApp.Application.Common.Interfaces;
using MyFirstCoreApp.Domain.Common;
using MyFirstCoreApp.Domain.Entities.Accounting;
using MyFirstCoreApp.Domain.Entities.Attachments;
using MyFirstCoreApp.Domain.Entities.Banking;
using MyFirstCoreApp.Domain.Entities.Contacts;
using MyFirstCoreApp.Domain.Entities.Dashboard;
using MyFirstCoreApp.Domain.Entities.Identity;
using MyFirstCoreApp.Domain.Entities.Inventory;
using MyFirstCoreApp.Domain.Entities.Invoicing;
using MyFirstCoreApp.Domain.Entities.Projects;
using MyFirstCoreApp.Domain.Entities.Tenancy;
using System.Reflection;

namespace MyFirstCoreApp.Infrastructure.Persistence
{
    public class ApplicationDbContext : IdentityDbContext<ApplicationUser>
    {
        private readonly ICurrentTenant _currentTenant;

        public ApplicationDbContext(
            DbContextOptions<ApplicationDbContext> options,
            ICurrentTenant currentTenant)
            : base(options)
        {
            _currentTenant = currentTenant;
        }

        /// <summary>
        /// شرکت فعال. Query Filterها این پراپرتی را در هر کوئری می‌خوانند.
        /// اگر null باشد (شرکت انتخاب نشده)، هیچ رکورد شرکت‌داری برگردانده نمی‌شود.
        /// </summary>
        public int? CurrentTenantId => _currentTenant.TenantId;

        // Tenancy
        public DbSet<Tenant> Tenants { get; set; }
        public DbSet<DashboardWidgetDefinition> DashboardWidgetDefinitions { get; set; }
        public DbSet<TenantDashboardWidget> TenantDashboardWidgets { get; set; }
        public DbSet<UserTenant> UserTenants { get; set; }
        public DbSet<TenantSmsSetting> TenantSmsSettings { get; set; }
        public DbSet<TenantPaymentSetting> TenantPaymentSettings { get; set; }
        public DbSet<SystemSmsSetting> SystemSmsSettings { get; set; }
        public DbSet<TenantRole> TenantRoles { get; set; }
        public DbSet<TenantRolePermission> TenantRolePermissions { get; set; }
        public DbSet<UserTenantRole> UserTenantRoles { get; set; }

        //Attachment
        public DbSet<Attachment> Attachments { get; set; }

        // Accounting
        public DbSet<AccountCategory> AccountCategories { get; set; }
        public DbSet<Account> Accounts { get; set; }
        public DbSet<SystemAccountMapping> SystemAccountMappings { get; set; }
        public DbSet<AccountCodingSetting> AccountCodingSettings { get; set; }
        public DbSet<AccountCodingLevel> AccountCodingLevels { get; set; }
        public DbSet<AuxiliaryDimension> AuxiliaryDimensions { get; set; }
        public DbSet<AuxiliaryDimensionValue> AuxiliaryDimensionValues { get; set; }
        public DbSet<TransactionLineAuxiliary> TransactionLineAuxiliaries { get; set; }
        public DbSet<TransactionGroup> TransactionGroups { get; set; }
        public DbSet<FiscalYear> FiscalYears { get; set; }

        // Transactions
        public DbSet<Transaction> Transactions { get; set; }
        public DbSet<TransactionLine> TransactionLines { get; set; }

        // Contacts
        public DbSet<Contact> Contacts { get; set; }
        public DbSet<ContactPerson> ContactPersons { get; set; }
        public DbSet<ContactPersonNumber> ContactPersonNumbers { get; set; }
        public DbSet<CustomerPortalShare> CustomerPortalShares { get; set; }

        // Projects
        public DbSet<Project> Projects { get; set; }
        public DbSet<ProjectMember> ProjectMembers { get; set; }
        public DbSet<ProjectStage> ProjectStages { get; set; }
        public DbSet<ProjectStageHistory> ProjectStageHistories { get; set; }
        public DbSet<ProjectStageReport> ProjectStageReports { get; set; }
        public DbSet<ProjectStatusHistory> ProjectStatusHistories { get; set; }
        public DbSet<ProjectExpense> ProjectExpenses { get; set; }
        public DbSet<ProjectExpensePayment> ProjectExpensePayments { get; set; }

        // Inventory
        public DbSet<Unit> Units { get; set; }
        public DbSet<ProductCategory> ProductCategories { get; set; }
        public DbSet<Product> Products { get; set; }
        public DbSet<ProductImage> ProductImages { get; set; }
        public DbSet<ProductAttribute> ProductAttributes { get; set; }
        public DbSet<CompanyAsset> CompanyAssets { get; set; }
        public DbSet<CompanyAssetAssignment> CompanyAssetAssignments { get; set; }
        
        public DbSet<Warehouse> Warehouses { get; set; }
        public DbSet<StockMovement> StockMovements { get; set; }
        public DbSet<StockMovementItem> StockMovementItems { get; set; }

        // Invoicing
        public DbSet<Invoice> Invoices { get; set; }
        public DbSet<InvoiceNumberingSetting> InvoiceNumberingSettings { get; set; }
        public DbSet<InvoiceItem> InvoiceItems { get; set; }
        public DbSet<InvoiceHistory> InvoiceHistories { get; set; }
        public DbSet<InvoicePrintSetting> InvoicePrintSettings { get; set; }
        public DbSet<InvoicePoem> InvoicePoems { get; set; }
        public DbSet<InvoiceBehaviorSetting> InvoiceBehaviorSettings { get; set; }
        public DbSet<InvoiceCreditAllocation> InvoiceCreditAllocations { get; set; }

        // Banking
        public DbSet<Cheque> Cheques { get; set; }
        public DbSet<ChequeSmsReminderDispatch> ChequeSmsReminderDispatches { get; set; }
        public DbSet<BankFinancingInstallmentSmsReminderDispatch> BankFinancingInstallmentSmsReminderDispatches { get; set; }
        public DbSet<ChequeHistory> ChequeHistories { get; set; }
        public DbSet<Payment> Payments { get; set; }
        public DbSet<BankAccountTransfer> BankAccountTransfers { get; set; }
        public DbSet<PaymentAllocation> PaymentAllocations { get; set; }
        public DbSet<PaymentHistory> PaymentHistories { get; set; }
        public DbSet<BankFinancing> BankFinancings { get; set; }
        public DbSet<BankFinancingInstallment> BankFinancingInstallments { get; set; }
        public DbSet<BankFinancingPayment> BankFinancingPayments { get; set; }
        public DbSet<BankFinancingPaymentAllocation> BankFinancingPaymentAllocations { get; set; }

        // Identity (از قبلی‌ها)
        public DbSet<Permission> Permissions { get; set; }
        public DbSet<RolePermission> RolePermissions { get; set; }
        public DbSet<Menu> Menus { get; set; }
        public DbSet<UserProfileImage> UserProfileImages { get; set; }
        public DbSet<PasswordResetOtp> PasswordResetOtps { get; set; }

        /// <summary>
        /// دسترسی به رکوردهای حذف‌شده‌ی نرم، فقط برای شرکت فعال.
        /// به‌جای IgnoreQueryFilters() خام استفاده شود، چون IgnoreQueryFilters
        /// فیلتر شرکت را هم برمی‌دارد و داده‌ی شرکت‌های دیگر را نشان می‌دهد.
        /// </summary>
        public IQueryable<TEntity> SetIncludingDeleted<TEntity>() where TEntity : TenantEntity
            => Set<TEntity>()
                .IgnoreQueryFilters()
                .Where(e => e.TenantId == CurrentTenantId);

        protected override void OnModelCreating(ModelBuilder builder)
        {
            base.OnModelCreating(builder);
            builder.ApplyConfigurationsFromAssembly(typeof(ApplicationDbContext).Assembly);

            builder.Entity<Tenant>().Property(x => x.RegistrationNumber).HasMaxLength(30);
            builder.Entity<Tenant>().Property(x => x.PostalCode).HasMaxLength(20);

            // سه نقش مستقل برای فایل‌های هویتی شرکت؛ حذف فایل پیوست نباید شرکت را حذف کند.
            builder.Entity<Tenant>()
                .HasOne<Attachment>()
                .WithMany()
                .HasForeignKey(x => x.LogoAttachmentId)
                .OnDelete(DeleteBehavior.Restrict);

            builder.Entity<Tenant>()
                .HasOne<Attachment>()
                .WithMany()
                .HasForeignKey(x => x.StampAttachmentId)
                .OnDelete(DeleteBehavior.Restrict);

            builder.Entity<Tenant>()
                .HasOne<Attachment>()
                .WithMany()
                .HasForeignKey(x => x.SignatureAttachmentId)
                .OnDelete(DeleteBehavior.Restrict);

            builder.Entity<RolePermission>()
                .HasKey(x => new
                {
                    x.RoleId,
                    x.PermissionId
                });

            builder.Entity<RolePermission>()
                .HasOne(x => x.Role)
                .WithMany()
                .HasForeignKey(x => x.RoleId)
                .OnDelete(DeleteBehavior.Cascade);

            builder.Entity<RolePermission>()
                .HasOne(x => x.Permission)
                .WithMany(x => x.RolePermissions)
                .HasForeignKey(x => x.PermissionId)
                .OnDelete(DeleteBehavior.Cascade);

            builder.Entity<Permission>()
                .HasIndex(x => x.Name)
                .IsUnique();

            builder.Entity<DashboardWidgetDefinition>().Property(x => x.Key).HasMaxLength(100).IsRequired();
            builder.Entity<DashboardWidgetDefinition>().Property(x => x.Title).HasMaxLength(200).IsRequired();
            builder.Entity<DashboardWidgetDefinition>().Property(x => x.Icon).HasMaxLength(100).IsRequired();
            builder.Entity<DashboardWidgetDefinition>().Property(x => x.OutputType).HasMaxLength(30).IsRequired();
            builder.Entity<DashboardWidgetDefinition>().Property(x => x.DefaultSize).HasMaxLength(10).IsRequired();
            builder.Entity<DashboardWidgetDefinition>().Property(x => x.RequiredPermission).HasMaxLength(100);
            builder.Entity<DashboardWidgetDefinition>().HasIndex(x => x.Key).IsUnique();
            builder.Entity<TenantDashboardWidget>().Property(x => x.TitleOverride).HasMaxLength(200);
            builder.Entity<TenantDashboardWidget>().Property(x => x.IconOverride).HasMaxLength(100);
            builder.Entity<TenantDashboardWidget>().Property(x => x.OutputTypeOverride).HasMaxLength(30);
            builder.Entity<TenantDashboardWidget>().Property(x => x.Size).HasMaxLength(10).IsRequired();
            builder.Entity<TenantDashboardWidget>()
                .HasOne(x => x.WidgetDefinition).WithMany(x => x.TenantWidgets)
                .HasForeignKey(x => x.WidgetDefinitionId).OnDelete(DeleteBehavior.Restrict);
            builder.Entity<TenantDashboardWidget>()
                .HasIndex(x => new { x.TenantId, x.WidgetDefinitionId }).IsUnique();
            builder.Entity<TenantDashboardWidget>()
                .HasIndex(x => new { x.TenantId, x.SortOrder });

            builder.Entity<Menu>()
                .HasOne(x => x.Parent)
                .WithMany(x => x.Children)
                .HasForeignKey(x => x.ParentId)
                .OnDelete(DeleteBehavior.Restrict);

            builder.Entity<Menu>()
                .HasIndex(x => x.SortOrder);

            builder.Entity<UserProfileImage>()
                .HasOne(x => x.User)
                .WithMany(x => x.ProfileImages)
                .HasForeignKey(x => x.UserId)
                .OnDelete(DeleteBehavior.Cascade);

            builder.Entity<UserProfileImage>()
                .HasIndex(x => new { x.UserId, x.IsPrimary })
                .HasFilter("[IsPrimary] = 1")
                .IsUnique();

            // باید آخرین کار باشد تا روی همه‌ی کانفیگ‌ها غلبه کند
            ApplyGlobalQueryFilters(builder);
        }

        // ---------------------------------------------------------------
        // Global Query Filters
        // ---------------------------------------------------------------

        private void ApplyGlobalQueryFilters(ModelBuilder builder)
        {
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;

            var tenantFilter = typeof(ApplicationDbContext)
                .GetMethod(nameof(ApplyTenantFilter), flags)!;
            var softDeleteFilter = typeof(ApplicationDbContext)
                .GetMethod(nameof(ApplySoftDeleteFilter), flags)!;

            foreach (var entityType in builder.Model.GetEntityTypes().ToList())
            {
                // فیلتر فقط روی ریشه‌ی سلسله‌مراتب تعریف می‌شود
                if (entityType.BaseType != null || entityType.IsOwned())
                    continue;

                var clrType = entityType.ClrType;

                if (typeof(TenantEntity).IsAssignableFrom(clrType))
                {
                    tenantFilter.MakeGenericMethod(clrType).Invoke(this, new object[] { builder });
                }
                else if (typeof(BaseEntity).IsAssignableFrom(clrType))
                {
                    softDeleteFilter.MakeGenericMethod(clrType).Invoke(this, new object[] { builder });
                }
            }
        }

        // این‌ها باید داخل خود DbContext باشند تا EF بتواند CurrentTenantId را
        // برای هر نمونه‌ی Context جداگانه (و نه فقط اولین نمونه) ارزیابی کند.
        // (با reflection صدا زده می‌شوند، پس "unused" نیستند.)

        private void ApplyTenantFilter<TEntity>(ModelBuilder builder) where TEntity : TenantEntity
        {
            builder.Entity<TEntity>()
                .HasQueryFilter(e => !e.IsDeleted && e.TenantId == CurrentTenantId);
        }

        private void ApplySoftDeleteFilter<TEntity>(ModelBuilder builder) where TEntity : BaseEntity
        {
            builder.Entity<TEntity>()
                .HasQueryFilter(e => !e.IsDeleted);
        }
    }
}
