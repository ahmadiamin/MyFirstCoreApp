using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using MyFirstCoreApp.Application.Common.Interfaces;
using MyFirstCoreApp.Application.Common.Utilities;
using MyFirstCoreApp.Domain.Enums;
using MyFirstCoreApp.Infrastructure.Persistence;

namespace MyFirstCoreApp.Areas.Accounting.Controllers;

[Area("Accounting")]
[Authorize]
public class AccountBalancesController : Controller
{
    private readonly ApplicationDbContext _context;
    private readonly ICurrentTenant _currentTenant;
    private readonly TimeProvider _timeProvider;

    public AccountBalancesController(
        ApplicationDbContext context,
        ICurrentTenant currentTenant,
        TimeProvider timeProvider)
    {
        _context = context;
        _currentTenant = currentTenant;
        _timeProvider = timeProvider;
    }

    [HttpGet]
    [Authorize(Policy = "Report.Ledger")]
    public IActionResult Index(string? asOf = null)
    {
        var date = string.IsNullOrWhiteSpace(asOf)
            ? _timeProvider.Today()
            : PersianDate.TryParse(asOf, out var parsed) ? parsed : _timeProvider.Today();

        ViewBag.AsOf = PersianDate.Format(date);
        return View();
    }

    [HttpGet]
    [Authorize(Policy = "Report.Ledger")]
    public async Task<IActionResult> GetData(string? asOf = null)
    {
        var tenantId = _currentTenant.TenantId;
        if (!tenantId.HasValue) return Forbid();

        if (!PersianDate.TryParse(asOf, out var reportDate))
            return BadRequest(new { success = false, message = "تاریخ گزارش معتبر نیست." });

        var fiscalYearStart = await _context.FiscalYears
            .Where(x => x.TenantId == tenantId.Value && x.StartDate <= reportDate && x.EndDate >= reportDate)
            .Select(x => (DateOnly?)x.StartDate)
            .FirstOrDefaultAsync() ?? PersianDate.StartOfYear(reportDate);

        var rows = await _context.Accounts
            .Where(a => a.TenantId == tenantId.Value)
            .OrderBy(a => a.AccountCategory.SortOrder)
            .ThenBy(a => a.Code)
            .ThenBy(a => a.Name)
            .Select(a => new
            {
                id = a.Id,
                name = a.Name,
                code = a.Code,
                categoryName = a.AccountCategory.Name,
                accountType = (int)a.AccountType,
                accountTypeName = a.AccountType == AccountType.Bank ? "بانکی"
                    : a.AccountType == AccountType.Cash ? "نقدی"
                    : a.AccountType == AccountType.Receivable ? "دریافتنی"
                    : a.AccountType == AccountType.Payable ? "پرداختنی"
                    : a.AccountType == AccountType.Capital ? "سرمایه"
                    : a.AccountType == AccountType.Income ? "درآمد"
                    : a.AccountType == AccountType.Expense ? "هزینه"
                    : "واسط",
                openingBalance = a.AccountType == AccountType.Income || a.AccountType == AccountType.Expense
                    ? 0
                    : _context.TransactionLines
                        .Where(l => l.TenantId == tenantId.Value
                            && l.AccountId == a.Id
                            && l.Transaction.TenantId == tenantId.Value
                            && l.Transaction.IsPosted
                            && l.Transaction.Date < fiscalYearStart)
                        .Sum(l => (decimal?)(l.Debit - l.Credit)) ?? 0,
                totalDebit = _context.TransactionLines
                    .Where(l => l.TenantId == tenantId.Value
                        && l.AccountId == a.Id
                        && l.Transaction.TenantId == tenantId.Value
                        && l.Transaction.IsPosted
                        && l.Transaction.Date >= fiscalYearStart
                        && l.Transaction.Date <= reportDate)
                    .Sum(l => (decimal?)l.Debit) ?? 0,
                totalCredit = _context.TransactionLines
                    .Where(l => l.TenantId == tenantId.Value
                        && l.AccountId == a.Id
                        && l.Transaction.TenantId == tenantId.Value
                        && l.Transaction.IsPosted
                        && l.Transaction.Date >= fiscalYearStart
                        && l.Transaction.Date <= reportDate)
                    .Sum(l => (decimal?)l.Credit) ?? 0
            })
            .ToListAsync();

        var result = rows.Select(x => new
        {
            x.id,
            x.name,
            x.code,
            x.categoryName,
            x.accountTypeName,
            x.openingBalance,
            x.totalDebit,
            x.totalCredit,
            closingBalance = x.openingBalance + x.totalDebit - x.totalCredit,
            balance = Math.Abs(x.openingBalance + x.totalDebit - x.totalCredit),
            balanceSide = x.openingBalance + x.totalDebit > x.totalCredit ? "بدهکار"
                : x.openingBalance + x.totalDebit < x.totalCredit ? "بستانکار" : "تسویه"
        }).ToList();

        return Json(new
        {
            success = true,
            rows = result,
            count = result.Count,
            totalDebit = result.Sum(x => x.totalDebit),
            totalCredit = result.Sum(x => x.totalCredit),
            asOf = PersianDate.Format(reportDate),
            fromDate = PersianDate.Format(fiscalYearStart)
        });
    }
}
