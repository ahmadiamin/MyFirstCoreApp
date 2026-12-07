
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using MyFirstCoreApp.Application.Common.Interfaces;
using MyFirstCoreApp.Application.Common.Utilities;
using MyFirstCoreApp.Areas.Projects.ViewModels.Project;
using MyFirstCoreApp.Domain.Enums;
using MyFirstCoreApp.Infrastructure.Persistence;

namespace MyFirstCoreApp.Areas.Projects.Controllers;

[Area("Projects"), Authorize(Policy = "Project.Report.View")]
public sealed class ProjectReportsController : Controller
{
    private readonly ApplicationDbContext _db;
    private readonly ICurrentTenant _tenant;
    private readonly TimeProvider _timeProvider;

    public ProjectReportsController(
        ApplicationDbContext db,
        ICurrentTenant tenant,
        TimeProvider timeProvider)
    {
        _db = db;
        _tenant = tenant;
        _timeProvider = timeProvider;
    }


    [Authorize(Policy = "Project.Report.View")]
    public async Task<IActionResult> Financial(int id)
    {
        if (!_tenant.TenantId.HasValue)
            return Forbid();

        var tenantId = _tenant.TenantId.Value;
        var project = await _db.Projects.AsNoTracking()
            .Where(x => x.Id == id && x.TenantId == tenantId)
            .Select(x => new { x.Id, x.Title, x.Code, x.Status })
            .FirstOrDefaultAsync();

        if (project is null)
            return NotFound();

        // ردیف به پروژه‌ی خودش منتسب است؛ در غیر این صورت پروژه‌ی سربرگ فاکتور ملاک است.
        var invoiceLines = await _db.InvoiceItems
            .AsNoTracking()
            .Where(x =>
                x.TenantId == tenantId &&
                x.Invoice.TenantId == tenantId &&
                x.Invoice.Status == InvoiceStatus.Posted &&
                (
                    (x.ProjectId == id && x.Project != null && x.Project.TenantId == tenantId) ||
                    (!x.ProjectId.HasValue && x.Invoice.ProjectId == id &&
                     x.Invoice.Project != null && x.Invoice.Project.TenantId == tenantId)
                ))
            .Select(x => new
            {
                InvoiceId = x.InvoiceId,
                x.Invoice.Number,
                x.Invoice.Date,
                x.Invoice.InvoiceType,
                x.Invoice.PaidAmount,
                x.Invoice.TotalAmount,
                x.Invoice.DiscountAmount,
                x.Invoice.SettlementDiscount,
                InvoiceLineTotal = x.Invoice.Items.Sum(i => (decimal?)i.LineTotal) ?? 0m,
                x.LineTotal
            })
            .ToListAsync();

        var invoiceRows = invoiceLines
            .GroupBy(x => new
            {
                x.InvoiceId, x.Number, x.Date, x.InvoiceType,
                x.PaidAmount, x.TotalAmount, x.DiscountAmount,
                x.SettlementDiscount, x.InvoiceLineTotal
            })
            .Select(group =>
            {
                var projectLineTotal = group.Sum(x => x.LineTotal);
                var allocationRatio = group.Key.InvoiceLineTotal > 0
                    ? projectLineTotal / group.Key.InvoiceLineTotal
                    : 0m;
                // TotalAmount already includes ordinary invoice discounts.
                // SettlementDiscount is a separate final discount and must reduce project revenue/cost.
                var allocatedTotal = group.Key.TotalAmount * allocationRatio;
                var allocatedInvoiceDiscount = group.Key.DiscountAmount * allocationRatio;
                var allocatedSettlementDiscount = group.Key.SettlementDiscount * allocationRatio;
                var allocatedPaid = group.Key.PaidAmount * allocationRatio;
                var sign = group.Key.InvoiceType switch
                {
                    InvoiceType.Sale or InvoiceType.Purchase => 1m,
                    InvoiceType.SalesReturn or InvoiceType.PurchaseReturn => -1m,
                    _ => 0m
                };

                return new ProjectFinancialInvoiceRow
                {
                    InvoiceId = group.Key.InvoiceId,
                    Number = group.Key.Number,
                    Date = group.Key.Date,
                    Type = group.Key.InvoiceType,
                    Amount = allocatedTotal * sign,
                    InvoiceDiscountAmount = allocatedInvoiceDiscount * sign,
                    SettlementDiscount = allocatedSettlementDiscount * sign,
                    PaidAmount = allocatedPaid * sign
                };
            })
            .Where(x => x.Type is InvoiceType.Sale or InvoiceType.SalesReturn or
                                   InvoiceType.Purchase or InvoiceType.PurchaseReturn)
            .OrderByDescending(x => x.Date)
            .ThenByDescending(x => x.Number)
            .ToList();

        var expenses = await _db.ProjectExpenses
            .AsNoTracking()
            .Where(x => x.TenantId == tenantId &&
                        x.ProjectId == id &&
                        x.IsPosted &&
                        x.Project != null &&
                        x.Project.TenantId == tenantId)
            .OrderByDescending(x => x.Date)
            .ThenByDescending(x => x.Number)
            .Select(x => new ProjectFinancialExpenseRow
            {
                ExpenseId = x.Id,
                Number = x.Number,
                Date = x.Date,
                Description = x.Description,
                Amount = x.Amount,
                PaidAmount = x.Payments
                    .Where(p => p.TenantId == tenantId)
                    .Sum(p => (decimal?)p.Amount) ?? 0m
            })
            .ToListAsync();

        return View(new ProjectFinancialDetailsViewModel
        {
            ProjectId = project.Id,
            ProjectTitle = project.Title,
            ProjectCode = project.Code,
            Status = project.Status,
            Invoices = invoiceRows,
            Expenses = expenses
        });
    }

    public async Task<IActionResult> Index()
    {
        if (!_tenant.TenantId.HasValue)
            return Forbid();

        var tenantId = _tenant.TenantId.Value;
        var today = _timeProvider.Today();

        // پروژه‌های مستأجر جاری
        var projects = await _db.Projects
            .AsNoTracking()
            .Where(x => x.TenantId == tenantId)
            .Select(x => new ProjectFinancialReportRow
            {
                ProjectId = x.Id,
                Title = x.Title,
                Status = x.Status
            })
            .ToListAsync();

        // دسترسی سریع به پروژه‌ها برای تجمیع مبالغ
        var projectLookup = projects.ToDictionary(x => x.ProjectId);

        // فقط ردیف فاکتورهای قطعی و متعلق به مستأجر جاری محاسبه می‌شوند.
        // در صورت نبود پروژه در ردیف، پروژه سربرگ فاکتور ملاک است.
        var invoiceLines = await _db.InvoiceItems
            .AsNoTracking()
            .Where(x =>
                x.TenantId == tenantId &&
                x.Invoice.TenantId == tenantId &&
                x.Invoice.Status == InvoiceStatus.Posted &&
                (x.ProjectId.HasValue || x.Invoice.ProjectId.HasValue) &&
                (
                    !x.ProjectId.HasValue ||
                    (x.Project != null && x.Project.TenantId == tenantId)
                ) &&
                (
                    x.ProjectId.HasValue ||
                    (x.Invoice.Project != null && x.Invoice.Project.TenantId == tenantId)
                ))
            .Select(x => new
            {
                ProjectId = x.ProjectId ?? x.Invoice.ProjectId!.Value,
                InvoiceId = x.InvoiceId,
                x.Invoice.InvoiceType,
                x.Invoice.TotalAmount,
                x.Invoice.SettlementDiscount,
                InvoiceLineTotal = x.Invoice.Items.Sum(i => (decimal?)i.LineTotal) ?? 0m,
                x.LineTotal
            })
            .ToListAsync();

        foreach (var invoiceProjectGroup in invoiceLines.GroupBy(x => new
                 {
                     x.ProjectId,
                     x.InvoiceId,
                     x.InvoiceType,
                     x.TotalAmount,
                     x.SettlementDiscount,
                     x.InvoiceLineTotal
                 }))
        {
            if (!projectLookup.TryGetValue(invoiceProjectGroup.Key.ProjectId, out var project))
                continue;

            var projectLineTotal = invoiceProjectGroup.Sum(x => x.LineTotal);
            var allocationRatio = invoiceProjectGroup.Key.InvoiceLineTotal > 0
                ? projectLineTotal / invoiceProjectGroup.Key.InvoiceLineTotal
                : 0m;
            var projectNetAmount =
                (invoiceProjectGroup.Key.TotalAmount - invoiceProjectGroup.Key.SettlementDiscount) *
                allocationRatio;

            switch (invoiceProjectGroup.Key.InvoiceType)
            {
                case InvoiceType.Sale:
                    project.Sales += projectNetAmount;
                    break;

                case InvoiceType.SalesReturn:
                    project.Sales -= projectNetAmount;
                    break;

                case InvoiceType.Purchase:
                    project.Purchases += projectNetAmount;
                    break;

                case InvoiceType.PurchaseReturn:
                    project.Purchases -= projectNetAmount;
                    break;
            }
        }

        // هزینه‌های قطعی پروژه‌های مستأجر جاری
        var expenses = await _db.ProjectExpenses
            .AsNoTracking()
            .Where(x =>
                x.TenantId == tenantId &&
                x.ProjectId.HasValue &&
                x.Project != null &&
                x.Project.TenantId == tenantId &&
                x.IsPosted)
            .GroupBy(x => x.ProjectId!.Value)
            .Select(g => new
            {
                ProjectId = g.Key,
                Amount = g.Sum(x => x.Amount)
            })
            .ToListAsync();

        foreach (var expense in expenses)
        {
            if (projectLookup.TryGetValue(expense.ProjectId, out var project))
                project.Expenses = expense.Amount;
        }

        // مراحل عقب‌افتاده پروژه‌های مستأجر جاری
        var delayedStages = await _db.ProjectStages
            .AsNoTracking()
            .Where(x =>
                x.TenantId == tenantId &&
                x.Project.TenantId == tenantId &&
                x.PlannedEndDate.HasValue &&
                x.PlannedEndDate.Value < today &&
                x.Status != ProjectStageStatus.Completed &&
                x.Status != ProjectStageStatus.Skipped &&
                x.Status != ProjectStageStatus.Cancelled)
            .Select(x => new ProjectStageDelayReportRow
            {
                ProjectId = x.ProjectId,
                ProjectTitle = x.Project.Title,
                StageTitle = x.Title,
                PlannedEndDate = x.PlannedEndDate!.Value,
                Status = x.Status,
                WaitingReason = x.WaitingReason
            })
            .OrderBy(x => x.PlannedEndDate)
            .ToListAsync();

        foreach (var stage in delayedStages)
        {
            stage.DelayDays = today.DayNumber - stage.PlannedEndDate.DayNumber;
        }

        // پروژه‌های متوقف‌شده
        var onHoldProjects = await _db.Projects
            .AsNoTracking()
            .Where(x =>
                x.TenantId == tenantId &&
                x.Status == ProjectStatus.OnHold)
            .OrderBy(x => x.PlannedEndDate)
            .Select(x => new ProjectOnHoldReportRow
            {
                ProjectId = x.Id,
                Title = x.Title,
                HoldReason = x.HoldReason,
                PlannedEndDate = x.PlannedEndDate
            })
            .ToListAsync();

        // مراحل تخصیص‌یافته به کارکنان پروژه‌های مستأجر جاری
        var stageAssignments = await _db.ProjectStages
            .AsNoTracking()
            .Where(x =>
                x.TenantId == tenantId &&
                x.Project.TenantId == tenantId &&
                x.AssignedUserTenantId.HasValue)
            .Select(x => new
            {
                x.AssignedUserTenantId,
                x.Status,
                x.PlannedEndDate
            })
            .ToListAsync();

        var userTenantIds = stageAssignments
            .Select(x => x.AssignedUserTenantId!.Value)
            .Distinct()
            .ToList();

        // دریافت مشخصات کارکنان عضو همین مستأجر
        var employees = await (
            from membership in _db.UserTenants.AsNoTracking()
            join user in _db.Users.AsNoTracking()
                on membership.UserId equals user.Id
            where membership.TenantId == tenantId &&
                  userTenantIds.Contains(membership.Id)
            select new
            {
                membership.Id,
                Name = (membership.FirstName ?? "") + " " +
                       (membership.LastName ?? ""),
                user.FullName
            })
            .ToListAsync();

        var employeeLookup = employees.ToDictionary(x => x.Id);

        // گزارش عملکرد کارکنان
        var employeeRows = stageAssignments
            .GroupBy(x => x.AssignedUserTenantId!.Value)
            .Select(group =>
            {
                employeeLookup.TryGetValue(group.Key, out var employee);

                return new ProjectEmployeePerformanceRow
                {
                    EmployeeName = string.IsNullOrWhiteSpace(employee?.Name)
                        ? employee?.FullName ?? "کاربر"
                        : employee.Name.Trim(),

                    AssignedStageCount = group.Count(),

                    CompletedStageCount = group.Count(x =>
                        x.Status == ProjectStageStatus.Completed),

                    WaitingStageCount = group.Count(x =>
                        x.Status == ProjectStageStatus.Waiting),

                    DelayedStageCount = group.Count(x =>
                        x.PlannedEndDate.HasValue &&
                        x.PlannedEndDate.Value < today &&
                        x.Status != ProjectStageStatus.Completed &&
                        x.Status != ProjectStageStatus.Skipped &&
                        x.Status != ProjectStageStatus.Cancelled)
                };
            })
            .OrderByDescending(x => x.CompletedStageCount)
            .ThenBy(x => x.EmployeeName)
            .ToList();

        // ساخت مدل نهایی گزارش
        var model = new ProjectManagementReportViewModel
        {
            AsOfDate = today,

            TotalSales = projects.Sum(x => x.Sales),
            TotalPurchases = projects.Sum(x => x.Purchases),
            TotalExpenses = projects.Sum(x => x.Expenses),

            ActiveProjectCount = projects.Count(x =>
                x.Status == ProjectStatus.Active),

            OnHoldProjectCount = projects.Count(x =>
                x.Status == ProjectStatus.OnHold),

            DelayedStageCount = delayedStages.Count,

            Projects = projects
                .OrderBy(x => x.Title)
                .ToList(),

            OnHoldProjects = onHoldProjects,
            DelayedStages = delayedStages,
            Employees = employeeRows
        };

        return View(model);
    }
}