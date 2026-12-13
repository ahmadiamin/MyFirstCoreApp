using System.Globalization;
using System.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using MyFirstCoreApp.Application.Common.Interfaces;
using MyFirstCoreApp.Application.Common.Utilities;
using MyFirstCoreApp.Application.Interfaces;
using MyFirstCoreApp.Areas.Accounting.ViewModels.Account;
using MyFirstCoreApp.Domain.Entities.Accounting;
using MyFirstCoreApp.Domain.Enums;
using MyFirstCoreApp.Infrastructure.Persistence;

namespace MyFirstCoreApp.Areas.Accounting.Controllers;

[Area("Accounting")]
[Authorize]
public class OpeningBalancesController : Controller
{
    private const string OpeningReferenceType = "OpeningBalance";

    private readonly ApplicationDbContext _context;
    private readonly ICurrentTenant _currentTenant;
    private readonly ITransactionService _transactionService;
    private readonly ISystemAccountService _systemAccountService;
    private readonly TimeProvider _timeProvider;

    public OpeningBalancesController(
        ApplicationDbContext context,
        ICurrentTenant currentTenant,
        ITransactionService transactionService,
        ISystemAccountService systemAccountService,
        TimeProvider timeProvider)
    {
        _context = context;
        _currentTenant = currentTenant;
        _transactionService = transactionService;
        _systemAccountService = systemAccountService;
        _timeProvider = timeProvider;
    }

    [HttpGet]
    [Authorize(Policy = "Transaction.Post")]
    public async Task<IActionResult> Index()
    {
        var tenantId = _currentTenant.TenantId;
        if (!tenantId.HasValue) return Forbid();

        var opening = await _context.Transactions
            .Include(x => x.Lines)
            .FirstOrDefaultAsync(x => x.TenantId == tenantId.Value
                && x.ReferenceType == OpeningReferenceType
                && x.ReferenceId == tenantId.Value);

        var today = _timeProvider.Today();
        var fiscalYearStart = await _context.FiscalYears
            .Where(x => x.TenantId == tenantId.Value && x.StartDate <= today && x.EndDate >= today)
            .Select(x => (DateOnly?)x.StartDate)
            .FirstOrDefaultAsync();

        var model = new OpeningBalancesViewModel
        {
            OpeningDate = PersianDate.Format(opening?.Date ?? fiscalYearStart ?? PersianDate.StartOfYear(today)),
            HasExistingOpening = opening != null
        };

        var existingLines = opening?.Lines
            .GroupBy(x => x.AccountId)
            .ToDictionary(
                x => x.Key,
                x => (Debit: x.Sum(y => y.Debit), Credit: x.Sum(y => y.Credit)))
            ?? new Dictionary<int, (decimal Debit, decimal Credit)>();

        var openingAccountId = await GetOpeningAccountIdAsync(tenantId.Value);
        model.Rows = await _context.Accounts
            .Where(x => x.TenantId == tenantId.Value
                && (!openingAccountId.HasValue || x.Id != openingAccountId.Value))
            .OrderBy(x => x.AccountCategory.SortOrder)
            .ThenBy(x => x.Code)
            .ThenBy(x => x.Name)
            .Select(x => new OpeningBalanceRowViewModel
            {
                AccountId = x.Id,
                AccountName = x.Name,
                AccountCode = x.Code,
                AccountTypeName = GetAccountTypeName(x.AccountType)
            })
            .ToListAsync();

        foreach (var row in model.Rows)
        {
            if (existingLines.TryGetValue(row.AccountId, out var line))
            {
                row.AmountText = (line.Debit + line.Credit).ToString("0", CultureInfo.InvariantCulture);
                row.IsDebit = line.Debit > 0;
            }
        }

        return View(model);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Policy = "Transaction.Post")]
    public async Task<IActionResult> Save(OpeningBalancesViewModel model)
    {
        var tenantId = _currentTenant.TenantId;
        if (!tenantId.HasValue) return Forbid();

        if (!PersianDate.TryParse(model.OpeningDate, out var openingDate))
            ModelState.AddModelError(nameof(model.OpeningDate), "تاریخ افتتاحیه معتبر نیست.");

        var normalizedRows = new List<(int AccountId, decimal Amount, bool IsDebit)>();
        foreach (var row in model.Rows ?? new())
        {
            var text = PersianDate.NormalizeDigits(row.AmountText ?? string.Empty)
                .Replace(",", "").Replace("٬", "").Replace("،", "").Replace(" ", "");

            if (!decimal.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var amount) ||
                amount < 0 || decimal.Truncate(amount) != amount)
            {
                ModelState.AddModelError(string.Empty, $"مبلغ حساب «{row.AccountName}» نامعتبر است. مبلغ باید عدد صحیح و غیرمنفی باشد.");
                continue;
            }

            normalizedRows.Add((row.AccountId, amount, row.IsDebit));
        }

        if (normalizedRows.GroupBy(x => x.AccountId).Any(x => x.Count() > 1))
            ModelState.AddModelError(string.Empty, "حساب تکراری در اطلاعات افتتاحیه وجود دارد.");

        var accountIds = normalizedRows.Select(x => x.AccountId).Distinct().ToList();
        var openingAccountId = await GetOpeningAccountIdAsync(tenantId.Value);
        var validAccountIds = await _context.Accounts
            .Where(x => x.TenantId == tenantId.Value
                && (!openingAccountId.HasValue || x.Id != openingAccountId.Value)
                && accountIds.Contains(x.Id))
            .Select(x => x.Id)
            .ToListAsync();

        if (validAccountIds.Count != accountIds.Count)
            ModelState.AddModelError(string.Empty, "یک یا چند حساب انتخاب‌شده معتبر نیست.");

        if (!ModelState.IsValid)
        {
            await RebuildRowsAsync(model, tenantId.Value);
            return View("Index", model);
        }

        await using var dbTransaction = await _context.Database.BeginTransactionAsync(IsolationLevel.Serializable);
        try
        {
            var existingOpenings = await _context.Transactions
                .Where(x => x.TenantId == tenantId.Value
                    && x.ReferenceType == OpeningReferenceType
                    && x.ReferenceId == tenantId.Value)
                .ToListAsync();

            foreach (var existing in existingOpenings)
                await _transactionService.DeleteAsync(existing.Id, tenantId.Value);

            var entries = normalizedRows.Where(x => x.Amount > 0).ToList();
            if (entries.Count > 0)
            {
                var openingAccount = await _systemAccountService.GetRequiredAsync(tenantId.Value, SystemAccountKey.OpeningBalance);

                var lines = entries.Select(x => new TransactionLine
                {
                    AccountId = x.AccountId,
                    Debit = x.IsDebit ? x.Amount : 0,
                    Credit = x.IsDebit ? 0 : x.Amount,
                    Description = "مانده افتتاحیه"
                }).ToList();

                var netDebit = lines.Sum(x => x.Debit) - lines.Sum(x => x.Credit);
                if (netDebit > 0)
                {
                    lines.Add(new TransactionLine
                    {
                        AccountId = openingAccount.Id,
                        Credit = netDebit,
                        Description = "طرف مقابل تراز افتتاحیه"
                    });
                }
                else if (netDebit < 0)
                {
                    lines.Add(new TransactionLine
                    {
                        AccountId = openingAccount.Id,
                        Debit = -netDebit,
                        Description = "طرف مقابل تراز افتتاحیه"
                    });
                }

                if (lines.Count < 2)
                    throw new InvalidOperationException("برای ثبت افتتاحیه حداقل دو سطر لازم است.");

                var transaction = await _transactionService.CreateAsync(new Transaction
                {
                    TenantId = tenantId.Value,
                    Date = openingDate,
                    Description = "سند افتتاحیه مانده حساب‌ها",
                    Reference = "افتتاحیه شرکت",
                    ReferenceType = OpeningReferenceType,
                    ReferenceId = tenantId.Value,
                    TransactionType = (int)TransactionType.Opening,
                    Lines = lines
                });

                await _transactionService.PostAsync(transaction.Id, tenantId.Value);
            }

            await dbTransaction.CommitAsync();
            TempData["Success"] = entries.Count == 0
                ? "مانده‌های افتتاحیه پاک شدند."
                : "سند افتتاحیه با موفقیت ثبت و قطعی شد.";
            return RedirectToAction(nameof(Index));
        }
        catch (Exception ex) when (ex is InvalidOperationException or DbUpdateException)
        {
            await dbTransaction.RollbackAsync();
            ModelState.AddModelError(string.Empty, ex.Message);
            await RebuildRowsAsync(model, tenantId.Value);
            return View("Index", model);
        }
    }

    private async Task RebuildRowsAsync(OpeningBalancesViewModel model, int tenantId)
    {
        var values = (model.Rows ?? new())
            .GroupBy(x => x.AccountId)
            .ToDictionary(x => x.Key, x => x.First());
        var openingAccountId = await GetOpeningAccountIdAsync(tenantId);
        model.Rows = await _context.Accounts
            .Where(x => x.TenantId == tenantId
                && (!openingAccountId.HasValue || x.Id != openingAccountId.Value))
            .OrderBy(x => x.AccountCategory.SortOrder).ThenBy(x => x.Code).ThenBy(x => x.Name)
            .Select(x => new OpeningBalanceRowViewModel
            {
                AccountId = x.Id,
                AccountName = x.Name,
                AccountCode = x.Code,
                AccountTypeName = GetAccountTypeName(x.AccountType)
            })
            .ToListAsync();

        foreach (var row in model.Rows)
        {
            if (values.TryGetValue(row.AccountId, out var value))
            {
                row.AmountText = value.AmountText;
                row.IsDebit = value.IsDebit;
            }
        }
    }

    private Task<int?> GetOpeningAccountIdAsync(int tenantId)
        => _context.SystemAccountMappings
            .Where(x => x.TenantId == tenantId && x.Key == SystemAccountKey.OpeningBalance)
            .Select(x => (int?)x.AccountId)
            .SingleOrDefaultAsync();

    private static string GetAccountTypeName(AccountType type) => type switch
    {
        AccountType.Bank => "بانکی",
        AccountType.Cash => "نقدی",
        AccountType.Receivable => "دریافتنی",
        AccountType.Payable => "پرداختنی",
        AccountType.Capital => "سرمایه",
        AccountType.Income => "درآمد",
        AccountType.Expense => "هزینه",
        AccountType.Contra => "واسط",
        _ => "-"
    };
}
