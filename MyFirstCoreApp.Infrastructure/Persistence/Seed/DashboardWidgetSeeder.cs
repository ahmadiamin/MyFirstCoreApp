using Microsoft.EntityFrameworkCore;
using MyFirstCoreApp.Domain.Entities.Dashboard;

namespace MyFirstCoreApp.Infrastructure.Persistence.Seed;

/// <summary>ثبت idempotent ویجت‌های استاندارد و ایجاد چیدمان اولیه برای شرکت‌ها.</summary>
public static class DashboardWidgetSeeder
{
    private sealed record Definition(string Key, string Title, string Icon, string OutputType,
        string Size, string? Permission, int SortOrder);

    private static readonly Definition[] Defaults =
    {
        new("bank-financing-summary", "خلاصه تسهیلات بانکی", "fa-solid fa-landmark", "Kpi", "md", "BankFinancing.Report.View", 10),
        new("cheques-summary", "خلاصه چک", "fa-solid fa-money-check-dollar", "Kpi", "md", "Cheque.View", 20),
        new("projects-summary", "خلاصه پروژه‌ها", "fa-solid fa-diagram-project", "Mixed", "md", "Project.Report.View", 30),
        new("finance-summary", "خلاصه مالی", "fa-solid fa-wallet", "Kpi", "full", "Report.Ledger", 40),
        new("invoices-summary", "خلاصه فاکتورها", "fa-solid fa-file-invoice", "Kpi", "full", "Invoice.View", 50),
        new("cheques-due", "چک‌های سررسید", "fa-solid fa-calendar-check", "Table", "full", "Cheque.View", 60),
        new("balances-summary", "بدهکاران و بستانکاران", "fa-solid fa-scale-balanced", "Table", "md", "Report.Ledger", 70),
        new("monthly-flow", "جریان ماهانه", "fa-solid fa-chart-line", "Chart", "full", "Report.Ledger", 80),
        new("monthly-obligations", "تعهدات ماهانه", "fa-solid fa-calendar-days", "Table", "full", null, 90),
        new("account-balances", "موجودی حساب‌های منتخب", "fa-solid fa-building-columns", "List", "md", "Report.Ledger", 95),
        new("accounting-counters", "شمارنده‌های حسابداری", "fa-solid fa-chart-column", "Kpi", "full", null, 100),
        new("account-balances", "موجودی حساب‌های منتخب", "fa-solid fa-wallet", "List", "md", "Report.Ledger", 105),
        new("system-stats", "آمار سیستم", "fa-solid fa-users-gear", "Kpi", "full", "User.View", 110)
    };

    public static async Task SeedAsync(ApplicationDbContext context)
    {
        foreach (var item in Defaults)
        {
            var definition = await context.DashboardWidgetDefinitions.IgnoreQueryFilters()
                .FirstOrDefaultAsync(x => x.Key == item.Key);
            if (definition == null)
                context.DashboardWidgetDefinitions.Add(new DashboardWidgetDefinition
                {
                    Key = item.Key, Title = item.Title, Icon = item.Icon,
                    OutputType = item.OutputType, DefaultSize = item.Size,
                    RequiredPermission = item.Permission, SortOrder = item.SortOrder, IsActive = true
                });
            else
            {
                definition.Title = item.Title;
                definition.Icon = item.Icon;
                definition.OutputType = item.OutputType;
                definition.DefaultSize = item.Size;
                definition.RequiredPermission = item.Permission;
                definition.SortOrder = item.SortOrder;
                definition.IsActive = true;
                definition.IsDeleted = false;
                definition.DeletedAt = null;
                definition.DeletedBy = null;
            }
        }
        await context.SaveChangesAsync();

        var definitions = await context.DashboardWidgetDefinitions.AsNoTracking()
            .Where(x => x.IsActive).ToListAsync();
        var tenantIds = await context.Tenants.AsNoTracking()
            .Where(x => x.IsActive).Select(x => x.Id).ToListAsync();

        foreach (var tenantId in tenantIds)
            await EnsureTenantAsync(context, tenantId, definitions);
    }

    public static Task EnsureTenantAsync(ApplicationDbContext context, int tenantId)
        => EnsureTenantAsync(context, tenantId, null);

    private static async Task EnsureTenantAsync(ApplicationDbContext context, int tenantId,
        List<DashboardWidgetDefinition>? definitions)
    {
        definitions ??= await context.DashboardWidgetDefinitions.AsNoTracking()
            .Where(x => x.IsActive).ToListAsync();
        var existingIds = await context.TenantDashboardWidgets.IgnoreQueryFilters()
            .Where(x => x.TenantId == tenantId).Select(x => x.WidgetDefinitionId).ToListAsync();
        foreach (var definition in definitions.Where(x => !existingIds.Contains(x.Id)))
            context.TenantDashboardWidgets.Add(new TenantDashboardWidget
            {
                TenantId = tenantId, WidgetDefinitionId = definition.Id,
                Size = definition.DefaultSize, SortOrder = definition.SortOrder, IsEnabled = true
            });
        await context.SaveChangesAsync();
    }
}
