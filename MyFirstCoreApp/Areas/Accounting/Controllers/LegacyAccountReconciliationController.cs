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
                var suggestion = GetMappingSuggestion(account.Name, account.AccountType.ToString());

                return new LegacyAccountReconciliationRowViewModel
                {
                    Id = account.Id,
                    Code = account.Code,
                    Name = account.Name,
                    AccountTypeName = account.AccountType.ToString(),
                    SuggestedCode = suggestion.Code,
                    SuggestedName = suggestion.Name,
                    SuggestionStatus = suggestion.Status,
                    SuggestionReason = suggestion.Reason,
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

    private static (string? Code, string? Name, string Status, string Reason) GetMappingSuggestion(string name, string accountType)
    {
        // پیشنهادها فقط راهنمای بررسی هستند؛ این صفحه هیچ گردش یا حسابی را جابه‌جا نمی‌کند.
        var exact = name.Trim() switch
        {
            "دریافتنی" => ("10302", "حساب‌های دریافتنی تجاری"),
            "اتومبیل" => ("80202", "هزینه تعمیر و نگهداری"),
            "درآمد فروش" => ("60101", "فروش کالا"),
            "خرید کالا" => ("80201", "خرید کالا"),
            "چک‌های دریافتنی" => ("10301", "اسناد دریافتنی تجاری"),
            "تخفیف فروش" => ("60103", "تخفیفات فروش"),
            "چک‌های پرداختنی" => ("30101", "اسناد پرداختنی تجاری"),
            "برگشت از فروش" => ("60102", "برگشت از فروش"),
            "برگشت از خرید" => ("80203", "برگشت از خرید"),
            "تخفیف خرید" => ("80204", "تخفیفات خرید"),
            "تراز افتتاحیه" => ("903", "تراز افتتاحیه"),
            _ => ((string?)null, (string?)null)
        };

        if (exact.Item1 != null)
            return (exact.Item1, exact.Item2, "پیشنهاد مشخص؛ نیازمند تأیید", "نام حساب با یک سرفصل استاندارد متناظر است؛ پیش از هر انتقالی، گردش‌ها و حساب‌های مقابل باید بررسی شوند.");

        if (name.Trim() == "پرداختنی")
            return (null, null, "ترکیبی؛ عدم نگاشت خودکار", "این حساب گردش فاکتور، چک، تسهیلات و هزینه را با هم دارد؛ باید بر اساس نوع سند و ماهیت شخصی/شرکتی تفکیک شود.");

        if (name.Trim() == "بانک")
            return ("1010101", "موجودی نزد بانک‌ها - ریالی", "پیشنهاد نگاشت با مالکیت شخصی", "۵ گردش از ۶ گردش مربوط به دریافت تسهیلات شخصی است. حساب بانکی باید شخصی باقی بماند؛ پرداخت ۵۰ میلیون هزینه پروژه باید جداگانه از منظر جاری مالک بررسی شود و نباید مالکیت کل حساب را شرکتی کند.");

        if (accountType == "Bank" || name.Contains("بانک", StringComparison.Ordinal))
            return (null, null, "حساب بانکی؛ بررسی مالکیت", "حساب‌های بانکی شخصی نباید به موجودی بانک شرکت منتقل شوند. مالکیت حساب و تفصیلی بانکی باید حفظ شود.");

        if (name.Trim() == "سود بانکی")
            return (null, null, "ماهیت نامشخص", "باید ریز گردش مشخص کند مبلغ درآمد سود سپرده است یا هزینه سود تسهیلات و کارمزد بانکی.");

        return (null, null, "نیازمند بررسی", "برای تعیین کد استاندارد، شرح گردش‌ها، حساب‌های مقابل و کاربرد حساب باید بررسی شود.");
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
