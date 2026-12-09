using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using MyFirstCoreApp.Application.Common.Interfaces;
using MyFirstCoreApp.Areas.Accounting.ViewModels.LegacyAccountReconciliation;
using MyFirstCoreApp.Infrastructure.Persistence;

namespace MyFirstCoreApp.Areas.Accounting.Controllers;

[Area("Accounting")]
[Authorize]
public class LegacyAccountReconciliationController : Controller
{
    private readonly ApplicationDbContext _context;
    private readonly ICurrentTenant _currentTenant;

    public LegacyAccountReconciliationController(
        ApplicationDbContext context,
        ICurrentTenant currentTenant)
    {
        _context = context;
        _currentTenant = currentTenant;
    }

    [HttpGet]
    [Authorize(Policy = "Account.View")]
    public async Task<IActionResult> Index()
    {
        var tenantId = _currentTenant.TenantId;
        if (!tenantId.HasValue) return Forbid();

        // فقط حساب‌های قدیمیِ خارج از کدینگ جدید؛ این گزارش کاملاً خواندنی است.
        var accounts = await _context.Accounts
            .AsNoTracking()
            .Where(x => x.TenantId == tenantId.Value && x.LevelNumber == 0)
            .OrderBy(x => x.Code)
            .ThenBy(x => x.Name)
            .Select(x => new
            {
                x.Id,
                x.Code,
                x.Name,
                x.AccountType
            })
            .ToListAsync();

        var accountIds = accounts.Select(x => x.Id).ToArray();

        var movements = accountIds.Length == 0
            ? new List<LegacyAccountMovementViewModel>()
            : await _context.TransactionLines
                .AsNoTracking()
                .Where(x => x.TenantId == tenantId.Value
                    && accountIds.Contains(x.AccountId)
                    && x.Transaction.TenantId == tenantId.Value)
                .GroupBy(x => new
                {
                    x.AccountId,
                    x.Transaction.ReferenceType,
                    x.Transaction.IsPosted
                })
                .Select(g => new LegacyAccountMovementViewModel
                {
                    AccountId = g.Key.AccountId,
                    ReferenceType = g.Key.ReferenceType,
                    IsPosted = g.Key.IsPosted,
                    LineCount = g.Count(),
                    Debit = g.Sum(x => x.Debit),
                    Credit = g.Sum(x => x.Credit)
                })
                .ToListAsync();

        var movementsByAccount = movements
            .GroupBy(x => x.AccountId)
            .ToDictionary(x => x.Key, x => x.ToList());

        var model = new LegacyAccountReconciliationViewModel
        {
            TotalAccounts = accounts.Count,
            Rows = accounts.Select(account =>
            {
                var accountMovements = movementsByAccount.TryGetValue(account.Id, out var found)
                    ? found
                    : new List<LegacyAccountMovementViewModel>();

                foreach (var movement in accountMovements)
                    movement.ReferenceTypeName = GetReferenceTypeName(movement.ReferenceType);

                var posted = accountMovements.Where(x => x.IsPosted).ToList();

                return new LegacyAccountReconciliationRowViewModel
                {
                    Id = account.Id,
                    Code = account.Code,
                    Name = account.Name,
                    AccountTypeName = account.AccountType.ToString(),
                    Movements = accountMovements
                        .OrderBy(x => x.ReferenceTypeName)
                        .ThenByDescending(x => x.IsPosted)
                        .ToList(),
                    TotalLineCount = accountMovements.Sum(x => x.LineCount),
                    PostedLineCount = posted.Sum(x => x.LineCount),
                    DraftLineCount = accountMovements.Where(x => !x.IsPosted).Sum(x => x.LineCount),
                    PostedDebit = posted.Sum(x => x.Debit),
                    PostedCredit = posted.Sum(x => x.Credit)
                };
            }).ToList()
        };

        model.AccountsWithActivity = model.Rows.Count(x => x.TotalLineCount > 0);
        model.TotalLines = model.Rows.Sum(x => x.TotalLineCount);
        model.PostedDebit = model.Rows.Sum(x => x.PostedDebit);
        model.PostedCredit = model.Rows.Sum(x => x.PostedCredit);

        return View(model);
    }

    [HttpGet]
    [Authorize(Policy = "Account.View")]
    public async Task<IActionResult> Details(int id)
    {
        var tenantId = _currentTenant.TenantId;
        if (!tenantId.HasValue) return Forbid();

        var account = await _context.Accounts
            .AsNoTracking()
            .Where(x => x.Id == id && x.TenantId == tenantId.Value && x.LevelNumber == 0)
            .Select(x => new
            {
                x.Id,
                x.Code,
                x.Name,
                AccountTypeName = x.AccountType.ToString()
            })
            .FirstOrDefaultAsync();

        if (account == null) return NotFound();

        var lines = await _context.TransactionLines
            .AsNoTracking()
            .Where(x => x.TenantId == tenantId.Value
                && x.AccountId == id
                && x.Transaction.TenantId == tenantId.Value)
            .OrderBy(x => x.Transaction.Date)
            .ThenBy(x => x.Transaction.Number)
            .ThenBy(x => x.LineNumber)
            .Select(x => new LegacyAccountDocumentLineViewModel
            {
                TransactionId = x.TransactionId,
                TransactionNumber = x.Transaction.Number,
                TransactionDate = x.Transaction.Date,
                TransactionDescription = x.Transaction.Description,
                ReferenceType = x.Transaction.ReferenceType,
                IsPosted = x.Transaction.IsPosted,
                LineNumber = x.LineNumber,
                Debit = x.Debit,
                Credit = x.Credit,
                Description = x.Description,
                ContactName = x.Contact != null ? x.Contact.Name : null
            })
            .ToListAsync();

        var transactionIds = lines.Select(x => x.TransactionId).Distinct().ToArray();

        var counterpartLines = transactionIds.Length == 0
            ? new List<LegacyAccountCounterpartLineViewModel>()
            : await _context.TransactionLines
                .AsNoTracking()
                .Where(x => x.TenantId == tenantId.Value
                    && transactionIds.Contains(x.TransactionId)
                    && x.AccountId != id
                    && x.Transaction.TenantId == tenantId.Value)
                .Select(x => new LegacyAccountCounterpartLineViewModel
                {
                    TransactionId = x.TransactionId,
                    AccountCode = x.Account.Code,
                    AccountName = x.Account.Name,
                    Debit = x.Debit,
                    Credit = x.Credit,
                    ContactName = x.Contact != null ? x.Contact.Name : null
                })
                .ToListAsync();

        var counterpartGroups = counterpartLines
            .GroupBy(x => x.TransactionId)
            .ToDictionary(x => x.Key, x => x.ToList());

        foreach (var line in lines)
        {
            if (counterpartGroups.TryGetValue(line.TransactionId, out var related))
                line.Counterparts = related;
        }

        var model = new LegacyAccountReconciliationDetailsViewModel
        {
            AccountId = account.Id,
            AccountCode = account.Code,
            AccountName = account.Name,
            AccountTypeName = account.AccountTypeName,
            Lines = lines
        };

        return View(model);
    }

    private static string GetReferenceTypeName(string? referenceType) => referenceType switch
    {
        null or "" => "سند دستی / بدون مرجع",
        "Invoice" => "فاکتور",
        "Payment" => "دریافت یا پرداخت",
        "Cheque" => "چک",
        "OpeningBalance" => "تراز افتتاحیه",
        "ProjectExpense" => "هزینه پروژه",
        "ProjectExpensePayment" => "پرداخت هزینه پروژه",
        "BankAccountTransfer" => "انتقال بین حساب‌های بانکی",
        "BankFinancing" => "دریافت تسهیلات بانکی",
        "BankFinancingPayment" => "پرداخت قسط تسهیلات",
        "LoanGiven" => "وام پرداختی",
        "LoanGivenRepayment" => "بازپرداخت وام پرداختی",
        "LoanTaken" => "وام دریافتی",
        "LoanTakenRepayment" => "بازپرداخت وام دریافتی",
        _ => referenceType
    };
}
