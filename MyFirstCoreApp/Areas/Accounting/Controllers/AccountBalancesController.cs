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
    public IActionResult Index(string? asOf = null, AccountingScope? scope = null)
    {
        var date = string.IsNullOrWhiteSpace(asOf)
            ? _timeProvider.Today()
            : PersianDate.TryParse(asOf, out var parsed) ? parsed : _timeProvider.Today();

        ViewBag.AsOf = PersianDate.Format(date);
        ViewBag.Scope = scope.HasValue && Enum.IsDefined(scope.Value) ? (int?)scope.Value : null;
        return View();
    }

    [HttpGet]
    [Authorize(Policy = "Report.Ledger")]
    public async Task<IActionResult> GetData(string? asOf = null, AccountingScope? scope = null)
    {
        var tenantId = _currentTenant.TenantId;
        if (!tenantId.HasValue) return Forbid();

        if (!PersianDate.TryParse(asOf, out var reportDate))
            return BadRequest(new { success = false, message = "تاریخ گزارش معتبر نیست." });

        if (scope.HasValue && !Enum.IsDefined(scope.Value))
            return BadRequest(new { success = false, message = "دامنه گزارش معتبر نیست." });

        var fiscalYearStart = await _context.FiscalYears
            .Where(x => x.TenantId == tenantId.Value && x.StartDate <= reportDate && x.EndDate >= reportDate)
            .Select(x => (DateOnly?)x.StartDate)
            .FirstOrDefaultAsync() ?? PersianDate.StartOfYear(reportDate);

        // فقط حساب‌های فعال شرکت در گزارش می‌آیند؛ گروه‌ها برای نمایش ساختار حفظ می‌شوند.
        var accounts = await _context.Accounts
            .AsNoTracking()
            .Where(a => a.TenantId == tenantId.Value && a.IsActive)
            .OrderBy(a => a.Code)
            .ThenBy(a => a.Name)
            .Select(a => new
            {
                a.Id,
                a.Name,
                a.Code,
                a.ParentId,
                a.LevelNumber,
                a.IsPostingAllowed,
                a.AccountType,
                CategoryName = a.AccountCategory.Name
            })
            .ToListAsync();

        var accountIds = accounts.Select(a => a.Id).ToArray();

        // داده‌ها فقط از اسناد قطعی و سطرهای فعال استخراج می‌شوند.
        // دامنه روی خود سطر سند اعمال می‌شود، نه روی حساب یا سرسند.
        var movements = await _context.TransactionLines
            .AsNoTracking()
            .Where(l => l.TenantId == tenantId.Value
                && accountIds.Contains(l.AccountId)
                && !l.IsDeleted
                && l.Transaction.TenantId == tenantId.Value
                && !l.Transaction.IsDeleted
                && l.Transaction.IsPosted
                && (!scope.HasValue || l.AccountingScope == scope.Value))
            .GroupBy(l => l.AccountId)
            .Select(g => new
            {
                AccountId = g.Key,
                OpeningBalance = g.Where(l => l.Transaction.Date < fiscalYearStart)
                    .Sum(l => (decimal?)(l.Debit - l.Credit)) ?? 0m,
                TotalDebit = g.Where(l => l.Transaction.Date >= fiscalYearStart && l.Transaction.Date <= reportDate)
                    .Sum(l => (decimal?)l.Debit) ?? 0m,
                TotalCredit = g.Where(l => l.Transaction.Date >= fiscalYearStart && l.Transaction.Date <= reportDate)
                    .Sum(l => (decimal?)l.Credit) ?? 0m
            })
            .ToListAsync();

        var movementByAccount = movements.ToDictionary(x => x.AccountId);
        var rowsById = accounts.ToDictionary(a => a.Id, a =>
        {
            movementByAccount.TryGetValue(a.Id, out var movement);

            // حساب‌های موقت درآمد، بهای تمام‌شده و هزینه در ابتدای سال مالی صفر می‌شوند.
            // برای حساب‌های قدیمیِ بدون کد، نوع حساب قبلی نقش پشتیبان دارد.
            var codeGroup = a.Code?.FirstOrDefault();
            var isTemporary = codeGroup is '6' or '7' or '8'
                || (a.LevelNumber == 0 && (a.AccountType == AccountType.Income || a.AccountType == AccountType.Expense));

            return new AccountBalanceRow
            {
                Id = a.Id,
                Name = a.Name,
                Code = a.Code,
                ParentId = a.ParentId,
                LevelNumber = a.LevelNumber,
                IsPostingAllowed = a.IsPostingAllowed,
                CategoryName = a.CategoryName,
                AccountTypeName = GetAccountTypeName(a.AccountType),
                OpeningBalance = isTemporary ? 0m : movement?.OpeningBalance ?? 0m,
                TotalDebit = movement?.TotalDebit ?? 0m,
                TotalCredit = movement?.TotalCredit ?? 0m
            };
        });

        // مانده فرزندان به والد منتقل می‌شود تا سرفصل‌های گروهی هم جمع زیرحساب‌ها را نشان دهند.
        // جمع کل گزارش فقط از ریشه‌ها محاسبه می‌شود؛ بنابراین گردش حساب‌ها دوباره‌شماری نمی‌شود.
        foreach (var row in rowsById.Values.OrderByDescending(x => x.LevelNumber).ThenByDescending(x => x.Id))
        {
            if (row.ParentId.HasValue && rowsById.TryGetValue(row.ParentId.Value, out var parent))
            {
                parent.OpeningBalance += row.OpeningBalance;
                parent.TotalDebit += row.TotalDebit;
                parent.TotalCredit += row.TotalCredit;
            }
        }

        var rows = rowsById.Values
            .Select(x =>
            {
                var closing = x.OpeningBalance + x.TotalDebit - x.TotalCredit;
                var isGroup = !x.IsPostingAllowed || rowsById.Values.Any(child => child.ParentId == x.Id);
                return new
                {
                    x.Id,
                    x.Name,
                    x.Code,
                    x.CategoryName,
                    x.AccountTypeName,
                    x.ParentId,
                    x.LevelNumber,
                    IsGroup = isGroup,
                    OpeningDebit = Math.Max(x.OpeningBalance, 0m),
                    OpeningCredit = Math.Max(-x.OpeningBalance, 0m),
                    x.TotalDebit,
                    x.TotalCredit,
                    ClosingDebit = Math.Max(closing, 0m),
                    ClosingCredit = Math.Max(-closing, 0m),
                    Balance = Math.Abs(closing),
                    BalanceSide = closing > 0 ? "بدهکار" : closing < 0 ? "بستانکار" : "تسویه"
                };
            })
            .OrderBy(x => x.Code == null ? 1 : 0)
            .ThenBy(x => x.Code)
            .ThenBy(x => x.Name)
            .ToList();

        var rootRows = rowsById.Values
            .Where(x => !x.ParentId.HasValue || !rowsById.ContainsKey(x.ParentId.Value))
            .ToList();

        var totalOpeningDebit = rootRows.Sum(x => Math.Max(x.OpeningBalance, 0m));
        var totalOpeningCredit = rootRows.Sum(x => Math.Max(-x.OpeningBalance, 0m));
        var totalDebit = rootRows.Sum(x => x.TotalDebit);
        var totalCredit = rootRows.Sum(x => x.TotalCredit);
        var totalClosingDebit = rootRows.Sum(x => Math.Max(x.OpeningBalance + x.TotalDebit - x.TotalCredit, 0m));
        var totalClosingCredit = rootRows.Sum(x => Math.Max(-(x.OpeningBalance + x.TotalDebit - x.TotalCredit), 0m));

        return Json(new
        {
            success = true,
            rows,
            count = rows.Count,
            postingAccountCount = rows.Count(x => !x.IsGroup),
            totalOpeningDebit,
            totalOpeningCredit,
            totalOpeningDebit,
            totalOpeningCredit,
            totalDebit,
            totalCredit,
            totalClosingDebit,
            totalClosingCredit,
            openingDifference = Math.Abs(totalOpeningDebit - totalOpeningCredit),
            movementDifference = Math.Abs(totalDebit - totalCredit),
            closingDifference = Math.Abs(totalClosingDebit - totalClosingCredit),
            isBalanced = totalOpeningDebit == totalOpeningCredit && totalDebit == totalCredit && totalClosingDebit == totalClosingCredit,
            asOf = PersianDate.Format(reportDate),
            fromDate = PersianDate.Format(fiscalYearStart),
            scope = scope.HasValue ? (int?)scope.Value : null
        });
    }

    private static string GetAccountTypeName(AccountType type) => type switch
    {
        AccountType.Bank => "بانکی",
        AccountType.Cash => "نقدی",
        AccountType.Receivable => "دریافتنی",
        AccountType.Payable => "پرداختنی",
        AccountType.Capital => "سرمایه",
        AccountType.Income => "درآمد",
        AccountType.Expense => "هزینه",
        _ => "عمومی"
    };

    private sealed class AccountBalanceRow
    {
        public int Id { get; set; }
        public string Name { get; set; } = string.Empty;
        public string? Code { get; set; }
        public int? ParentId { get; set; }
        public int LevelNumber { get; set; }
        public bool IsPostingAllowed { get; set; }
        public string CategoryName { get; set; } = string.Empty;
        public string AccountTypeName { get; set; } = string.Empty;
        public decimal OpeningBalance { get; set; }
        public decimal TotalDebit { get; set; }
        public decimal TotalCredit { get; set; }
    }
}
