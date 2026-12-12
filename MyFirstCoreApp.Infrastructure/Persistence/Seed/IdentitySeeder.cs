using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using MyFirstCoreApp.Domain.Entities.Identity;

namespace MyFirstCoreApp.Infrastructure.Persistence.Seed
{
    public static class IdentitySeeder
    {
        public static async Task SeedAsync(IServiceProvider serviceProvider)
        {
            using var scope = serviceProvider.CreateScope();
            var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var configuration = scope.ServiceProvider.GetRequiredService<IConfiguration>();

            //await context.Database.MigrateAsync();
            await SeedRolesAsync(roleManager);
            await SeedTenantOwnerUsersAsync(context, userManager, roleManager);
            await SeedPermissionsAsync(context);
            await SeedRolePermissionsAsync(context, roleManager);
            await SeedMenusAsync(context);
            await SeedAdminUserAsync(userManager, roleManager, configuration);
        }

        private static async Task SeedRolesAsync(RoleManager<IdentityRole> roleManager)
        {
            string[] roles =
            {
                "SuperAdmin",
                "Admin",
                "TenantOwner",
                "Manager",
                "Operator",
                "User"
            };

            foreach (var roleName in roles)
            {
                if (!await roleManager.RoleExistsAsync(roleName))
                {
                    var result = await roleManager.CreateAsync(new IdentityRole(roleName));
                    if (!result.Succeeded)
                    {
                        throw new Exception(
                            $"خطا در ایجاد Role '{roleName}': " +
                            string.Join(", ",
                                result.Errors.Select(x => x.Description)));
                    }
                }
            }
        }

        private static async Task SeedPermissionsAsync(
            ApplicationDbContext context)
        {
            var permissions = new[]
            {
                // Users
                new Permission
                {
                    Name = "User.View",
                    DisplayName = "مشاهده کاربران",
                    GroupName = "Users",
                    IsActive = true
                },
                new Permission
                {
                    Name = "User.Create",
                    DisplayName = "ایجاد کاربر",
                    GroupName = "Users",
                    IsActive = true
                },
                new Permission
                {
                    Name = "User.Edit",
                    DisplayName = "ویرایش کاربر",
                    GroupName = "Users",
                    IsActive = true
                },
                new Permission
                {
                    Name = "User.Delete",
                    DisplayName = "حذف کاربر",
                    GroupName = "Users",
                    IsActive = true
                },

                // Roles
                new Permission
                {
                    Name = "Role.View",
                    DisplayName = "مشاهده نقش‌ها",
                    GroupName = "Roles",
                    IsActive = true
                },
                new Permission
                {
                    Name = "Role.Create",
                    DisplayName = "ایجاد نقش",
                    GroupName = "Roles",
                    IsActive = true
                },
                new Permission
                {
                    Name = "Role.Edit",
                    DisplayName = "ویرایش نقش‌ها",
                    GroupName = "Roles",
                    IsActive = true
                },
                new Permission
                {
                    Name = "Role.Delete",
                    DisplayName = "حذف نقش‌ها",
                    GroupName = "Roles",
                    IsActive = true
                },

                // Permissions
                new Permission
                {
                    Name = "Permission.View",
                    DisplayName = "مشاهده دسترسی‌ها",
                    GroupName = "Permissions",
                    IsActive = true
                },
                new Permission
                {
                    Name = "Permission.Create",
                    DisplayName = "ایجاد دسترسی",
                    GroupName = "Permissions",
                    IsActive = true
                },
                new Permission
                {
                    Name = "Permission.Edit",
                    DisplayName = "ویرایش دسترسی‌ها",
                    GroupName = "Permissions",
                    IsActive = true
                },
                new Permission
                {
                    Name = "Permission.Delete",
                    DisplayName = "حذف دسترسی‌ها",
                    GroupName = "Permissions",
                    IsActive = true
                },
                new Permission
                {
                    Name = "Menu.View",
                    DisplayName = "مشاهده منوها",
                    GroupName = "منوها",
                    IsActive = true
                },

                new Permission
                {
                    Name = "Menu.Create",
                    DisplayName = "ایجاد منو",
                    GroupName = "منوها",
                    IsActive = true
                },

                new Permission
                {
                    Name = "Menu.Edit",
                    DisplayName = "ویرایش منو",
                    GroupName = "منوها",
                    IsActive = true
                },

                new Permission
                {
                    Name = "Menu.Delete",
                    DisplayName = "حذف منو",
                    GroupName = "منوها",
                    IsActive = true
                },

                // Tenancy
                new Permission
                {
                    Name = "Tenancy.View",
                    DisplayName = "مشاهده شرکت‌ها",
                    GroupName = "Tenancy",
                    IsActive = true
                },
                new Permission
                {
                    Name = "Tenancy.Create",
                    DisplayName = "ثبت شرکت",
                    GroupName = "Tenancy",
                    IsActive = true
                },
                new Permission
                {
                    Name = "Tenancy.Edit",
                    DisplayName = "ویرایش شرکت",
                    GroupName = "Tenancy",
                    IsActive = true
                },
                new Permission
                {
                    Name = "Tenancy.Delete",
                    DisplayName = "حذف شرکت",
                    GroupName = "Tenancy",
                    IsActive = true
                },
                new Permission
                {
                    Name = "Tenancy.Select",
                    DisplayName = "انتخاب شرکت",
                    GroupName = "Tenancy",
                    IsActive = true
                },
                new Permission
                {
                    Name = "SystemSmsSettings.View",
                    DisplayName = "مشاهده تنظیمات پیامک سامانه",
                    GroupName = "مدیریت سامانه",
                    IsActive = true
                },
                new Permission
                {
                    Name = "TenantSmsBalance.View",
                    DisplayName = "مشاهده اعتبار پیامک شرکت",
                    GroupName = "تنظیمات پیامک",
                    IsActive = true
                },

                // AccountCategory
                new Permission { Name = "AccountCategory.View",   DisplayName = "مشاهده دسته‌بندی حساب‌ها", GroupName = "Accounting", IsActive = true },
                new Permission { Name = "AccountCategory.Create", DisplayName = "ایجاد دسته‌بندی حساب",   GroupName = "Accounting", IsActive = true },
                new Permission { Name = "AccountCategory.Edit",   DisplayName = "ویرایش دسته‌بندی حساب",   GroupName = "Accounting", IsActive = true },
                new Permission { Name = "AccountCategory.Delete", DisplayName = "حذف دسته‌بندی حساب",      GroupName = "Accounting", IsActive = true },

                // Account
                new Permission { Name = "Account.View",   DisplayName = "مشاهده حساب‌ها", GroupName = "Accounting", IsActive = true },
                new Permission { Name = "Account.Create", DisplayName = "ایجاد حساب",     GroupName = "Accounting", IsActive = true },
                new Permission { Name = "Account.Edit",   DisplayName = "ویرایش حساب",    GroupName = "Accounting", IsActive = true },
                new Permission { Name = "Account.Delete", DisplayName = "حذف حساب",       GroupName = "Accounting", IsActive = true },
                
                // FiscalYear
                new Permission { Name = "FiscalYear.View",   DisplayName = "مشاهده سال‌های مالی",      GroupName = "Accounting", IsActive = true },
                new Permission { Name = "FiscalYear.Create", DisplayName = "ایجاد سال مالی",           GroupName = "Accounting", IsActive = true },
                new Permission { Name = "FiscalYear.Edit",   DisplayName = "ویرایش سال مالی",          GroupName = "Accounting", IsActive = true },
                new Permission { Name = "FiscalYear.Close",  DisplayName = "بستن و باز کردن سال مالی", GroupName = "Accounting", IsActive = true },
                new Permission { Name = "FiscalYear.Delete", DisplayName = "حذف سال مالی",             GroupName = "Accounting", IsActive = true },

                // Report
                new Permission { Name = "Report.Ledger", DisplayName = "گزارش معین", GroupName = "Reports", IsActive = true },
                new Permission { Name = "Report.Invoice", DisplayName = "گزارش فاکتورها", GroupName = "Reports", IsActive = true },
                new Permission { Name = "Report.Debtors", DisplayName = "گزارش بدهکاران و بستانکاران", GroupName = "Reports", IsActive = true },

                // TransactionGroup
                new Permission { Name = "TransactionGroup.View",   DisplayName = "مشاهده گروه تراکنش‌ها", GroupName = "Accounting", IsActive = true },
                new Permission { Name = "TransactionGroup.Create", DisplayName = "ایجاد گروه تراکنش",     GroupName = "Accounting", IsActive = true },
                new Permission { Name = "TransactionGroup.Edit",   DisplayName = "ویرایش گروه تراکنش",    GroupName = "Accounting", IsActive = true },
                new Permission { Name = "TransactionGroup.Delete", DisplayName = "حذف گروه تراکنش",       GroupName = "Accounting", IsActive = true },

                // Contact
                new Permission { Name = "Contact.View",   DisplayName = "مشاهده طرف حساب‌ها", GroupName = "Contacts", IsActive = true },
                new Permission { Name = "Contact.Create", DisplayName = "ایجاد طرف حساب",     GroupName = "Contacts", IsActive = true },
                new Permission { Name = "Contact.Edit",   DisplayName = "ویرایش طرف حساب",    GroupName = "Contacts", IsActive = true },
                new Permission { Name = "Contact.Delete", DisplayName = "حذف طرف حساب",       GroupName = "Contacts", IsActive = true },
                new Permission { Name = "CustomerPortalLink.View", DisplayName = "مشاهده لینک‌های پرتال مشتری", GroupName = "Contacts", IsActive = true },
                new Permission { Name = "CustomerPortalLink.Create", DisplayName = "ساخت لینک پرتال مشتری", GroupName = "Contacts", IsActive = true },
                new Permission { Name = "CustomerPortalLink.Edit", DisplayName = "ویرایش لینک پرتال مشتری", GroupName = "Contacts", IsActive = true },
                new Permission { Name = "CustomerPortalLink.Sms", DisplayName = "ارسال پیامک پرتال مشتری", GroupName = "Contacts", IsActive = true },
                new Permission { Name = "CustomerPortalLink.Revoke", DisplayName = "لغو لینک پرتال مشتری", GroupName = "Contacts", IsActive = true },

                // Unit
                new Permission { Name = "Unit.View",   DisplayName = "مشاهده واحدها", GroupName = "Inventory", IsActive = true },
                new Permission { Name = "Unit.Create", DisplayName = "ایجاد واحد",     GroupName = "Inventory", IsActive = true },
                new Permission { Name = "Unit.Edit",   DisplayName = "ویرایش واحد",    GroupName = "Inventory", IsActive = true },
                new Permission { Name = "Unit.Delete", DisplayName = "حذف واحد",       GroupName = "Inventory", IsActive = true },

                // ProductCategory
                new Permission { Name = "ProductCategory.View",   DisplayName = "مشاهده دسته‌بندی کالا", GroupName = "Inventory", IsActive = true },
                new Permission { Name = "ProductCategory.Create", DisplayName = "ایجاد دسته‌بندی کالا",  GroupName = "Inventory", IsActive = true },
                new Permission { Name = "ProductCategory.Edit",   DisplayName = "ویرایش دسته‌بندی کالا",  GroupName = "Inventory", IsActive = true },
                new Permission { Name = "ProductCategory.Delete", DisplayName = "حذف دسته‌بندی کالا",     GroupName = "Inventory", IsActive = true },

                // Product
                new Permission { Name = "Product.View",   DisplayName = "مشاهده کالاها", GroupName = "Inventory", IsActive = true },
                new Permission { Name = "Product.Create", DisplayName = "ایجاد کالا",     GroupName = "Inventory", IsActive = true },
                new Permission { Name = "Product.Edit",   DisplayName = "ویرایش کالا",    GroupName = "Inventory", IsActive = true },
                new Permission { Name = "Product.Delete", DisplayName = "حذف کالا",       GroupName = "Inventory", IsActive = true },
                
                // Warehouse
                new Permission { Name = "Warehouse.View",   DisplayName = "مشاهده انبارها", GroupName = "Inventory", IsActive = true },
                new Permission { Name = "Warehouse.Create", DisplayName = "ایجاد انبار",     GroupName = "Inventory", IsActive = true },
                new Permission { Name = "Warehouse.Edit",   DisplayName = "ویرایش انبار",    GroupName = "Inventory", IsActive = true },
                new Permission { Name = "Warehouse.Delete", DisplayName = "حذف انبار",       GroupName = "Inventory", IsActive = true },
                
                // Kardex
                new Permission { Name = "Kardex.View",   DisplayName = "مشاهده کاردکس کالا", GroupName = "Inventory", IsActive = true },
                new Permission { Name = "StockBalance.View", DisplayName = "مشاهده گزارش موجودی انبارها", GroupName = "Inventory", IsActive = true },
                new Permission { Name = "DormantStock.View", DisplayName = "مشاهده گزارش موجودی راکد", GroupName = "Inventory", IsActive = true },
                new Permission { Name = "MinimumStock.View", DisplayName = "مشاهده هشدار حداقل موجودی", GroupName = "Inventory", IsActive = true },
                new Permission { Name = "InventoryValuation.View", DisplayName = "مشاهده ارزش موجودی", GroupName = "Inventory", IsActive = true },
                new Permission { Name = "StockMovementReport.View", DisplayName = "مشاهده گزارش گردش انبار", GroupName = "Inventory", IsActive = true },
                new Permission { Name = "StockMovement.View", DisplayName = "مشاهده انتقال‌های انبار", GroupName = "Inventory", IsActive = true },
                new Permission { Name = "StockMovement.Create", DisplayName = "ثبت و لغو پیش‌نویس انتقال", GroupName = "Inventory", IsActive = true },
                new Permission { Name = "StockMovement.Post", DisplayName = "قطعی‌کردن انتقال انبار", GroupName = "Inventory", IsActive = true },
                new Permission { Name = "StockMovement.Delete", DisplayName = "حذف گردش انبار", GroupName = "Inventory", IsActive = true },

                // Transaction (اسناد حسابداری)
                new Permission { Name = "Transaction.View",   DisplayName = "مشاهده اسناد", GroupName = "Accounting", IsActive = true },
                new Permission { Name = "Transaction.Create", DisplayName = "ثبت سند",     GroupName = "Accounting", IsActive = true },
                new Permission { Name = "Transaction.Edit",   DisplayName = "ویرایش سند",   GroupName = "Accounting", IsActive = true },
                new Permission { Name = "Transaction.Delete", DisplayName = "حذف سند",      GroupName = "Accounting", IsActive = true },
                new Permission { Name = "Transaction.Post", DisplayName = "قطعی کردن سند", GroupName = "Accounting", IsActive = true },

                new Permission { Name = "Invoice.View",   DisplayName = "مشاهده فاکتورها", GroupName = "Invoicing", IsActive = true },
                new Permission { Name = "Invoice.Create", DisplayName = "ثبت فاکتور",     GroupName = "Invoicing", IsActive = true },
                new Permission { Name = "Invoice.Edit",   DisplayName = "ویرایش فاکتور",   GroupName = "Invoicing", IsActive = true },
                new Permission { Name = "Invoice.Delete", DisplayName = "حذف فاکتور",      GroupName = "Invoicing", IsActive = true },
                new Permission { Name = "Invoice.Post",   DisplayName = "قطعی کردن فاکتور", GroupName = "Invoicing", IsActive = true },

                // Invoice Settings
                new Permission
                {
                    Name = "InvoiceSetting.View",
                    DisplayName = "مشاهده تنظیمات فاکتور",
                    GroupName = "Invoicing",
                    IsActive = true
                },
                new Permission
                {
                    Name = "InvoiceSetting.Edit",
                    DisplayName = "ویرایش تنظیمات فاکتور",
                    GroupName = "Invoicing",
                    IsActive = true
                },

                // Invoice Poems
                new Permission
                {
                    Name = "InvoicePoem.View",
                    DisplayName = "مشاهده شعرهای فاکتور",
                    GroupName = "Invoicing",
                    IsActive = true
                },
                new Permission
                {
                    Name = "InvoicePoem.Create",
                    DisplayName = "ثبت شعر فاکتور",
                    GroupName = "Invoicing",
                    IsActive = true
                },
                new Permission
                {
                    Name = "InvoicePoem.Edit",
                    DisplayName = "ویرایش شعر فاکتور",
                    GroupName = "Invoicing",
                    IsActive = true
                },
                new Permission
                {
                    Name = "InvoicePoem.Delete",
                    DisplayName = "حذف شعر فاکتور",
                    GroupName = "Invoicing",
                    IsActive = true
                },

                // Cheque
                new Permission { Name = "Cheque.View",   DisplayName = "مشاهده چک‌ها",  GroupName = "Banking", IsActive = true },
                new Permission { Name = "Cheque.Create", DisplayName = "ثبت چک",      GroupName = "Banking", IsActive = true },
                new Permission { Name = "Cheque.Edit",   DisplayName = "ویرایش چک",    GroupName = "Banking", IsActive = true },
                new Permission { Name = "Cheque.Delete", DisplayName = "حذف چک",       GroupName = "Banking", IsActive = true },
            
                // Payment
                new Permission { Name = "Payment.View",   DisplayName = "مشاهده پرداخت‌ها", GroupName = "Banking", IsActive = true },
                new Permission { Name = "Payment.Create", DisplayName = "ثبت پرداخت",      GroupName = "Banking", IsActive = true },
                new Permission { Name = "Payment.Edit",   DisplayName = "ویرایش پرداخت",    GroupName = "Banking", IsActive = true },
                new Permission { Name = "Payment.Delete", DisplayName = "حذف پرداخت",       GroupName = "Banking", IsActive = true },
                new Permission { Name = "Payment.Post",   DisplayName = "قطعی پرداخت",      GroupName = "Banking", IsActive = true },

                // FiscalYear
                new Permission { Name = "FiscalYear.View",   DisplayName = "مشاهده سال‌های مالی",      GroupName = "Accounting", IsActive = true },
                new Permission { Name = "FiscalYear.Create", DisplayName = "ایجاد سال مالی",           GroupName = "Accounting", IsActive = true },
                new Permission { Name = "FiscalYear.Edit",   DisplayName = "ویرایش سال مالی",          GroupName = "Accounting", IsActive = true },
                new Permission { Name = "FiscalYear.Close",  DisplayName = "بستن و باز کردن سال مالی", GroupName = "Accounting", IsActive = true },
                new Permission { Name = "FiscalYear.Delete", DisplayName = "حذف سال مالی",             GroupName = "Accounting", IsActive = true },
                
                // Loan
                new Permission { Name = "Loan.View",   DisplayName = "مشاهده قرض‌ها",   GroupName = "Accounting", IsActive = true },
                new Permission { Name = "Loan.Create", DisplayName = "ثبت قرض",         GroupName = "Accounting", IsActive = true },
                new Permission { Name = "Loan.Edit",   DisplayName = "ثبت بازپرداخت قرض", GroupName = "Accounting", IsActive = true },
                new Permission { Name = "Loan.Delete", DisplayName = "حذف قرض و بازپرداخت", GroupName = "Accounting", IsActive = true },

                // Bank financing
                new Permission { Name = "BankFinancing.View", DisplayName = "مشاهده تسهیلات بانکی", GroupName = "Banking", IsActive = true },
                new Permission { Name = "BankFinancing.Report.View", DisplayName = "مشاهده گزارش تسهیلات بانکی", GroupName = "Reports", IsActive = true },
                new Permission { Name = "BankFinancing.Create", DisplayName = "ثبت تسهیلات بانکی", GroupName = "Banking", IsActive = true },
                new Permission { Name = "BankFinancing.Edit", DisplayName = "مدیریت اقساط تسهیلات", GroupName = "Banking", IsActive = true },
                new Permission { Name = "BankFinancing.Pay", DisplayName = "ثبت و لغو پرداخت اقساط", GroupName = "Banking", IsActive = true },
            
                // Projects
                new Permission { Name = "Project.View", DisplayName = "مشاهده پروژه‌ها", GroupName = "Projects", IsActive = true },
                new Permission { Name = "Project.Create", DisplayName = "ایجاد پروژه", GroupName = "Projects", IsActive = true },
                new Permission { Name = "Project.Edit", DisplayName = "ویرایش پروژه", GroupName = "Projects", IsActive = true },
                new Permission { Name = "Project.Delete", DisplayName = "حذف پروژه", GroupName = "Projects", IsActive = true },
                new Permission { Name = "Project.Status.Change", DisplayName = "تغییر وضعیت پروژه", GroupName = "Projects", IsActive = true },
                new Permission { Name = "ProjectMember.Manage", DisplayName = "مدیریت اعضای پروژه", GroupName = "Projects", IsActive = true },
                new Permission { Name = "ProjectStage.Manage", DisplayName = "مدیریت مراحل پروژه", GroupName = "Projects", IsActive = true },
                new Permission { Name = "ProjectStage.Status.Change", DisplayName = "تغییر وضعیت مراحل پروژه", GroupName = "Projects", IsActive = true },
                new Permission { Name = "ProjectStage.Report", DisplayName = "ثبت گزارش اجرای مرحله", GroupName = "Projects", IsActive = true },
                new Permission { Name = "Project.Report.View", DisplayName = "مشاهده گزارش‌های مدیریتی پروژه", GroupName = "Projects", IsActive = true },
                new Permission { Name = "ProjectExpense.View", DisplayName = "مشاهده هزینه‌ها", GroupName = "Accounting", IsActive = true },
                new Permission { Name = "ProjectExpense.Create", DisplayName = "ثبت هزینه و پرداخت", GroupName = "Accounting", IsActive = true },
                new Permission { Name = "ProjectExpense.Delete", DisplayName = "حذف هزینه و پرداخت", GroupName = "Accounting", IsActive = true },
                new Permission { Name = "CompanyAsset.View", DisplayName = "مشاهده ابزار و دارایی‌ها", GroupName = "Inventory", IsActive = true },
                new Permission { Name = "CompanyAsset.Create", DisplayName = "ثبت ابزار و دارایی", GroupName = "Inventory", IsActive = true },
                new Permission { Name = "CompanyAsset.Assign", DisplayName = "تحویل ابزار و دارایی", GroupName = "Inventory", IsActive = true },
                new Permission { Name = "CompanyAsset.Return", DisplayName = "ثبت برگشت ابزار و دارایی", GroupName = "Inventory", IsActive = true },
                new Permission { Name = "CompanyAsset.Delete", DisplayName = "حذف ابزار و دارایی", GroupName = "Inventory", IsActive = true },
            };

            foreach (var permission in permissions)
            {
                var existingPermission = await context.Permissions
                    .FirstOrDefaultAsync(x => x.Name == permission.Name);

                if (existingPermission == null)
                {
                    context.Permissions.Add(permission);
                }
                else if (permission.Name.StartsWith("ProjectExpense.", StringComparison.Ordinal)
                    || permission.Name == "Project.Report.View")
                {
                    existingPermission.DisplayName = permission.DisplayName;
                    existingPermission.GroupName = permission.GroupName;
                    existingPermission.IsActive = permission.IsActive;
                }
            }

            await context.SaveChangesAsync();
        }

        private static async Task SeedTenantOwnerUsersAsync(
            ApplicationDbContext context, UserManager<ApplicationUser> userManager,
            RoleManager<IdentityRole> roleManager)
        {
            if (!await roleManager.RoleExistsAsync("TenantOwner")) return;
            var ownerIds = await context.UserTenants
                .Where(x => x.IsOwner && !x.IsDeleted)
                .Select(x => x.UserId)
                .Distinct()
                .ToListAsync();
            foreach (var ownerId in ownerIds)
            {
                var user = await userManager.FindByIdAsync(ownerId);
                if (user is not null && !await userManager.IsInRoleAsync(user, "TenantOwner"))
                {
                    var result = await userManager.AddToRoleAsync(user, "TenantOwner");
                    if (!result.Succeeded)
                        throw new InvalidOperationException("Could not assign TenantOwner role: " +
                            string.Join(", ", result.Errors.Select(x => x.Description)));
                }
            }
        }

        private static async Task SeedRolePermissionsAsync(
            ApplicationDbContext context,
            RoleManager<IdentityRole> roleManager)
        {
            var roles = new[] { "SuperAdmin", "Admin", "TenantOwner" };
            var roleEntities = new Dictionary<string, IdentityRole>();
            foreach (var roleName in roles)
            {
                var role = await roleManager.FindByNameAsync(roleName);
                if (role is not null) roleEntities[roleName] = role;
            }

            var permissions = await context.Permissions.ToListAsync();
            var current = await context.RolePermissions
                .Where(x => roleEntities.Values.Select(r => r.Id).Contains(x.RoleId)).ToListAsync();

            foreach (var (roleName, role) in roleEntities)
            {
                var desired = roleName == "SuperAdmin"
                    ? permissions.Select(x => x.Id).ToHashSet()
                    : permissions.Where(x => IsTenantPermission(x.Name)).Select(x => x.Id).ToHashSet();
                var roleAssignments = current.Where(x => x.RoleId == role.Id).ToList();
                foreach (var obsolete in roleAssignments.Where(x => !desired.Contains(x.PermissionId)))
                    context.RolePermissions.Remove(obsolete);
                var assigned = roleAssignments.Select(x => x.PermissionId).ToHashSet();
                foreach (var permissionId in desired.Except(assigned))
                    context.RolePermissions.Add(new RolePermission { RoleId = role.Id, PermissionId = permissionId });
            }

            await context.SaveChangesAsync();
        }

        private static bool IsTenantPermission(string name)
        {
            if (name.StartsWith("User.", StringComparison.OrdinalIgnoreCase) ||
                name.StartsWith("Role.", StringComparison.OrdinalIgnoreCase) ||
                name.StartsWith("Permission.", StringComparison.OrdinalIgnoreCase) ||
                name.StartsWith("Menu.", StringComparison.OrdinalIgnoreCase) ||
                name.StartsWith("SystemSmsSettings.", StringComparison.OrdinalIgnoreCase))
                return false;

            return !name.StartsWith("Tenancy.", StringComparison.OrdinalIgnoreCase) ||
                name is "Tenancy.View" or "Tenancy.Create" or "Tenancy.Edit" or "Tenancy.Select";
        }

        private static async Task SeedAdminUserAsync(
            UserManager<ApplicationUser> userManager,
            RoleManager<IdentityRole> roleManager,
            IConfiguration configuration)
        {
            var email = configuration["SeedAdmin:Email"];
            var password = configuration["SeedAdmin:Password"];
            var fullName = configuration["SeedAdmin:FullName"];

            if (string.IsNullOrWhiteSpace(email) ||
                string.IsNullOrWhiteSpace(password) ||
                string.IsNullOrWhiteSpace(fullName))
            {
                throw new InvalidOperationException("اطلاعات SeedAdmin در تنظیمات برنامه تعریف نشده است. " + "مقادیر Email، Password و FullName را بررسی کنید.");
            }

            var adminRole = await roleManager.FindByNameAsync("SuperAdmin");

            if (adminRole == null)
                throw new Exception(
                    "Role 'SuperAdmin' پیدا نشد.");

            var user = await userManager.FindByEmailAsync(email);

            if (user == null)
            {
                user = new ApplicationUser
                {
                    FullName = fullName,
                    Email = email,
                    UserName = email,
                    EmailConfirmed = true,
                    IsActive = true
                };

                var result = await userManager.CreateAsync(
                    user,
                    password);

                if (!result.Succeeded)
                {
                    throw new Exception(
                        "خطا در ایجاد Admin User: " +
                        string.Join(", ",
                            result.Errors.Select(x => x.Description)));
                }
            }

            if (!await userManager.IsInRoleAsync(
                    user,
                    "SuperAdmin"))
            {
                var result = await userManager.AddToRoleAsync(
                    user,
                    "SuperAdmin");

                if (!result.Succeeded)
                {
                    throw new Exception(
                        "خطا در اختصاص Role Admin: " +
                        string.Join(", ",
                            result.Errors.Select(x => x.Description)));
                }
            }

            if (await userManager.IsInRoleAsync(user, "Admin"))
                await userManager.RemoveFromRoleAsync(user, "Admin");
        }
        private static async Task SeedMenusAsync(ApplicationDbContext context)
        {
            // ============================================
            // ۱. منوهای والد
            // ============================================
            var parents = new[]
            {
                new Menu { Title = "داشبورد", Url = "/Dashboard/Index", Icon = "fa fa-dashboard", Permission = null, SortOrder = 0, IsActive = true },
                new Menu { Title = "کاربران و دسترسی‌ها", Url = null, Icon = "fa-solid fa-users", Permission = null, SortOrder = 1, IsActive = true },
                new Menu { Title = "اطلاعات پایه", Url = null, Icon = "fa-solid fa-list", Permission = null, SortOrder = 2, IsActive = true },
                new Menu { Title = "حسابداری", Url = null, Icon = "fa-solid fa-calculator", Permission = null, SortOrder = 3, IsActive = true },
                new Menu { Title = "طرف حساب‌ها", Url = null, Icon = "fa-solid fa-address-book", Permission = null, SortOrder = 4, IsActive = true },
                new Menu { Title = "انبار", Url = null, Icon = "fa-solid fa-cubes", Permission = null, SortOrder = 5, IsActive = true },
                new Menu { Title = "گزارشات", Url = null, Icon = "fa-solid fa-chart-bar", Permission = null, SortOrder = 6, IsActive = true },
                new Menu { Title = "فاکتورها", Url = null, Icon = "fa-solid fa-file-invoice", Permission = null, SortOrder = 7, IsActive = true },
                new Menu { Title = "امور بانکی", Url = null, Icon = "fa-solid fa-building-columns", Permission = null, SortOrder = 8, IsActive = true },
                new Menu { Title = "مدیریت سامانه", Url = null, Icon = "fa-solid fa-server", Permission = null, SortOrder = 9, IsActive = true },
                new Menu {Title = "مدیریت پروژه‌ها", Url = null, Icon = "fa-solid fa-diagram-project", Permission = null, SortOrder = 10, IsActive = true }
            };

            foreach (var parent in parents)
            {
                var exists = await context.Menus.AnyAsync(x => x.Title == parent.Title && x.ParentId == null);
                if (!exists) context.Menus.Add(parent);
            }
            await context.SaveChangesAsync();

            // ============================================
            // ۲. پیدا کردن Parent ها
            // ============================================
            var usersParent = await context.Menus.FirstAsync(x => x.Title == "کاربران و دسترسی‌ها" && x.ParentId == null);
            var baseParent = await context.Menus.FirstAsync(x => x.Title == "اطلاعات پایه" && x.ParentId == null);
            var accountingParent = await context.Menus.FirstAsync(x => x.Title == "حسابداری" && x.ParentId == null);
            var contactsParent = await context.Menus.FirstAsync(x => x.Title == "طرف حساب‌ها" && x.ParentId == null);
            var inventoryParent = await context.Menus.FirstAsync(x => x.Title == "انبار" && x.ParentId == null);
            var reportsParent = await context.Menus.FirstAsync(x => x.Title == "گزارشات" && x.ParentId == null);
            var invoicingParent = await context.Menus.FirstAsync(x => x.Title == "فاکتورها" && x.ParentId == null);
            var bankingParent = await context.Menus.FirstAsync(x => x.Title == "امور بانکی" && x.ParentId == null);
            var systemParent = await context.Menus.FirstAsync(x => x.Title == "مدیریت سامانه" && x.ParentId == null);
            var projectsParent = await context.Menus.FirstAsync(x => x.Title == "مدیریت پروژه‌ها" && x.ParentId == null);
            // ============================================
            // ۳. زیرمنوها
            // ============================================
            var children = new[]
            {            
                // کاربران و دسترسی‌ها
                new Menu { Title = "کاربران", Url = "/Admin/Users", Icon = "fa-solid fa-user", Permission = "User.View", ParentId = usersParent.Id, SortOrder = 1, IsActive = true },
                new Menu { Title = "نقش‌ها", Url = "/Admin/Roles", Icon = "fa-solid fa-user-tag", Permission = "Role.View", ParentId = usersParent.Id, SortOrder = 2, IsActive = true },
                new Menu { Title = "دسترسی‌ها", Url = "/Admin/Permissions", Icon = "fa-solid fa-key", Permission = "Permission.View", ParentId = usersParent.Id, SortOrder = 3, IsActive = true },
                new Menu { Title = "منوها", Url = "/Admin/Menus", Icon = "fa-solid fa-bars", Permission = "Menu.View", ParentId = usersParent.Id, SortOrder = 4, IsActive = true },
                new Menu { Title = "پیامک و ثبت‌نام", Url = "/Admin/SystemSettings/Sms", Icon = "fa-solid fa-comment-sms", Permission = "SystemSmsSettings.View", ParentId = systemParent.Id, SortOrder = 5, IsActive = true },

                // اطلاعات پایه
                new Menu { Title = "شرکت‌ها", Url = "/Tenancy/Tenant", Icon = "fa-solid fa-building", Permission = "Tenancy.View", ParentId = baseParent.Id, SortOrder = 1, IsActive = true },
                
                // حسابداری
                new Menu { Title = "دسته‌بندی حساب‌ها", Url = "/Accounting/AccountCategories", Icon = "fa-solid fa-folder", Permission = "AccountCategory.View", ParentId = accountingParent.Id, SortOrder = 1, IsActive = true },
                new Menu { Title = "حساب‌ها", Url = "/Accounting/Accounts", Icon = "fa-solid fa-building-columns", Permission = "Account.View", ParentId = accountingParent.Id, SortOrder = 2, IsActive = true },
                new Menu { Title = "تنظیمات کدینگ حسابداری", Url = "/Accounting/AccountCodingSettings/Edit", Icon = "fa-solid fa-sitemap", Permission = "Account.Edit", ParentId = accountingParent.Id, SortOrder = 9, IsActive = true },
                new Menu { Title = "تفصیلی‌های شناور", Url = "/Accounting/AuxiliaryDimensions", Icon = "fa-solid fa-tags", Permission = "Account.View", ParentId = accountingParent.Id, SortOrder = 10, IsActive = true },
                new Menu { Title = "مانده‌های افتتاحیه", Url = "/Accounting/OpeningBalances", Icon = "fa-solid fa-scale-balanced", Permission = "Transaction.Post", ParentId = accountingParent.Id, SortOrder = 8, IsActive = true },
                new Menu { Title = "گروه تراکنش‌ها", Url = "/Accounting/TransactionGroups", Icon = "fa-solid fa-tags", Permission = "TransactionGroup.View", ParentId = accountingParent.Id, SortOrder = 3, IsActive = true },
                new Menu { Title = "اسناد حسابداری", Url = "/Accounting/Transactions", Icon = "fa-solid fa-file-lines", Permission = "Transaction.View", ParentId = accountingParent.Id, SortOrder = 4, IsActive = true },
                new Menu { Title = "سال‌های مالی", Url = "/Accounting/FiscalYears", Icon = "fa-solid fa-calendar-days", Permission = "FiscalYear.View", ParentId = accountingParent.Id, SortOrder = 5, IsActive = true },
                new Menu { Title = "قرض‌ها", Url = "/Accounting/Loans", Icon = "fa-solid fa-handshake", Permission = "Loan.View", ParentId = accountingParent.Id, SortOrder = 6, IsActive = true },
                new Menu { Title = "هزینه‌ها", Url = "/Accounting/Expenses", Icon = "fa-solid fa-money-bill-wave", Permission = "ProjectExpense.View", ParentId = accountingParent.Id, SortOrder = 7, IsActive = true },

                // طرف حساب‌ها
                new Menu { Title = "لیست طرف حساب‌ها", Url = "/Contacts/Contacts", Icon = "fa-solid fa-address-book", Permission = "Contact.View", ParentId = contactsParent.Id, SortOrder = 1, IsActive = true },

                // انبار
                new Menu { Title = "واحدها", Url = "/Inventory/Units", Icon = "fa-solid fa-balance-scale", Permission = "Unit.View", ParentId = inventoryParent.Id, SortOrder = 1, IsActive = true },
                new Menu { Title = "دسته‌بندی کالا", Url = "/Inventory/ProductCategories", Icon = "fa-solid fa-folder-open", Permission = "ProductCategory.View", ParentId = inventoryParent.Id, SortOrder = 2, IsActive = true },
                new Menu { Title = "کالاها", Url = "/Inventory/Products", Icon = "fa-solid fa-cube", Permission = "Product.View", ParentId = inventoryParent.Id, SortOrder = 3, IsActive = true },
                new Menu { Title = "انبارها", Url = "/Inventory/Warehouses", Icon = "fa-solid fa-warehouse", Permission = "Warehouse.View", ParentId = inventoryParent.Id, SortOrder = 4, IsActive = true },
                new Menu { Title = "کاردکس کالا", Url = "/Inventory/Kardex", Icon = "fa-solid fa-clipboard-list", Permission = "Kardex.View", ParentId = inventoryParent.Id, SortOrder = 5, IsActive = true },
                new Menu { Title = "انتقال بین انبارها", Url = "/Inventory/StockTransfers", Icon = "fa-solid fa-right-left", Permission = "StockMovement.View", ParentId = inventoryParent.Id, SortOrder = 6, IsActive = true },
                new Menu { Title = "موجودی انبارها", Url = "/Inventory/StockBalances", Icon = "fa-solid fa-boxes-stacked", Permission = "StockBalance.View", ParentId = inventoryParent.Id, SortOrder = 7, IsActive = true },
                new Menu { Title = "گزارش گردش انبار", Url = "/Inventory/StockMovementReports", Icon = "fa-solid fa-arrow-right-arrow-left", Permission = "StockMovementReport.View", ParentId = inventoryParent.Id, SortOrder = 8, IsActive = true },
                new Menu { Title = "گزارش موجودی راکد", Url = "/Inventory/DormantStock", Icon = "fa-solid fa-box-open", Permission = "DormantStock.View", ParentId = inventoryParent.Id, SortOrder = 9, IsActive = true },
                new Menu { Title = "هشدار حداقل موجودی", Url = "/Inventory/InventoryAnalytics/MinimumStock", Icon = "fa-solid fa-triangle-exclamation", Permission = "MinimumStock.View", ParentId = inventoryParent.Id, SortOrder = 10, IsActive = true },
                new Menu { Title = "ارزش موجودی", Url = "/Inventory/InventoryAnalytics/Valuation", Icon = "fa-solid fa-coins", Permission = "InventoryValuation.View", ParentId = inventoryParent.Id, SortOrder = 11, IsActive = true },
                new Menu { Title = "ابزار و دارایی‌های شرکت", Url = "/Inventory/CompanyAssets", Icon = "fa-solid fa-toolbox", Permission = "CompanyAsset.View", ParentId = inventoryParent.Id, SortOrder = 12, IsActive = true },

                // گزارشات
                new Menu { Title = "گزارش معین", Url = "/Accounting/Reports/Ledger", Icon = "fa-solid fa-book", Permission = "Report.Ledger", ParentId = reportsParent.Id, SortOrder = 1, IsActive = true },
                new Menu { Title = "تراز آزمایشی", Url = "/Accounting/AccountBalances", Icon = "fa-solid fa-scale-balanced", Permission = "Report.Ledger", ParentId = reportsParent.Id, SortOrder = 0, IsActive = true },
                new Menu { Title = "گزارش تفصیلی", Url = "/Accounting/Reports/Detailed", Icon = "fa-solid fa-list-ul",    Permission = "Report.Ledger", ParentId = reportsParent.Id,  SortOrder = 2,    IsActive = true},
                new Menu { Title = "گزارش طرف حساب", Url = "/Accounting/Reports/Contact", Icon = "fa-solid fa-address-book",    Permission = "Report.Ledger",    ParentId = reportsParent.Id,    SortOrder = 3,    IsActive = true},
                new Menu { Title = "گزارش فاکتورها", Url = "/Accounting/Reports/Invoices", Icon = "fa-solid fa-file-invoice-dollar", Permission = "Report.Invoice", ParentId = reportsParent.Id, SortOrder = 4, IsActive = true },
                new Menu { Title = "گزارش بدهکاران",   Url = "/Accounting/Reports/Debtors",   Icon = "fa-solid fa-arrow-down", Permission = "Report.Debtors", ParentId = reportsParent.Id, SortOrder = 5, IsActive = true },
                new Menu { Title = "گزارش بستانکاران", Url = "/Accounting/Reports/Creditors", Icon = "fa-solid fa-arrow-up",   Permission = "Report.Debtors", ParentId = reportsParent.Id, SortOrder = 6, IsActive = true },
                new Menu { Title = "گزارش تسهیلات بانکی", Url = "/Banking/BankFinancingReports", Icon = "fa-solid fa-landmark", Permission = "BankFinancing.Report.View", ParentId = reportsParent.Id, SortOrder = 7, IsActive = true },
                
                // فاکتورها
                new Menu { Title = "پیش‌فاکتورها", Url = "/Invoicing/Invoices?invoiceType=1", Icon = "fa-solid fa-file-pen", Permission = "Invoice.View", ParentId = invoicingParent.Id, SortOrder = 1, IsActive = true },
                new Menu { Title = "فاکتورهای فروش", Url = "/Invoicing/Invoices?invoiceType=2", Icon = "fa-solid fa-cart-shopping", Permission = "Invoice.View", ParentId = invoicingParent.Id, SortOrder = 2, IsActive = true },
                new Menu { Title = "فاکتورهای خرید", Url = "/Invoicing/Invoices?invoiceType=3", Icon = "fa-solid fa-truck", Permission = "Invoice.View", ParentId = invoicingParent.Id, SortOrder = 3, IsActive = true },
                new Menu { Title = "برگشت از فروش", Url = "/Invoicing/Invoices?invoiceType=4", Icon = "fa-solid fa-rotate-left", Permission = "Invoice.View", ParentId = invoicingParent.Id, SortOrder = 4, IsActive = true },
                new Menu { Title = "برگشت از خرید", Url = "/Invoicing/Invoices?invoiceType=5", Icon = "fa-solid fa-rotate-right", Permission = "Invoice.View", ParentId = invoicingParent.Id, SortOrder = 5, IsActive = true },

                //تنظیمات فاکتور
                new Menu
                {
                    Title = "تنظیمات فاکتور",
                    Url = "/Invoicing/InvoicePrintSettings/Edit",
                    Icon = "fa fa-print",
                    Permission = "InvoiceSetting.View",
                    ParentId = invoicingParent.Id,
                    SortOrder = 6,
                    IsActive = true
                },
                new Menu
                {
                    Title = "شماره‌گذاری فاکتورها",
                    Url = "/Invoicing/InvoiceNumberingSettings/Index",
                    Icon = "fa fa-list-ol",
                    Permission = "InvoiceSetting.View",
                    ParentId = invoicingParent.Id,
                    SortOrder = 7,
                    IsActive = true
                },
                new Menu
                {
                    Title = "شعرهای فاکتور",
                    Url = "/Invoicing/InvoicePoems",
                    Icon = "fa fa-quote-left",
                    Permission = "InvoicePoem.View",
                    ParentId = invoicingParent.Id,
                    SortOrder = 8,
                    IsActive = true
                },

                // 🆕 امور بانکی
                new Menu { Title = "چک‌های دریافتنی", Url = "/Banking/Cheques?direction=1", Icon = "fa-solid fa-money-check-dollar", Permission = "Cheque.View", ParentId = bankingParent.Id, SortOrder = 1, IsActive = true },
                new Menu { Title = "چک‌های پرداختنی", Url = "/Banking/Cheques?direction=2", Icon = "fa-solid fa-money-check", Permission = "Cheque.View", ParentId = bankingParent.Id, SortOrder = 2, IsActive = true },
                new Menu { Title = "دریافت‌ها", Url = "/Banking/Payments?paymentType=1", Icon = "fa-solid fa-hand-holding-dollar", Permission = "Payment.View", ParentId = bankingParent.Id, SortOrder = 3, IsActive = true },
                new Menu { Title = "پرداخت‌ها", Url = "/Banking/Payments?paymentType=2", Icon = "fa-solid fa-credit-card", Permission = "Payment.View", ParentId = bankingParent.Id, SortOrder = 4, IsActive = true },
                new Menu { Title = "تسهیلات بانکی", Url = "/Banking/BankFinancings", Icon = "fa-solid fa-landmark", Permission = "BankFinancing.View", ParentId = bankingParent.Id, SortOrder = 5, IsActive = true },
                new Menu { Title = "انتقال بین حساب‌های بانکی", Url = "/Banking/BankAccountTransfers", Icon = "fa-solid fa-right-left", Permission = "Payment.View", ParentId = bankingParent.Id, SortOrder = 6, IsActive = true },
            
                // Projects
                new Menu
                {
                    Title = "لیست پروژه‌ها",
                    Url = "/Projects/Projects",
                    Icon = "fa-solid fa-list-check",
                    Permission = "Project.View",
                    ParentId = projectsParent.Id,
                    SortOrder = 1,
                    IsActive = true
                },
                new Menu
                {
                    Title = "گزارش‌های مدیریتی پروژه",
                    Url = "/Projects/ProjectReports",
                    Icon = "fa-solid fa-chart-line",
                    Permission = "Project.Report.View",
                    ParentId = projectsParent.Id,
                    SortOrder = 2,
                    IsActive = true
                },
            };

            var legacyProjectExpensesMenu = await context.Menus.FirstOrDefaultAsync(x => x.Url == "/Projects/ProjectExpenses");
            var expensesMenu = await context.Menus.FirstOrDefaultAsync(x => x.Url == "/Accounting/Expenses");
            if (legacyProjectExpensesMenu != null)
            {
                if (expensesMenu == null)
                {
                    legacyProjectExpensesMenu.Title = "هزینه‌ها";
                    legacyProjectExpensesMenu.Url = "/Accounting/Expenses";
                    legacyProjectExpensesMenu.ParentId = accountingParent.Id;
                    legacyProjectExpensesMenu.SortOrder = 7;
                    legacyProjectExpensesMenu.Permission = "ProjectExpense.View";
                    legacyProjectExpensesMenu.IsActive = true;
                }
                else
                {
                    legacyProjectExpensesMenu.IsActive = false;
                }
            }

            foreach (var child in children)
            {
                var existingMenu = await context.Menus.FirstOrDefaultAsync(x => x.Url == child.Url);

                if (existingMenu == null)
                {
                    context.Menus.Add(child);
                    continue;
                }

                existingMenu.Title = child.Title;
                existingMenu.Icon = child.Icon;
                existingMenu.Permission = child.Permission;
                existingMenu.ParentId = child.ParentId;
                existingMenu.SortOrder = child.SortOrder;
                existingMenu.IsActive = child.IsActive;
            }

            await context.SaveChangesAsync();
        }
    }
}
