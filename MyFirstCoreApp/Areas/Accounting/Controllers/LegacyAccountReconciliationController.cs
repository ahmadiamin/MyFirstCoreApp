using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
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
    private readonly ILogger<LegacyAccountReconciliationController> _logger;

    public LegacyAccountReconciliationController(
        ApplicationDbContext context,
        ICurrentTenant currentTenant,
        ILogger<LegacyAccountReconciliationController> logger)
    {
        _context = context;
        _currentTenant = currentTenant;
        _logger = logger;
    }

    [HttpGet]
    [Authorize(Policy = "Account.View")]
    public async Task<IActionResult> Index()
    {
        var tenantId = _currentTenant.TenantId;
        if (!tenantId.HasValue) return Forbid();

        // گزارش ممیزی: تمام حساب‌های سطح صفر، همه حساب‌های حذف نرم‌شده و نام‌های شناخته‌شده قدیمی؛ فقط شرکت فعال.
        var accounts = await _context.SetIncludingDeleted<MyFirstCoreApp.Domain.Entities.Accounting.Account>()
            .AsNoTracking()
            .Where(x => x.TenantId == tenantId.Value
                && (x.LevelNumber == 0 || x.IsDeleted || LegacyAuditAccountNames.Contains(x.Name)))
            .OrderBy(x => x.IsDeleted)
            .ThenBy(x => x.LevelNumber)
            .ThenBy(x => x.Code)
            .ThenBy(x => x.Name)
            .Select(x => new
            {
                x.Id,
                x.Code,
                x.Name,
                x.AccountType,
                x.LevelNumber,
                x.IsDeleted,
                x.IsActive
            })
            .ToListAsync();

        var accountIds = accounts.Select(x => x.Id).ToArray();
        var movements = new List<LegacyAccountMovementViewModel>();

        if (accountIds.Length > 0)
        {
            // هر سه موجودیت با فیلترهای حذف نرم کنار گذاشته می‌شوند؛ TenantId در هر دو طرف join صریح است.
            movements = await _context.SetIncludingDeleted<MyFirstCoreApp.Domain.Entities.Accounting.TransactionLine>()
                .AsNoTracking()
                .Where(x => x.TenantId == tenantId.Value && accountIds.Contains(x.AccountId))
                .Join(
                    _context.SetIncludingDeleted<MyFirstCoreApp.Domain.Entities.Accounting.Transaction>()
                        .AsNoTracking()
                        .Where(x => x.TenantId == tenantId.Value),
                    line => line.TransactionId,
                    transaction => transaction.Id,
                    (line, transaction) => new { Line = line, Transaction = transaction })
                .GroupBy(x => new
                {
                    x.Line.AccountId,
                    x.Transaction.ReferenceType,
                    x.Transaction.IsPosted,
                    LineIsDeleted = x.Line.IsDeleted,
                    TransactionIsDeleted = x.Transaction.IsDeleted
                })
                .Select(g => new LegacyAccountMovementViewModel
                {
                    AccountId = g.Key.AccountId,
                    ReferenceType = g.Key.ReferenceType,
                    IsPosted = g.Key.IsPosted,
                    IsLineDeleted = g.Key.LineIsDeleted,
                    IsTransactionDeleted = g.Key.TransactionIsDeleted,
                    LineCount = g.Count(),
                    Debit = g.Sum(x => x.Line.Debit),
                    Credit = g.Sum(x => x.Line.Credit)
                })
                .ToListAsync();
        }

        var referencesByAccount = await GetOperationalReferenceSummaryAsync(tenantId.Value, accountIds);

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

                var activeMovements = accountMovements
                    .Where(x => !x.IsLineDeleted && !x.IsTransactionDeleted)
                    .ToList();
                var posted = activeMovements.Where(x => x.IsPosted).ToList();
                var referenceInfo = referencesByAccount.TryGetValue(account.Id, out var refs)
                    ? refs
                    : (Count: 0, Summary: "ارجاع عملیاتی پیدا نشد");
                var suggestion = GetMappingSuggestion(account.Name, account.AccountType.ToString());

                return new LegacyAccountReconciliationRowViewModel
                {
                    Id = account.Id,
                    Code = account.Code,
                    Name = account.Name,
                    AccountTypeName = account.AccountType.ToString(),
                    LevelNumber = account.LevelNumber,
                    IsDeleted = account.IsDeleted,
                    IsActive = account.IsActive,
                    AccountStatusName = account.IsDeleted ? "حذف نرم‌شده" : account.IsActive ? "فعال" : "غیرفعال",
                    SuggestedCode = suggestion.Code,
                    SuggestedName = suggestion.Name,
                    SuggestionStatus = suggestion.Status,
                    SuggestionReason = suggestion.Reason,
                    Movements = accountMovements
                        .OrderBy(x => x.ReferenceTypeName)
                        .ThenByDescending(x => x.IsPosted)
                        .ThenBy(x => x.IsLineDeleted)
                        .ToList(),
                    TotalLineCount = accountMovements.Sum(x => x.LineCount),
                    PostedLineCount = posted.Sum(x => x.LineCount),
                    DraftLineCount = activeMovements.Where(x => !x.IsPosted).Sum(x => x.LineCount),
                    DeletedLineCount = accountMovements.Where(x => x.IsLineDeleted).Sum(x => x.LineCount),
                    DeletedTransactionLineCount = accountMovements.Where(x => x.IsTransactionDeleted && !x.IsLineDeleted).Sum(x => x.LineCount),
                    PostedDebit = posted.Sum(x => x.Debit),
                    PostedCredit = posted.Sum(x => x.Credit),
                    OperationalReferenceCount = referenceInfo.Count,
                    OperationalReferenceSummary = referenceInfo.Summary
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
    public async Task<IActionResult> ExportAll()
    {
        var tenantId = _currentTenant.TenantId;
        if (!tenantId.HasValue) return Forbid();

        var accounts = await _context.SetIncludingDeleted<MyFirstCoreApp.Domain.Entities.Accounting.Account>()
            .AsNoTracking()
            .Where(x => x.TenantId == tenantId.Value
                && (x.LevelNumber == 0 || x.IsDeleted || LegacyAuditAccountNames.Contains(x.Name)))
            .OrderBy(x => x.IsDeleted)
            .ThenBy(x => x.LevelNumber)
            .ThenBy(x => x.Code)
            .ThenBy(x => x.Name)
            .Select(x => new
            {
                x.Id,
                x.Code,
                x.Name,
                AccountType = x.AccountType.ToString(),
                x.LevelNumber,
                x.IsDeleted,
                x.IsActive,
                x.DeletedAt,
                x.DeletedBy
            })
            .ToListAsync();

        var accountIds = accounts.Select(x => x.Id).ToArray();
        var referencesByAccount = await GetOperationalReferenceSummaryAsync(tenantId.Value, accountIds);
        var operationalAuditRows = await GetOperationalReferenceAuditAsync(tenantId.Value, accountIds);
        var lines = accountIds.Length == 0
            ? new List<LegacyExportLine>()
            : await _context.SetIncludingDeleted<MyFirstCoreApp.Domain.Entities.Accounting.TransactionLine>()
                .AsNoTracking()
                .Where(x => x.TenantId == tenantId.Value && accountIds.Contains(x.AccountId))
                .Join(
                    _context.SetIncludingDeleted<MyFirstCoreApp.Domain.Entities.Accounting.Transaction>()
                        .AsNoTracking()
                        .Where(x => x.TenantId == tenantId.Value),
                    line => line.TransactionId,
                    transaction => transaction.Id,
                    (line, transaction) => new LegacyExportLine
                    {
                        AccountId = line.AccountId,
                        TransactionId = transaction.Id,
                        TransactionNumber = transaction.Number,
                        TransactionDate = transaction.Date,
                        IsPosted = transaction.IsPosted,
                        ReferenceType = transaction.ReferenceType,
                        ReferenceId = transaction.ReferenceId,
                        TransactionDescription = transaction.Description,
                        LineNumber = line.LineNumber,
                        LineId = line.Id,
                        Scope = line.AccountingScope.ToString(),
                        Debit = line.Debit,
                        Credit = line.Credit,
                        LineDescription = line.Description,
                        ContactName = line.Contact != null ? line.Contact.Name : null,
                        IsLineDeleted = line.IsDeleted,
                        IsTransactionDeleted = transaction.IsDeleted,
                        LineDeletedAt = line.DeletedAt,
                        LineDeletedBy = line.DeletedBy,
                        TransactionDeletedAt = transaction.DeletedAt,
                        TransactionDeletedBy = transaction.DeletedBy
                    })
                .OrderBy(x => x.AccountId)
                .ThenBy(x => x.TransactionDate)
                .ThenBy(x => x.TransactionNumber)
                .ThenBy(x => x.LineNumber)
                .ToListAsync();

        var transactionIds = lines.Select(x => x.TransactionId).Distinct().ToArray();
        var counterpartRows = transactionIds.Length == 0
            ? new List<LegacyExportCounterpart>()
            : await _context.SetIncludingDeleted<MyFirstCoreApp.Domain.Entities.Accounting.TransactionLine>()
                .AsNoTracking()
                .Where(x => x.TenantId == tenantId.Value && transactionIds.Contains(x.TransactionId))
                .Join(
                    _context.SetIncludingDeleted<MyFirstCoreApp.Domain.Entities.Accounting.Transaction>()
                        .AsNoTracking()
                        .Where(x => x.TenantId == tenantId.Value),
                    line => line.TransactionId,
                    transaction => transaction.Id,
                    (line, transaction) => new { Line = line, Transaction = transaction })
                .Join(
                    _context.SetIncludingDeleted<MyFirstCoreApp.Domain.Entities.Accounting.Account>()
                        .AsNoTracking()
                        .Where(x => x.TenantId == tenantId.Value),
                    item => item.Line.AccountId,
                    account => account.Id,
                    (item, account) => new LegacyExportCounterpart
                    {
                        TransactionId = item.Transaction.Id,
                        AccountId = account.Id,
                        AccountCode = account.Code,
                        AccountName = account.Name,
                        Debit = item.Line.Debit,
                        Credit = item.Line.Credit,
                        IsLineDeleted = item.Line.IsDeleted,
                        IsTransactionDeleted = item.Transaction.IsDeleted,
                        IsAccountDeleted = account.IsDeleted
                    })
                .ToListAsync();

        var counterpartsByTransaction = counterpartRows
            .GroupBy(x => x.TransactionId)
            .ToDictionary(x => x.Key, x => x.ToList());
        var linesByAccount = lines.GroupBy(x => x.AccountId)
            .ToDictionary(x => x.Key, x => x.ToList());

        var sb = new System.Text.StringBuilder();
        sb.AppendLine("گزارش ممیزی حساب‌های قدیمی و حساب‌های حذف نرم‌شده");
        sb.AppendLine($"تاریخ تهیه: {DateTime.Now:yyyy/MM/dd HH:mm}");
        sb.AppendLine("این فایل فقط خواندنی است؛ هیچ حساب، سند یا ارجاع عملیاتی را تغییر نمی‌دهد.");
        sb.AppendLine($"تعداد حساب‌ها: {accounts.Count:N0} | تعداد سطرهای مرتبط (با احتساب حذف نرم): {lines.Count:N0}");
        sb.AppendLine();

        // شناسه‌های هزینه‌ای که کاربر قبلاً ماهیت شرکتی آن‌ها را تأیید کرده است.
        // این تطبیق مستقل از حسابی است که در حال حاضر به هزینه یا پرداخت متصل است.
        var confirmedProjectExpenseIds = new[] { 7, 8, 9, 1002, 1003, 1014, 1004, 1010, 1011, 1013, 1015, 1020 };
        var confirmedExpenses = await _context.SetIncludingDeleted<MyFirstCoreApp.Domain.Entities.Projects.ProjectExpense>()
            .AsNoTracking()
            .Where(x => x.TenantId == tenantId.Value && confirmedProjectExpenseIds.Contains(x.Id))
            .Select(x => new
            {
                x.Id, x.Number, x.Date, x.Amount, x.Description, x.AccountingScope,
                x.ExpenseAccountId, x.IsPosted, x.IsDeleted, x.DeletedAt, x.DeletedBy
            })
            .ToListAsync();
        var confirmedExpensePayments = await _context.SetIncludingDeleted<MyFirstCoreApp.Domain.Entities.Projects.ProjectExpensePayment>()
            .AsNoTracking()
            .Where(x => x.TenantId == tenantId.Value && confirmedProjectExpenseIds.Contains(x.ProjectExpenseId))
            .Select(x => new
            {
                x.Id, x.ProjectExpenseId, x.Date, x.Amount, x.BankFee, x.AccountId,
                x.IsDeleted, x.DeletedAt, x.DeletedBy
            })
            .ToListAsync();

        sb.AppendLine("ممیزی مستقل ۱۲ هزینه پروژه تأییدشده (شناسه‌ها، مستقل از حساب فعلی)");
        foreach (var expenseId in confirmedProjectExpenseIds)
        {
            var expense = confirmedExpenses.FirstOrDefault(x => x.Id == expenseId);
            var payments = confirmedExpensePayments.Where(x => x.ProjectExpenseId == expenseId).ToList();
            if (expense == null)
            {
                sb.AppendLine($"هزینه شناسه {expenseId}: رکورد هزینه پیدا نشد؛ تعداد پرداخت‌های مرتبط: {payments.Count:N0}");
            }
            else
            {
                sb.AppendLine($"هزینه شناسه {expenseId} | شماره {expense.Number} | حساب هزینه فعلی: {expense.ExpenseAccountId} | مبلغ {expense.Amount:N0} | ماهیت {expense.AccountingScope} | سند: {(expense.IsPosted ? "قطعی" : "پیش‌نویس")} | وضعیت: {(expense.IsDeleted ? "حذف نرم‌شده" : "فعال")} | زمان حذف: {expense.DeletedAt?.ToString("yyyy/MM/dd HH:mm:ss") ?? "-"} | حذف‌کننده: {expense.DeletedBy ?? "-"} | شرح: {expense.Description} | تعداد پرداخت: {payments.Count:N0}");
            }

            foreach (var payment in payments)
                sb.AppendLine($"  پرداخت هزینه شناسه {payment.Id} | حساب بانکی فعلی: {payment.AccountId} | مبلغ {payment.Amount:N0} | کارمزد {payment.BankFee:N0} | تاریخ {payment.Date:yyyy/MM/dd} | وضعیت: {(payment.IsDeleted ? "حذف نرم‌شده" : "فعال")} | زمان حذف: {payment.DeletedAt?.ToString("yyyy/MM/dd HH:mm:ss") ?? "-"} | حذف‌کننده: {payment.DeletedBy ?? "-"}");
        }
        sb.AppendLine();

        foreach (var account in accounts)
        {
            var accountLines = linesByAccount.TryGetValue(account.Id, out var found)
                ? found
                : new List<LegacyExportLine>();
            var activeLines = accountLines.Where(x => !x.IsLineDeleted && !x.IsTransactionDeleted).ToList();
            var posted = activeLines.Where(x => x.IsPosted).ToList();
            var suggestion = GetMappingSuggestion(account.Name, account.AccountType);

            sb.AppendLine(new string('=', 80));
            sb.AppendLine($"حساب: {account.Name} | کد: {account.Code ?? "بدون کد"} | شناسه: {account.Id} | نوع: {account.AccountType}");
            var referenceInfo = referencesByAccount.TryGetValue(account.Id, out var refs)
                ? refs
                : (Count: 0, Summary: "ارجاع عملیاتی پیدا نشد");
            sb.AppendLine($"وضعیت حساب: {(account.IsDeleted ? "حذف نرم‌شده" : account.IsActive ? "فعال" : "غیرفعال")} | سطح فعلی: {account.LevelNumber} | زمان حذف: {account.DeletedAt?.ToString("yyyy/MM/dd HH:mm:ss") ?? "-"} | حذف‌کننده: {account.DeletedBy ?? "-"}");
            sb.AppendLine($"ارجاع‌های عملیاتی: {referenceInfo.Count:N0} | {referenceInfo.Summary}");
            var accountOperationalRows = operationalAuditRows.Where(x => x.AccountId == account.Id).ToList();
            sb.AppendLine($"وضعیت ارجاع‌های عملیاتی: فعال {accountOperationalRows.Count(x => !x.IsDeleted):N0} | حذف نرم‌شده {accountOperationalRows.Count(x => x.IsDeleted):N0}");
            foreach (var operationalRow in accountOperationalRows)
                sb.AppendLine($"  ارجاع {operationalRow.Kind} | شناسه: {operationalRow.RecordId} | وضعیت: {(operationalRow.IsDeleted ? "حذف نرم‌شده" : "فعال")} | زمان حذف: {operationalRow.DeletedAt?.ToString("yyyy/MM/dd HH:mm:ss") ?? "-"} | حذف‌کننده: {operationalRow.DeletedBy ?? "-"} | شرح: {operationalRow.Description}");
            sb.AppendLine($"کل سطرهای مرتبط: {accountLines.Count:N0} | سطر فعال قطعی: {posted.Count(x => x.IsPosted):N0} | سطر فعال پیش‌نویس: {activeLines.Count(x => !x.IsPosted):N0} | سطر حذف نرم: {accountLines.Count(x => x.IsLineDeleted):N0} | سطر متعلق به سند حذف نرم: {accountLines.Count(x => x.IsTransactionDeleted && !x.IsLineDeleted):N0}");
            sb.AppendLine($"بدهکار قطعی فعال: {posted.Sum(x => x.Debit):N0} | بستانکار قطعی فعال: {posted.Sum(x => x.Credit):N0}");
            sb.AppendLine($"پیشنهاد کلی: {(suggestion.Code == null ? suggestion.Status : suggestion.Code + " - " + suggestion.Name)}");
            sb.AppendLine($"توضیح: {suggestion.Reason}");

            if (accountLines.Count == 0)
            {
                sb.AppendLine("هیچ سطر سندی (فعال یا حذف نرم‌شده) پیدا نشد.");
                sb.AppendLine();
                continue;
            }

            sb.AppendLine("-- سطرها: سند؛ تاریخ؛ شماره سطر؛ شناسه سطر؛ وضعیت سند؛ وضعیت حذف سطر/سند؛ زمان و عامل حذف؛ مرجع؛ ماهیت؛ بدهکار؛ بستانکار؛ طرف حساب؛ شرح؛ حساب‌های مقابل");
            foreach (var line in accountLines)
            {
                var reference = string.IsNullOrWhiteSpace(line.ReferenceType) ? "Manual" : line.ReferenceType;
                var counterpartText = counterpartsByTransaction.TryGetValue(line.TransactionId, out var related)
                    ? string.Join(" ؛ ", related.Where(x => x.AccountId != account.Id).Select(x =>
                        $"{x.AccountName}{(string.IsNullOrWhiteSpace(x.AccountCode) ? "" : " (" + x.AccountCode + ")")}" +
                        $"{(x.IsAccountDeleted ? " [حساب حذف نرم]" : "")}" +
                        $"{(x.IsLineDeleted ? " [سطر حذف نرم]" : "")}" +
                        $"{(x.IsTransactionDeleted ? " [سند حذف نرم]" : "")} [بدهکار {x.Debit:N0}، بستانکار {x.Credit:N0}]"))
                    : "ندارد";
                var description = string.Join(" | ", new[] { line.TransactionDescription, line.LineDescription }
                    .Where(x => !string.IsNullOrWhiteSpace(x)));
                var deletionStatus = string.Join("، ", new[]
                {
                    line.IsLineDeleted ? "سطر حذف نرم" : null,
                    line.IsTransactionDeleted ? "سند حذف نرم" : null
                }.Where(x => x != null));
                if (string.IsNullOrWhiteSpace(deletionStatus)) deletionStatus = "فعال";

                sb.AppendLine(
                    $"سند {line.TransactionNumber}؛ {line.TransactionDate:yyyy/MM/dd}؛ سطر {line.LineNumber}؛ شناسه سطر {line.LineId}؛ " +
                    $"{(line.IsPosted ? "قطعی" : "پیش‌نویس")}؛ {deletionStatus}؛ حذف سطر: {line.LineDeletedAt?.ToString("yyyy/MM/dd HH:mm:ss") ?? "-"} توسط {line.LineDeletedBy ?? "-"}؛ حذف سند: {line.TransactionDeletedAt?.ToString("yyyy/MM/dd HH:mm:ss") ?? "-"} توسط {line.TransactionDeletedBy ?? "-"}؛ مرجع {reference}#{line.ReferenceId?.ToString() ?? "-"}؛ " +
                    $"ماهیت {GetScopeName(line.Scope)}؛ بدهکار {line.Debit:N0}؛ بستانکار {line.Credit:N0}؛ " +
                    $"طرف حساب {line.ContactName ?? "-"}؛ شرح {description}؛ مقابل: {counterpartText}");
            }

            sb.AppendLine();
        }

        var bytes = System.Text.Encoding.UTF8.GetPreamble()
            .Concat(System.Text.Encoding.UTF8.GetBytes(sb.ToString()))
            .ToArray();
        return File(bytes, "text/plain; charset=utf-8", $"LegacyAccountAudit_{DateTime.Now:yyyyMMdd_HHmm}.txt");
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Policy = "Account.Edit")]
    public async Task<IActionResult> ApplySuggestedMappings(int id)
    {
        var tenantId = _currentTenant.TenantId;
        if (!tenantId.HasValue) return Forbid();

        // پرداختنی فقط با پیش‌نمایش کامل؛ دریافتنی فقط برای سطرهای قطعی و دارای مقصد مشخص اعمال می‌شود.
        await using var transaction = await _context.Database.BeginTransactionAsync(
            System.Data.IsolationLevel.Serializable);

        try
        {
            var detailsResult = await Details(id);
            if (detailsResult is not ViewResult detailsView
                || detailsView.Model is not LegacyAccountReconciliationDetailsViewModel model)
            {
                await transaction.RollbackAsync();
                return detailsResult;
            }

            var isPayables = model.AccountName == "پرداختنی";
            var isReceivables = model.AccountName == "دریافتنی";
            if (!isPayables && !isReceivables)
            {
                await transaction.RollbackAsync();
                TempData["Error"] = "اعمال نگاشت برای این حساب فعال نیست.";
                return RedirectToAction(nameof(Details), new { id });
            }

            var mappings = model.Lines
                .Where(x => !string.IsNullOrWhiteSpace(x.SuggestedTargetCode))
                .ToList();

            var invalidPreview = mappings.Count == 0
                || (isPayables && (model.UnmappedLineCount != 0
                    || model.NoChangeLineCount != 0
                    || mappings.Count != model.Lines.Count))
                || mappings.Any(x => !x.IsPosted)
                || mappings.Select(x => x.TransactionLineId).Distinct().Count() != mappings.Count;

            if (invalidPreview)
            {
                await transaction.RollbackAsync();
                TempData["Error"] = "اعمال متوقف شد؛ سطر قابل انتقال وجود ندارد یا پیش‌نمایش شامل سطر غیرقطعی/تکراری است. هیچ تغییری ثبت نشد.";
                return RedirectToAction(nameof(Details), new { id });
            }

            var sourceAccount = await _context.Accounts
                .SingleOrDefaultAsync(x => x.TenantId == tenantId.Value
                    && x.Id == id
                    && x.LevelNumber == 0
                    && x.Name == model.AccountName);
            if (sourceAccount == null)
            {
                await transaction.RollbackAsync();
                return NotFound();
            }

            var targetCodes = mappings
                .Select(x => x.SuggestedTargetCode!)
                .Distinct(StringComparer.Ordinal)
                .ToArray();

            var targetCandidates = await _context.Accounts
                .Where(x => x.TenantId == tenantId.Value && targetCodes.Contains(x.Code!))
                .ToListAsync();

            var targetByCode = new Dictionary<string, MyFirstCoreApp.Domain.Entities.Accounting.Account>(StringComparer.Ordinal);
            foreach (var code in targetCodes)
            {
                var matches = targetCandidates.Where(x => x.Code == code).ToList();
                if (matches.Count != 1
                    || !matches[0].IsActive
                    || matches[0].LevelNumber <= 0
                    || !matches[0].IsPostingAllowed)
                {
                    await transaction.RollbackAsync();
                    TempData["Error"] = $"اعمال متوقف شد؛ حساب مقصد {code} وجود ندارد، تکراری است یا مجوز ثبت ندارد. هیچ تغییری ثبت نشد.";
                    return RedirectToAction(nameof(Details), new { id });
                }

                targetByCode.Add(code, matches[0]);
            }

            var lineIds = mappings.Select(x => x.TransactionLineId).ToArray();
            var ledgerLines = await _context.TransactionLines
                .Where(x => x.TenantId == tenantId.Value
                    && x.AccountId == id
                    && lineIds.Contains(x.Id)
                    && x.Transaction.TenantId == tenantId.Value
                    && x.Transaction.IsPosted)
                .ToListAsync();

            if (ledgerLines.Count != mappings.Count)
            {
                await transaction.RollbackAsync();
                TempData["Error"] = "اعمال متوقف شد؛ گردش حساب از زمان پیش‌نمایش تغییر کرده است. صفحه را دوباره باز کنید. هیچ تغییری ثبت نشد.";
                return RedirectToAction(nameof(Details), new { id });
            }

            var mappingByLineId = mappings.ToDictionary(x => x.TransactionLineId);
            var auditRows = new List<object>(ledgerLines.Count);

            foreach (var ledgerLine in ledgerLines)
            {
                var mapping = mappingByLineId[ledgerLine.Id];
                var target = targetByCode[mapping.SuggestedTargetCode!];

                auditRows.Add(new
                {
                    TransactionLineId = ledgerLine.Id,
                    TransactionId = ledgerLine.TransactionId,
                    TransactionNumber = mapping.TransactionNumber,
                    LineNumber = mapping.LineNumber,
                    OldAccountId = ledgerLine.AccountId,
                    NewAccountId = target.Id,
                    TargetCode = target.Code
                });

                // فقط حساب سطر تغییر می‌کند؛ مبلغ، تاریخ، شرح، مرجع، طرف حساب و ماهیت دست‌نخورده می‌مانند.
                ledgerLine.AccountId = target.Id;
            }

            await _context.SaveChangesAsync();
            await transaction.CommitAsync();

            _logger.LogInformation(
                "Legacy account mapping completed for tenant {TenantId}, source account {SourceAccountId}. Line mappings: {@LineMappings}",
                tenantId.Value,
                id,
                auditRows);

            TempData["Success"] = isPayables
                ? $"نگاشت {ledgerLines.Count:N0} سطر حساب پرداختنی با موفقیت انجام شد. ماهیت شخصی/شرکتی و سایر اطلاعات اسناد بدون تغییر باقی ماند."
                : $"نگاشت {ledgerLines.Count:N0} سطر قطعی و دارای مقصد مشخص از حساب دریافتنی انجام شد. سطرهای مبهم بدون تغییر باقی ماندند و ماهیت شخصی/شرکتی و سایر اطلاعات اسناد حفظ شد.";
            return RedirectToAction(nameof(Details), new { id });
        }
        catch (Exception ex)
        {
            await transaction.RollbackAsync();
            _logger.LogError(ex, "Legacy account mapping failed for tenant {TenantId}, source account {SourceAccountId}.", tenantId.Value, id);
            TempData["Error"] = "اعمال نگاشت انجام نشد؛ تمام تغییرات این عملیات برگشت داده شد و هیچ انتقال ناقصی باقی نماند.";
            return RedirectToAction(nameof(Details), new { id });
        }
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Policy = "Account.Edit")]
    public async Task<IActionResult> ApplyAllSuggestedMappings()
    {
        var tenantId = _currentTenant.TenantId;
        if (!tenantId.HasValue) return Forbid();

        await using var transaction = await _context.Database.BeginTransactionAsync(
            System.Data.IsolationLevel.Serializable);

        try
        {
            var legacyAccountIds = await _context.Accounts
                .AsNoTracking()
                .Where(x => x.TenantId == tenantId.Value && x.LevelNumber == 0)
                .Select(x => x.Id)
                .ToListAsync();

            var movedLines = 0;
            var processedAccounts = 0;
            var skippedAccounts = 0;
            var auditRows = new List<object>();

            foreach (var accountId in legacyAccountIds)
            {
                var detailsResult = await Details(accountId);
                if (detailsResult is not ViewResult detailsView
                    || detailsView.Model is not LegacyAccountReconciliationDetailsViewModel model)
                {
                    skippedAccounts++;
                    continue;
                }

                var mappings = model.Lines
                    .Where(x => !string.IsNullOrWhiteSpace(x.SuggestedTargetCode))
                    .ToList();

                if (mappings.Count == 0
                    || mappings.Any(x => !x.IsPosted)
                    || mappings.Select(x => x.TransactionLineId).Distinct().Count() != mappings.Count)
                {
                    skippedAccounts++;
                    continue;
                }

                // دریافتنی می‌تواند بخشی از سطرهای قطعی و روشن را منتقل کند؛
                // سایر حساب‌ها فقط وقتی منتقل می‌شوند که تمام سطرها مقصد قطعی داشته باشند.
                if (model.AccountName != "دریافتنی"
                    && (model.UnmappedLineCount != 0
                        || model.NoChangeLineCount != 0
                        || mappings.Count != model.Lines.Count))
                {
                    skippedAccounts++;
                    continue;
                }

                var targetCodes = mappings.Select(x => x.SuggestedTargetCode!)
                    .Distinct(StringComparer.Ordinal).ToArray();
                var targetCandidates = await _context.Accounts
                    .Where(x => x.TenantId == tenantId.Value && targetCodes.Contains(x.Code!))
                    .ToListAsync();

                var targetByCode = new Dictionary<string, MyFirstCoreApp.Domain.Entities.Accounting.Account>(StringComparer.Ordinal);
                var targetsValid = true;
                foreach (var code in targetCodes)
                {
                    var matches = targetCandidates.Where(x => x.Code == code).ToList();
                    if (matches.Count != 1 || !matches[0].IsActive
                        || matches[0].LevelNumber <= 0 || !matches[0].IsPostingAllowed)
                    {
                        targetsValid = false;
                        break;
                    }
                    targetByCode.Add(code, matches[0]);
                }

                if (!targetsValid)
                {
                    skippedAccounts++;
                    continue;
                }

                var lineIds = mappings.Select(x => x.TransactionLineId).ToArray();
                var ledgerLines = await _context.TransactionLines
                    .Where(x => x.TenantId == tenantId.Value
                        && x.AccountId == accountId
                        && lineIds.Contains(x.Id)
                        && x.Transaction.TenantId == tenantId.Value
                        && x.Transaction.IsPosted)
                    .ToListAsync();

                if (ledgerLines.Count != mappings.Count)
                {
                    skippedAccounts++;
                    continue;
                }

                var mappingByLineId = mappings.ToDictionary(x => x.TransactionLineId);
                foreach (var ledgerLine in ledgerLines)
                {
                    var mapping = mappingByLineId[ledgerLine.Id];
                    var target = targetByCode[mapping.SuggestedTargetCode!];
                    auditRows.Add(new
                    {
                        AccountId = accountId,
                        AccountName = model.AccountName,
                        TransactionLineId = ledgerLine.Id,
                        TransactionId = ledgerLine.TransactionId,
                        TransactionNumber = mapping.TransactionNumber,
                        LineNumber = mapping.LineNumber,
                        OldAccountId = ledgerLine.AccountId,
                        NewAccountId = target.Id,
                        TargetCode = target.Code
                    });
                    ledgerLine.AccountId = target.Id;
                }

                movedLines += ledgerLines.Count;
                processedAccounts++;
            }

            if (movedLines == 0)
            {
                await transaction.RollbackAsync();
                TempData["Error"] = "هیچ حسابی شرایط انتقال امن و خودکار را نداشت؛ هیچ تغییری اعمال نشد.";
                return RedirectToAction(nameof(Index));
            }

            await _context.SaveChangesAsync();
            await transaction.CommitAsync();

            _logger.LogInformation(
                "Bulk legacy account mapping completed for tenant {TenantId}. Accounts: {AccountCount}, lines: {LineCount}, skipped: {SkippedCount}. Details: {@LineMappings}",
                tenantId.Value, processedAccounts, movedLines, skippedAccounts, auditRows);

            TempData["Success"] = $"انتقال گروهی انجام شد: {movedLines:N0} سطر از {processedAccounts:N0} حساب منتقل شد؛ {skippedAccounts:N0} حساب به دلیل ابهام، سطر غیرقطعی یا نبود مقصد معتبر بدون تغییر ماند.";
            return RedirectToAction(nameof(Index));
        }
        catch (Exception ex)
        {
            await transaction.RollbackAsync();
            _logger.LogError(ex, "Bulk legacy account mapping failed for tenant {TenantId}.", tenantId.Value);
            TempData["Error"] = "انتقال گروهی انجام نشد؛ تمام تغییرات این عملیات برگشت داده شد.";
            return RedirectToAction(nameof(Index));
        }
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
                TransactionLineId = x.Id,
                TransactionId = x.TransactionId,
                TransactionNumber = x.Transaction.Number,
                TransactionDate = x.Transaction.Date,
                TransactionDescription = x.Transaction.Description,
                ReferenceType = x.Transaction.ReferenceType,
                ReferenceId = x.Transaction.ReferenceId,
                TransactionType = x.Transaction.TransactionType,
                AccountingScopeName = x.AccountingScope == MyFirstCoreApp.Domain.Enums.AccountingScope.Personal ? "شخصی" : x.AccountingScope == MyFirstCoreApp.Domain.Enums.AccountingScope.Business ? "شرکتی" : "تعیین‌نشده",
                IsPosted = x.Transaction.IsPosted,
                LineNumber = x.LineNumber,
                Debit = x.Debit,
                Credit = x.Credit,
                Description = x.Description,
                ContactName = x.Contact != null ? x.Contact.Name : null
            })
            .ToListAsync();

        foreach (var line in lines)
        {
            line.TransactionTypeName = line.TransactionType switch
            {
                1 => "عادی",
                2 => "افتتاحیه",
                3 => "اختتامیه",
                4 => "تعدیلات",
                _ => "نامشخص"
            };
        }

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

        // اطلاعات مرجع واقعی برای تطبیق پرداخت‌ها و هزینه‌ها؛ فقط خواندنی و محدود به شرکت فعال.
        var invoiceIds = lines
            .Where(x => x.ReferenceType == "Invoice" && x.ReferenceId.HasValue)
            .Select(x => x.ReferenceId!.Value)
            .Distinct()
            .ToArray();

        var invoiceSources = invoiceIds.Length == 0
            ? new List<InvoiceSourceInfo>()
            : await _context.Invoices
                .AsNoTracking()
                .Where(x => x.TenantId == tenantId.Value && invoiceIds.Contains(x.Id))
                .Select(x => new InvoiceSourceInfo
                {
                    Id = x.Id,
                    Number = x.Number,
                    SupplierInvoiceNumber = x.SupplierInvoiceNumber,
                    InvoiceType = x.InvoiceType.ToString(),
                    ContactName = x.Contact != null ? x.Contact.Name : null,
                    TotalAmount = x.TotalAmount
                })
                .ToListAsync();
        var invoiceSourceById = invoiceSources.ToDictionary(x => x.Id);

        var chequeIds = lines
            .Where(x => x.ReferenceType == "Cheque" && x.ReferenceId.HasValue)
            .Select(x => x.ReferenceId!.Value)
            .Distinct()
            .ToArray();

        var chequeSources = chequeIds.Length == 0
            ? new List<ChequeSourceInfo>()
            : await _context.Cheques
                .AsNoTracking()
                .Where(x => x.TenantId == tenantId.Value && chequeIds.Contains(x.Id))
                .Select(x => new ChequeSourceInfo
                {
                    Id = x.Id,
                    ChequeNumber = x.ChequeNumber,
                    Direction = x.Direction.ToString(),
                    Amount = x.Amount,
                    ContactName = x.Contact != null ? x.Contact.Name : null,
                    InvoiceNumber = x.Invoice != null ? x.Invoice.Number : null,
                    AccountingScope = x.AccountingScope.ToString()
                })
                .ToListAsync();
        var chequeSourceById = chequeSources.ToDictionary(x => x.Id);

        var paymentIds = lines
            .Where(x => x.ReferenceType == "Payment" && x.ReferenceId.HasValue)
            .Select(x => x.ReferenceId!.Value)
            .Distinct()
            .ToArray();

        var paymentSources = paymentIds.Length == 0
            ? new List<PaymentSourceInfo>()
            : await _context.Payments
                .AsNoTracking()
                .Where(x => x.TenantId == tenantId.Value && paymentIds.Contains(x.Id))
                .Select(x => new PaymentSourceInfo
                {
                    Id = x.Id,
                    Number = x.Number,
                    Amount = x.Amount,
                    AllocatedAmount = x.AllocatedAmount,
                    ContactName = x.Contact != null ? x.Contact.Name : null,
                    BankAccountName = x.BankAccount != null ? x.BankAccount.Name : null,
                    BankOwnershipScope = x.BankAccount != null ? x.BankAccount.BankOwnershipScope.ToString() : "Unclassified",
                    Allocations = x.Allocations.Select(a => new PaymentAllocationSourceInfo
                    {
                        InvoiceNumber = a.Invoice.Number,
                        InvoiceType = a.Invoice.InvoiceType.ToString(),
                        Amount = a.Amount
                    }).ToList()
                })
                .ToListAsync();
        var paymentSourceById = paymentSources.ToDictionary(x => x.Id);

        var expenseIds = lines
            .Where(x => x.ReferenceType == "ProjectExpense" && x.ReferenceId.HasValue)
            .Select(x => x.ReferenceId!.Value)
            .Distinct()
            .ToArray();

        var expenseSources = expenseIds.Length == 0
            ? new List<ProjectExpenseSourceInfo>()
            : await _context.ProjectExpenses
                .AsNoTracking()
                .Where(x => x.TenantId == tenantId.Value && expenseIds.Contains(x.Id))
                .Select(x => new ProjectExpenseSourceInfo
                {
                    Id = x.Id,
                    Number = x.Number,
                    Amount = x.Amount,
                    PaidAmount = x.Payments.Sum(p => (decimal?)p.Amount) ?? 0,
                    PaymentCount = x.Payments.Count,
                    Description = x.Description,
                    ExpenseAccountName = x.ExpenseAccount.Name,
                    AccountingScope = x.AccountingScope.ToString()
                })
                .ToListAsync();
        var expenseSourceById = expenseSources.ToDictionary(x => x.Id);

        var expensePaymentIds = lines
            .Where(x => x.ReferenceType == "ProjectExpensePayment" && x.ReferenceId.HasValue)
            .Select(x => x.ReferenceId!.Value)
            .Distinct()
            .ToArray();

        var expensePaymentSources = expensePaymentIds.Length == 0
            ? new List<ProjectExpensePaymentSourceInfo>()
            : await _context.ProjectExpensePayments
                .AsNoTracking()
                .Where(x => x.TenantId == tenantId.Value && expensePaymentIds.Contains(x.Id))
                .Select(x => new ProjectExpensePaymentSourceInfo
                {
                    Id = x.Id,
                    ExpenseId = x.ProjectExpenseId,
                    ExpenseNumber = x.ProjectExpense.Number,
                    Amount = x.Amount,
                    ExpenseAmount = x.ProjectExpense.Amount,
                    ExpensePaidAmount = x.ProjectExpense.Payments.Sum(p => (decimal?)p.Amount) ?? 0,
                    ExpensePaymentCount = x.ProjectExpense.Payments.Count,
                    BankFee = x.BankFee,
                    ExpenseDescription = x.ProjectExpense.Description,
                    BankAccountName = x.Account.Name,
                    BankOwnershipScope = x.Account.BankOwnershipScope.ToString(),
                    AccountingScope = x.ProjectExpense.AccountingScope.ToString()
                })
                .ToListAsync();
        var expensePaymentSourceById = expensePaymentSources.ToDictionary(x => x.Id);

        var transferIds = lines
            .Where(x => x.ReferenceType == "BankAccountTransfer" && x.ReferenceId.HasValue)
            .Select(x => x.ReferenceId!.Value)
            .Distinct()
            .ToArray();

        var transferSources = transferIds.Length == 0
            ? new List<BankTransferSourceInfo>()
            : await _context.BankAccountTransfers
                .AsNoTracking()
                .Where(x => x.TenantId == tenantId.Value && transferIds.Contains(x.Id))
                .Select(x => new BankTransferSourceInfo
                {
                    Id = x.Id,
                    Number = x.Number,
                    Date = x.Date,
                    Amount = x.Amount,
                    BankFee = x.BankFee,
                    FromAccountName = x.FromBankAccount.Name,
                    ToAccountName = x.ToBankAccount.Name,
                    Status = x.Status.ToString()
                })
                .ToListAsync();
        var transferSourceById = transferSources.ToDictionary(x => x.Id);

        // اطلاعات تسهیلات و اصل پرداخت‌های واقعاً تسویه‌شده؛ طبق تصمیم کاربر تمام مانده تسهیلات کوتاه‌مدت است.
        var financingPaymentIds = lines
            .Where(x => x.ReferenceType == "BankFinancingPayment" && x.ReferenceId.HasValue)
            .Select(x => x.ReferenceId!.Value)
            .Distinct()
            .ToArray();

        var financingPayments = financingPaymentIds.Length == 0
            ? new List<FinancingPaymentSourceInfo>()
            : await _context.BankFinancingPayments
                .AsNoTracking()
                .Where(x => x.TenantId == tenantId.Value && financingPaymentIds.Contains(x.Id))
                .Select(x => new FinancingPaymentSourceInfo
                {
                    Id = x.Id,
                    FinancingId = x.BankFinancingId,
                    Date = x.Date,
                    Amount = x.Amount,
                    BankFee = x.BankFee,
                    Status = x.Status.ToString(),
                    PrincipalPaid = x.Allocations.Where(a => x.Status == MyFirstCoreApp.Domain.Enums.BankFinancingPaymentStatus.Settled).Sum(a => (decimal?)a.PrincipalAmount) ?? 0,
                    InterestPaid = x.Allocations.Where(a => x.Status == MyFirstCoreApp.Domain.Enums.BankFinancingPaymentStatus.Settled).Sum(a => (decimal?)a.InterestAmount) ?? 0,
                    LateFeePaid = x.Allocations.Where(a => x.Status == MyFirstCoreApp.Domain.Enums.BankFinancingPaymentStatus.Settled).Sum(a => (decimal?)a.LateFeeAmount) ?? 0,
                    BankAccountName = x.BankAccount != null ? x.BankAccount.Name : null
                })
                .ToListAsync();
        var financingPaymentById = financingPayments.ToDictionary(x => x.Id);

        var financingIds = lines
            .Where(x => x.ReferenceType == "BankFinancing" && x.ReferenceId.HasValue)
            .Select(x => x.ReferenceId!.Value)
            .Concat(financingPayments.Select(x => x.FinancingId))
            .Distinct()
            .ToArray();

        var financingSources = financingIds.Length == 0
            ? new List<FinancingSourceInfo>()
            : await _context.BankFinancings
                .AsNoTracking()
                .Where(x => x.TenantId == tenantId.Value && financingIds.Contains(x.Id))
                .Select(x => new FinancingSourceInfo
                {
                    Id = x.Id,
                    Title = x.Title,
                    ContractNumber = x.ContractNumber,
                    OriginalPrincipalAmount = x.OriginalPrincipalAmount,
                    IsClosed = x.IsClosed,
                    Installments = x.Installments.Select(i => new FinancingInstallmentSourceInfo
                    {
                        DueDate = i.DueDate,
                        PrincipalAmount = i.PrincipalAmount,
                        SettledPrincipal = i.PaymentAllocations
                            .Where(a => a.BankFinancingPayment.Status == MyFirstCoreApp.Domain.Enums.BankFinancingPaymentStatus.Settled)
                            .Sum(a => (decimal?)a.PrincipalAmount) ?? 0
                    }).ToList()
                })
                .ToListAsync();
        var financingSourceById = financingSources.ToDictionary(x => x.Id);

        foreach (var line in lines)
        {
            if (counterpartGroups.TryGetValue(line.TransactionId, out var related))
                line.Counterparts = related;

            var recommendation = GetLineMappingSuggestion(account.Name, line.ReferenceType);
            line.SuggestedTargetCode = recommendation.Code;
            line.SuggestedTargetName = recommendation.Name;
            line.MappingStatus = recommendation.Status;
            line.MappingReason = recommendation.Reason;

            if (account.Name == "دریافتنی" && line.ReferenceType == "LoanGiven"
                && line.Debit > 0 && line.Credit == 0)
            {
                line.SuggestedTargetCode = "10401";
                line.SuggestedTargetName = "وام‌های پرداختی و مطالبات غیرتجاری";
                line.MappingStatus = "پیشنهاد مشخص؛ وام پرداختی";
                line.MappingReason = "این سطر مربوط به پرداخت وام/قرض به شخص است و در دریافتنی‌های غیرتجاری ثبت می‌شود، نه مطالبات تجاری.";
            }
            else if (account.Name == "دریافتنی" && line.ReferenceType == "LoanGivenRepayment"
                && line.Credit > 0 && line.Debit == 0)
            {
                line.SuggestedTargetCode = "10401";
                line.SuggestedTargetName = "وام‌های پرداختی و مطالبات غیرتجاری";
                line.MappingStatus = "پیشنهاد مشخص؛ بازپرداخت وام پرداختی";
                line.MappingReason = "این سطر بازپرداخت وام/قرض پرداخت‌شده را ثبت می‌کند و در همان حساب دریافتنی غیرتجاری 10401 قرار می‌گیرد.";
            }

            // حساب‌های بانکی قدیمیِ کاربر، حساب‌های شخصی هستند؛ تمام گردش‌هایشان
            // (دریافت وام، پرداخت اصل قسط، پرداخت هزینه و انتقال وجه) حفظ می‌شود.
            // این قاعده عمداً پیش از بررسی نوع مرجع اجرا می‌شود تا قواعد جهت سطر
            // تسهیلات، پرداخت قسط و سایر مراجع، بانک شخصی را اشتباهاً مبهم نکنند.
            if (account.AccountTypeName == "Bank")
            {
                line.SuggestedTargetCode = null;
                line.SuggestedTargetName = null;
                line.MappingStatus = "حفظ؛ حساب بانکی شخصی";
                line.MappingReason = line.ReferenceType switch
                {
                    "BankFinancing" when line.Debit > 0 && line.Credit == 0
                        => "این سطر بدهکارِ حساب بانکی شخصی و طرف مقابل آن بستانکارِ تسهیلات شخصی مالک 30203 است؛ ثبت دریافت وام صحیح است و حساب شخصی به بانک شرکت منتقل نمی‌شود.",
                    "BankFinancingPayment" when line.Credit > 0 && line.Debit == 0
                        => "این سطر بستانکارِ حساب بانکی شخصی و طرف مقابل آن بدهکارِ تسهیلات شخصی مالک 30203 است؛ ثبت پرداخت اصل قسط صحیح است و حساب شخصی به بانک شرکت منتقل نمی‌شود.",
                    _ => "طبق مالکیت تأییدشده، این حساب بانکی شخصی است؛ گردش آن بدون انتقال به حساب بانک شرکت حفظ می‌شود."
                };
            }
            else if (line.ReferenceId.HasValue)
            {
                if (line.ReferenceType == "Invoice" && invoiceSourceById.TryGetValue(line.ReferenceId.Value, out var invoice))
                {
                    line.SourceDetail = $"فاکتور {GetInvoiceTypeName(invoice.InvoiceType)} شماره {invoice.Number:N0} | فروشنده/طرف حساب: {invoice.ContactName ?? "بدون طرف حساب"} | مبلغ: {invoice.TotalAmount:N0}" +
                        (string.IsNullOrWhiteSpace(invoice.SupplierInvoiceNumber) ? string.Empty : $" | شماره فاکتور فروشنده: {invoice.SupplierInvoiceNumber}");

                    if (account.Name == "دریافتنی"
                        && line.Credit > 0
                        && line.Debit == 0
                        && line.Counterparts != null
                        && line.Counterparts.Any(c =>
                            (c.AccountCode == "60103" || c.AccountName.Contains("تخفیف", StringComparison.Ordinal))
                            && c.Debit == line.Credit
                            && c.Credit == 0))
                    {
                        line.SuggestedTargetCode = "10302";
                        line.SuggestedTargetName = "حساب‌های دریافتنی تجاری";
                        line.MappingStatus = "تسویه دریافتنی با تخفیف فروش";
                        line.MappingReason = "این سطر به فاکتور مشخص متصل است و حساب مقابل آن تخفیف فروش 60103 با مبلغ دقیقاً برابر است؛ بنابراین این سطر کاهش مانده دریافتنی تجاری است و به 10302 منتقل می‌شود.";
                    }
                    else if (account.Name == "دریافتنی"
                        && ((invoice.InvoiceType == "Sale" && line.Debit > 0 && line.Credit == 0)
                            || (invoice.InvoiceType == "SalesReturn" && line.Credit > 0 && line.Debit == 0)))
                    {
                        line.SuggestedTargetCode = "10302";
                        line.SuggestedTargetName = "حساب‌های دریافتنی تجاری";
                        line.MappingStatus = "پیشنهاد مشخص؛ فاکتور فروش";
                        line.MappingReason = "این سطر به فاکتور فروش یا برگشت از فروش مربوط است و جهت بدهکار/بستانکار آن با ماهیت فاکتور تطبیق دارد؛ مقصد حساب دریافتنی تجاری 10302 است.";
                    }
                    else if (account.Name == "پرداختنی" && (invoice.InvoiceType is "Purchase" or "PurchaseReturn"))
                    {
                        line.SuggestedTargetCode = "3010301";
                        line.SuggestedTargetName = "ریالی";
                        line.MappingStatus = "پیشنهاد مشخص؛ فاکتور خرید";
                        line.MappingReason = "نوع رکورد مرجع، خرید یا برگشت از خرید است؛ مقصد استاندارد این سطر حساب پرداختنی تجاری است.";
                    }
                    else if (account.Name == "پرداختنی")
                    {
                        line.SuggestedTargetCode = null;
                        line.SuggestedTargetName = null;
                        line.MappingStatus = "نیازمند بررسی نوع فاکتور";
                        line.MappingReason = "نوع این فاکتور، خرید یا برگشت از خرید نیست؛ به حساب پرداختنی تجاری منتقل نشود.";
                    }
                }
                else if (line.ReferenceType == "Cheque" && chequeSourceById.TryGetValue(line.ReferenceId.Value, out var cheque))
                {
                    line.SourceDetail = $"چک شماره {cheque.ChequeNumber} | جهت: {(cheque.Direction == "Issued" ? "پرداختنی" : "دریافتنی")} | مبلغ: {cheque.Amount:N0} | طرف حساب: {cheque.ContactName ?? "بدون طرف حساب"} | فاکتور مرتبط: {(cheque.InvoiceNumber.HasValue ? cheque.InvoiceNumber.Value.ToString("N0") : "ندارد")} | ماهیت: {GetScopeName(cheque.AccountingScope)}";

                    if (account.Name == "پرداختنی"
                        && cheque.Direction == "Issued"
                        && line.Debit > 0
                        && line.Credit == 0)
                    {
                        line.SuggestedTargetCode = "3010301";
                        line.SuggestedTargetName = "ریالی";
                        line.MappingStatus = "پیشنهاد مشخص؛ کاهش بدهی با صدور چک";
                        line.MappingReason = "این سطر بدهکارِ حساب پرداختنی است و با صدور چک، بدهی فروشنده را کاهش می‌دهد؛ بنابراین در حساب پرداختنی تجاری باقی می‌ماند. سطر بستانکارِ حساب قدیمی «چک‌های پرداختنی» جداگانه به 30101 نگاشت می‌شود.";
                    }
                    else if (account.Name == "پرداختنی")
                    {
                        line.SuggestedTargetCode = null;
                        line.SuggestedTargetName = null;
                        line.MappingStatus = "نیازمند بررسی جهت و مبلغ سطر";
                        line.MappingReason = "فقط سطر بدهکارِ حساب پرداختنی در سند صدور چک به 3010301 نگاشت می‌شود؛ جهت دیگر یا چک دریافتنی باید جداگانه بررسی شود.";
                    }
                }
                else if (line.ReferenceType == "Payment" && paymentSourceById.TryGetValue(line.ReferenceId.Value, out var payment))
                {
                    var allocations = payment.Allocations.Count == 0
                        ? "تخصیص ثبت‌شده به فاکتور ندارد"
                        : string.Join("، ", payment.Allocations.Select(a =>
                            $"فاکتور {GetInvoiceTypeName(a.InvoiceType)} شماره {a.InvoiceNumber}: {a.Amount:N0}"));
                    line.SourceDetail = $"پرداخت شماره {payment.Number:N0} | طرف حساب: {payment.ContactName ?? "بدون طرف حساب"} | حساب بانکی: {payment.BankAccountName ?? "مشخص‌نشده"} ({GetScopeName(payment.BankOwnershipScope)}) | مبلغ: {payment.Amount:N0} | تخصیص‌یافته: {payment.AllocatedAmount:N0} | {allocations}";

                    var allocationTotal = payment.Allocations.Sum(a => a.Amount);
                    var receivableAllocationsFullyReconcile = payment.Allocations.Count > 0
                        && payment.Allocations.All(a => a.Amount > 0 && a.InvoiceType is "Sale" or "SalesReturn")
                        && allocationTotal == payment.AllocatedAmount
                        && payment.AllocatedAmount == payment.Amount;
                    if (account.Name == "دریافتنی"
                        && receivableAllocationsFullyReconcile
                        && line.Credit > 0
                        && line.Debit == 0)
                    {
                        line.SuggestedTargetCode = "10302";
                        line.SuggestedTargetName = "حساب‌های دریافتنی تجاری";
                        line.MappingStatus = "تطبیق کامل دریافت فاکتور فروش";
                        line.MappingReason = "تمام مبلغ دریافت با تخصیص‌های ثبت‌شده به فاکتورهای فروش/برگشت از فروش برابر است و این سطر بستانکارِ حساب دریافتنی است.";
                    }
                    else if (account.Name == "دریافتنی" && payment.Allocations.Count > 0)
                    {
                        line.SuggestedTargetCode = null;
                        line.SuggestedTargetName = null;
                        line.MappingStatus = "نیازمند بررسی تخصیص دریافت";
                        line.MappingReason = "برای انتقال به دریافتنی تجاری، کل دریافت باید دقیقاً با تخصیص‌های فاکتور فروش/برگشت از فروش و جهت بستانکار این سطر تطبیق کند.";
                    }

                    var allocationsFullyReconcile = payment.Allocations.Count > 0
                        && payment.Allocations.All(a => a.Amount > 0 && a.InvoiceType is "Purchase" or "PurchaseReturn")
                        && allocationTotal == payment.AllocatedAmount
                        && payment.AllocatedAmount == payment.Amount;

                    if (account.Name == "پرداختنی"
                        && allocationsFullyReconcile
                        && line.Debit > 0
                        && line.Credit == 0)
                    {
                        line.SuggestedTargetCode = "3010301";
                        line.SuggestedTargetName = "ریالی";
                        line.MappingStatus = "تطبیق مبلغ با تخصیص فاکتور خرید";
                        line.MappingReason = "تمام مبلغ پرداخت با مجموع تخصیص‌های ثبت‌شده به فاکتورهای خرید/برگشت خرید برابر است و این سطر بدهکارِ حساب پرداختنی است؛ قبل از انتقال، مانده هر فاکتور و طرف حساب نیز کنترل شود.";
                    }
                    else if (account.Name == "پرداختنی" && payment.Allocations.Count > 0)
                    {
                        line.SuggestedTargetCode = null;
                        line.SuggestedTargetName = null;
                        line.MappingStatus = "نیازمند بررسی جهت یا مبلغ تخصیص";
                        line.MappingReason = $"فقط سطر بدهکارِ حساب پرداختنی با تخصیص کامل به فاکتورهای خرید/برگشت خرید قابل نگاشت است. جهت سطر: بدهکار {line.Debit:N0}، بستانکار {line.Credit:N0}؛ مبلغ پرداخت: {payment.Amount:N0}، مبلغ تخصیص‌یافته: {payment.AllocatedAmount:N0}، جمع ریز تخصیص‌ها: {allocationTotal:N0}. تا رفع اختلاف/تأیید جهت منتقل نشود.";
                    }
                }
                else if (line.ReferenceType == "BankAccountTransfer" && transferSourceById.TryGetValue(line.ReferenceId.Value, out var transfer))
                {
                    line.SourceDetail = $"انتقال بانکی شماره {transfer.Number:N0} | تاریخ: {transfer.Date:yyyy/MM/dd} | مبلغ انتقال: {transfer.Amount:N0} | کارمزد: {transfer.BankFee:N0} | از: {transfer.FromAccountName} | به: {transfer.ToAccountName} | وضعیت: {transfer.Status}";
                    if (account.Name == "سود بانکی"
                        && transfer.BankFee > 0
                        && line.Debit == transfer.BankFee
                        && line.Credit == 0)
                    {
                        line.SuggestedTargetCode = "80402";
                        line.SuggestedTargetName = "کارمزد خدمات بانکی و انتقال وجه";
                        line.MappingStatus = "تطبیق دقیق کارمزد انتقال";
                        line.MappingReason = "مبلغ این سطر دقیقاً با کارمزد ثبت‌شده در رکورد انتقال بانکی برابر است؛ مقصد آن هزینه کارمزد خدمات بانکی 80402 است.";
                    }
                }
                else if (line.ReferenceType == "BankFinancing" && financingSourceById.TryGetValue(line.ReferenceId.Value, out var financing))
                {
                    var settledPrincipal = financing.Installments.Sum(i => i.SettledPrincipal);
                    var remainingPrincipal = Math.Max(financing.OriginalPrincipalAmount - settledPrincipal, 0);
                    line.SourceDetail = $"تسهیلات: {financing.Title} | قرارداد: {financing.ContractNumber ?? "بدون شماره"} | اصل اولیه: {financing.OriginalPrincipalAmount:N0} | اصل تسویه‌شده: {settledPrincipal:N0} | مانده بدهی کوتاه‌مدت: {remainingPrincipal:N0} | تعداد اقساط: {financing.Installments.Count:N0} | وضعیت: {(financing.IsClosed ? "مختومه" : "فعال")}";
                    if (line.Credit > 0 && line.Debit == 0)
                    {
                        line.SuggestedTargetCode = "30203";
                        line.SuggestedTargetName = "تسهیلات بانکی شخصی مالک - کوتاه‌مدت";
                        line.MappingStatus = "تسهیلات شخصی؛ کوتاه‌مدت طبق تصمیم کاربر";
                        line.MappingReason = "طبق تصمیم کاربر، تمام تسهیلات شخصی کوتاه‌مدت طبقه‌بندی می‌شوند؛ کل مانده اصل بدهی شخصی به 30203 منتقل می‌شود؛ حساب 30701 برای تسهیلات بانکی شرکت است و نیازی به استفاده از 40301 نیست.";
                    }
                    else
                    {
                        line.SuggestedTargetCode = null;
                        line.SuggestedTargetName = null;
                        line.MappingStatus = "نیازمند بررسی جهت سطر تسهیلات";
                        line.MappingReason = "برای دریافت تسهیلات انتظار می‌رود سطر بدهی بستانکار باشد؛ جهت متفاوت باید بررسی شود.";
                    }
                }
                else if (line.ReferenceType == "BankFinancingPayment" && financingPaymentById.TryGetValue(line.ReferenceId.Value, out var financingPayment)
                    && financingSourceById.TryGetValue(financingPayment.FinancingId, out var paymentFinancing))
                {
                    line.SourceDetail = $"پرداخت قسط تسهیلات: {paymentFinancing.Title} | تاریخ: {financingPayment.Date:yyyy/MM/dd} | مبلغ پرداخت: {financingPayment.Amount:N0} | اصل تخصیص‌یافته: {financingPayment.PrincipalPaid:N0} | سود: {financingPayment.InterestPaid:N0} | جریمه: {financingPayment.LateFeePaid:N0} | کارمزد بانکی: {financingPayment.BankFee:N0} | حساب پرداخت‌کننده: {financingPayment.BankAccountName ?? "مشخص‌نشده"} | وضعیت: {financingPayment.Status}";
                    if (account.Name == "سود بانکی"
                        && financingPayment.Status == "Settled"
                        && financingPayment.InterestPaid > 0
                        && line.Debit == financingPayment.InterestPaid
                        && line.Credit == 0)
                    {
                        line.SuggestedTargetCode = "80401";
                        line.SuggestedTargetName = "هزینه سود تسهیلات و وام";
                        line.MappingStatus = "تطبیق دقیق سود تسهیلات";
                        line.MappingReason = "مبلغ این سطر دقیقاً با سود تخصیص‌یافته در پرداخت تسویه‌شده برابر است؛ اصل بدهی، جریمه و کارمزد به این حساب منتقل نمی‌شوند.";
                    }
                    else if (account.Name == "سود بانکی"
                        && financingPayment.Status == "Settled"
                        && financingPayment.LateFeePaid > 0
                        && line.Debit == financingPayment.LateFeePaid
                        && line.Credit == 0)
                    {
                        line.SuggestedTargetCode = "80403";
                        line.SuggestedTargetName = "جرائم و دیرکرد تسهیلات";
                        line.MappingStatus = "تطبیق دقیق جریمه تسهیلات";
                        line.MappingReason = "مبلغ این سطر دقیقاً با جریمه تخصیص‌یافته در پرداخت تسویه‌شده برابر است.";
                    }
                    else if (financingPayment.Status == "Settled"
                        && line.Debit > 0
                        && line.Credit == 0
                        && financingPayment.PrincipalPaid > 0
                        && line.Debit == financingPayment.PrincipalPaid)
                    {
                        line.SuggestedTargetCode = "30203";
                        line.SuggestedTargetName = "تسهیلات بانکی شخصی مالک - کوتاه‌مدت";
                        line.MappingStatus = "تسویه اصل تسهیلات کوتاه‌مدت";
                        line.MappingReason = "پرداخت تسویه‌شده است و مبلغ این سطر دقیقاً با اصل تخصیص‌یافته برابر است؛ بنابراین از بدهی کوتاه‌مدت شخصی 30203 کسر می‌شود. سود، جریمه و کارمزد به این حساب منتقل نمی‌شوند.";
                    }
                    else
                    {
                        line.SuggestedTargetCode = null;
                        line.SuggestedTargetName = null;
                        line.MappingStatus = financingPayment.Status == "Settled"
                            ? "نیازمند تفکیک اصل از هزینه"
                            : "پرداخت تسهیلات در انتظار تسویه";
                        line.MappingReason = financingPayment.Status == "Settled"
                            ? $"فقط اصل تخصیص‌یافته باید از بدهی کوتاه‌مدت کسر شود؛ مبلغ سطر ({line.Debit - line.Credit:N0}) با اصل تخصیص‌یافته ({financingPayment.PrincipalPaid:N0}) برابر نیست یا اصل تخصیص‌یافته صفر است. سود، جریمه و کارمزد جدا هستند."
                            : "این پرداخت هنوز تسویه قطعی نشده است؛ تا تسویه‌شدن، نباید از مانده اصل بدهی کسر شود.";
                    }
                }
                else if (line.ReferenceType == "ProjectExpense" && expenseSourceById.TryGetValue(line.ReferenceId.Value, out var expense))
                {
                    var expenseRemaining = expense.Amount - expense.PaidAmount;
                    var userConfirmedPersonalExpense = expense.Number is >= 36 and <= 42;
                    var userConfirmedBusinessProjectExpense = IsConfirmedBusinessProjectExpense(expense.Id);
                    var confirmedScopeNote = userConfirmedBusinessProjectExpense
                        ? " | تأیید کاربر: هزینه شرکتی پروژه، پرداخت از حساب شخصی مالک (ثبت دیتابیس هنوز تعیین‌نشده است)"
                        : userConfirmedPersonalExpense
                            ? " | تأیید کاربر: هزینه شخصی (ثبت دیتابیس هنوز تعیین‌نشده است)"
                            : string.Empty;
                    line.SourceDetail = $"هزینه شماره {expense.Number:N0} | مبلغ: {expense.Amount:N0} | پرداخت‌شده: {expense.PaidAmount:N0} از {expense.PaymentCount:N0} پرداخت | مانده: {expenseRemaining:N0} | حساب هزینه: {expense.ExpenseAccountName} | ماهیت ثبت‌شده: {GetScopeName(expense.AccountingScope)}{confirmedScopeNote} | شرح: {expense.Description}";

                    if (account.Name == "پرداختنی" && line.Credit > 0 && line.Debit == 0)
                    {
                        if (userConfirmedBusinessProjectExpense)
                        {
                            line.SuggestedTargetCode = "506";
                            line.SuggestedTargetName = "حساب جاری مالک";
                            line.MappingStatus = "هزینه شرکتی پرداخت‌شده از منابع شخصی مالک";
                            line.MappingReason = "کاربر تأیید کرده این هزینه متعلق به پروژه شرکتی و از حساب شخصی پرداخت شده است؛ بنابراین بستانکار سند هزینه مستقیماً حساب جاری مالک 506 است. اگر پرداخت مرحله‌ای ثبت شده باشد، سطر بدهکار همان پرداخت نیز به 506 نگاشت می‌شود تا مانده پرداخت‌نشده باقی بماند.";
                        }
                        else
                        {
                            line.SuggestedTargetCode = "30202";
                            line.SuggestedTargetName = "هزینه‌های پرداختنی و تسویه‌نشده";
                            line.MappingStatus = "پیشنهاد مشخص؛ بدهی موقت هزینه";
                            line.MappingReason = userConfirmedPersonalExpense
                                ? "این هزینه در گفتگو توسط کاربر شخصی تأیید شده است؛ با این حال مقدار AccountingScope دیتابیس هنوز تعیین‌نشده است. این سطر بستانکار، بدهی موقت همان هزینه را ثبت می‌کند و مقصد آن 30202 است."
                                : "این سطر بستانکار، بدهی موقت ایجادشده هنگام ثبت هزینه را نشان می‌دهد؛ مقصد آن حساب هزینه‌های پرداختنی و تسویه‌نشده 30202 است. ماهیت شخصی/شرکتی هزینه مستقل از این کد حساب تعیین می‌شود.";
                        }
                    }
                    else if (account.Name == "پرداختنی")
                    {
                        line.SuggestedTargetCode = null;
                        line.SuggestedTargetName = null;
                        line.MappingStatus = "نیازمند بررسی جهت سطر هزینه";
                        line.MappingReason = "برای ثبت اولیه هزینه، انتظار می‌رود سطر حساب واسط پرداختنی بستانکار باشد؛ جهت متفاوت باید بررسی شود.";
                    }
                }
                else if (line.ReferenceType == "ProjectExpensePayment" && expensePaymentSourceById.TryGetValue(line.ReferenceId.Value, out var expensePayment))
                {
                    var expenseRemainingAfterPayments = expensePayment.ExpenseAmount - expensePayment.ExpensePaidAmount;
                    var expensePaymentMatch = expensePayment.ExpensePaidAmount <= expensePayment.ExpenseAmount
                        ? "جمع پرداخت‌ها از مبلغ هزینه بیشتر نیست"
                        : "هشدار: جمع پرداخت‌ها از مبلغ هزینه بیشتر است";
                    var userConfirmedPersonalExpensePayment = expensePayment.ExpenseNumber is >= 36 and <= 42;
                    var userConfirmedBusinessProjectExpensePayment = IsConfirmedBusinessProjectExpense(expensePayment.ExpenseId);
                    var confirmedPaymentScopeNote = userConfirmedBusinessProjectExpensePayment
                        ? " | تأیید کاربر: هزینه شرکتی پروژه، پرداخت از حساب شخصی مالک (ثبت دیتابیس هنوز تعیین‌نشده است)"
                        : userConfirmedPersonalExpensePayment
                            ? " | تأیید کاربر: هزینه شخصی (ثبت دیتابیس هنوز تعیین‌نشده است)"
                            : string.Empty;
                    if (account.Name == "سود بانکی"
                        && expensePayment.BankFee > 0
                        && line.Debit == expensePayment.BankFee
                        && line.Credit == 0)
                    {
                        line.SuggestedTargetCode = "80402";
                        line.SuggestedTargetName = "کارمزد خدمات بانکی و انتقال وجه";
                        line.MappingStatus = "تطبیق دقیق کارمزد پرداخت هزینه";
                        line.MappingReason = "مبلغ این سطر دقیقاً با کارمزد بانکی ثبت‌شده برای پرداخت هزینه برابر است؛ مقصد آن 80402 است.";
                    }
                    line.SourceDetail = $"پرداخت هزینه شماره {expensePayment.ExpenseNumber:N0} | پرداخت این مرحله: {expensePayment.Amount:N0} | جمع پرداخت‌ها: {expensePayment.ExpensePaidAmount:N0} از {expensePayment.ExpensePaymentCount:N0} پرداخت | مبلغ کل هزینه: {expensePayment.ExpenseAmount:N0} | مانده پس از پرداخت‌ها: {expenseRemainingAfterPayments:N0} | {expensePaymentMatch} | حساب پرداخت‌کننده: {expensePayment.BankAccountName} ({GetScopeName(expensePayment.BankOwnershipScope)}) | ماهیت ثبت‌شده هزینه: {GetScopeName(expensePayment.AccountingScope)}{confirmedPaymentScopeNote} | شرح: {expensePayment.ExpenseDescription}";

                    if (account.Name == "پرداختنی" && line.Debit > 0 && line.Credit == 0)
                    {
                        if (userConfirmedBusinessProjectExpensePayment)
                        {
                            line.SuggestedTargetCode = "506";
                            line.SuggestedTargetName = "حساب جاری مالک";
                            line.MappingStatus = "تسویه بخشی از هزینه شرکتی با منابع شخصی مالک";
                            line.MappingReason = "این پرداخت مربوط به یکی از هزینه‌های شرکتی پروژه است که کاربر پرداخت آن از حساب شخصی را تأیید کرده است؛ سطر بدهکار پرداخت به 506 نگاشت می‌شود. سطر بستانکار بانک شخصی در حساب بانکی شخصی باقی می‌ماند و مانده پرداخت‌نشده در 506 قابل مشاهده خواهد بود.";
                        }
                        else
                        {
                            line.SuggestedTargetCode = "30202";
                            line.SuggestedTargetName = "هزینه‌های پرداختنی و تسویه‌نشده";
                            line.MappingStatus = "پیشنهاد مشخص؛ تسویه بدهی هزینه";
                            line.MappingReason = userConfirmedPersonalExpensePayment
                                ? "این پرداخت مربوط به هزینه‌ای است که کاربر شخصی تأیید کرده است؛ مقدار AccountingScope دیتابیس هنوز تعیین‌نشده است. سطر بدهکار، بدهی موقت همان هزینه را در 30202 تسویه می‌کند."
                                : "این سطر بدهکار، بدهی موقت ثبت‌شده برای هزینه را تسویه می‌کند؛ حساب بانکی پرداخت‌کننده و ماهیت شخصی/شرکتی هزینه جداگانه حفظ می‌شوند.";
                        }
                    }
                    else if (account.Name == "پرداختنی")
                    {
                        line.SuggestedTargetCode = null;
                        line.SuggestedTargetName = null;
                        line.MappingStatus = "نیازمند بررسی جهت سطر پرداخت";
                        line.MappingReason = "برای تسویه هزینه، انتظار می‌رود سطر حساب واسط پرداختنی بدهکار باشد؛ جهت متفاوت باید بررسی شود.";
                    }
                }
            }
        }

        // تطبیق محافظه‌کارانه دریافت‌های دستی با فاکتور فروش قدیمیِ بدون شناسه مرجع.
        // فقط وقتی یک فاکتورِ بدون شناسه و همه دریافت‌ها/تخفیف همان مشتری دقیقاً با هم برابر باشند.
        if (account.Name == "دریافتنی")
        {
            var unreferencedSalesInvoices = lines
                .Where(x => x.ReferenceType == "Invoice"
                    && !x.ReferenceId.HasValue
                    && x.Debit > 0
                    && x.Credit == 0
                    && !string.IsNullOrWhiteSpace(x.ContactName))
                .ToList();

            foreach (var invoiceLine in unreferencedSalesInvoices)
            {
                // شرح سند و شرح سطر ممکن است هرکدام بخشی از عبارت شماره فاکتور را داشته باشند؛
                // هر دو با هم بررسی می‌شوند تا وجود شرح غیرخالی، شرح دیگر را پنهان نکند.
                var invoiceText = $"{invoiceLine.TransactionDescription} {invoiceLine.Description}";
                const string invoiceMarker = "فاکتور فروش شماره ";
                var markerIndex = invoiceText.IndexOf(invoiceMarker, StringComparison.Ordinal);
                if (markerIndex < 0) continue;

                var numberText = new string(invoiceText
                    .Skip(markerIndex + invoiceMarker.Length)
                    .TakeWhile(char.IsDigit)
                    .Select(ch => ch switch
                    {
                        >= '۰' and <= '۹' => (char)('0' + ch - '۰'),
                        >= '٠' and <= '٩' => (char)('0' + ch - '٠'),
                        _ => ch
                    })
                    .ToArray());
                if (!int.TryParse(numberText, System.Globalization.NumberStyles.None,
                    System.Globalization.CultureInfo.InvariantCulture, out var invoiceNumber)) continue;

                var normalizedContact = invoiceLine.ContactName.Trim();
                var customerManualLines = lines
                    .Where(x => !x.ReferenceId.HasValue
                        && (string.IsNullOrWhiteSpace(x.ReferenceType) || x.ReferenceType == "Manual")
                        && x.Credit > 0
                        && x.Debit == 0
                        && string.Equals(x.ContactName?.Trim(), normalizedContact, StringComparison.Ordinal))
                    .ToList();

                // نوع تسویه را از حساب مقابل تشخیص می‌دهیم، نه متن شرح؛
                // شرح‌ها در اسناد قدیمی ممکن است قالب‌های متفاوت داشته باشند.
                var discountLines = customerManualLines
                    .Where(x => x.Counterparts != null
                        && x.Counterparts.Any(c =>
                            (c.AccountCode == "60103" || c.AccountName.Contains("تخفیف", StringComparison.Ordinal))
                            && c.Debit == x.Credit
                            && c.Credit == 0))
                    .ToList();

                var receiptLines = customerManualLines
                    .Where(x => x.Counterparts != null
                        && x.Counterparts.Any(c => c.AccountName.Contains("بانک", StringComparison.Ordinal)
                            && c.Debit == x.Credit
                            && c.Credit == 0))
                    .ToList();

                var settlementLines = receiptLines.Concat(discountLines).DistinctBy(x => x.TransactionLineId).ToList();
                if (receiptLines.Count == 0
                    || discountLines.Count != 1
                    || settlementLines.Sum(x => x.Credit) != invoiceLine.Debit)
                {
                    continue;
                }

                var reason = $"فاکتور فروش شماره {invoiceNumber} و دریافت‌های دستی مشتری «{invoiceLine.ContactName}» دقیقاً تطبیق دارند؛ جمع دریافت‌ها و تخفیف ({settlementLines.Sum(x => x.Credit):N0}) برابر مبلغ فاکتور ({invoiceLine.Debit:N0}) است.";

                foreach (var matchedLine in settlementLines.Append(invoiceLine))
                {
                    matchedLine.SuggestedTargetCode = "10302";
                    matchedLine.SuggestedTargetName = "حساب‌های دریافتنی تجاری";
                    matchedLine.MappingStatus = "تطبیق کامل فاکتور و دریافت‌های دستی";
                    matchedLine.MappingReason = reason;
                }
            }
        }

        // پیشنهاد کد حساب از ماهیت شخصی/شرکتی مستقل است.
        // در این مرحله فقط مقصد حساب مشخص می‌شود؛ AccountingScope تاریخی عمداً تغییر نمی‌کند.
        foreach (var line in lines.Where(x => !string.IsNullOrWhiteSpace(x.SuggestedTargetCode)))
        {
            line.MappingStatus = line.AccountingScopeName == "تعیین‌نشده"
                ? "مقصد حساب مشخص؛ ماهیت تاریخی حفظ می‌شود"
                : "مقصد حساب مشخص؛ ماهیت ثبت‌شده حفظ می‌شود";
            line.MappingReason += line.AccountingScopeName == "تعیین‌نشده"
                ? " کدینگ حساب از تفکیک شخصی/شرکتی مستقل است؛ مقدار ماهیت تاریخی تعیین‌نشده باقی می‌ماند و در این مرحله تغییر نمی‌کند."
                : " مقدار ماهیت شخصی/شرکتی این سطر بدون تغییر حفظ می‌شود.";
        }

        var suggestedMappings = lines
            .Where(x => !string.IsNullOrWhiteSpace(x.SuggestedTargetCode))
            .GroupBy(x => new { Code = x.SuggestedTargetCode!, Name = x.SuggestedTargetName ?? string.Empty })
            .Select(g => new LegacyAccountSuggestedMappingSummaryViewModel
            {
                TargetCode = g.Key.Code,
                TargetName = g.Key.Name,
                LineCount = g.Count(),
                PostedLineCount = g.Count(x => x.IsPosted),
                PersonalScopeLineCount = g.Count(x => x.AccountingScopeName == "شخصی"),
                BusinessScopeLineCount = g.Count(x => x.AccountingScopeName == "شرکتی"),
                UnclassifiedScopeLineCount = g.Count(x => x.AccountingScopeName == "تعیین‌نشده"),
                Debit = g.Sum(x => x.Debit),
                Credit = g.Sum(x => x.Credit)
            })
            .OrderBy(x => x.TargetCode)
            .ToList();

        var model = new LegacyAccountReconciliationDetailsViewModel
        {
            AccountId = account.Id,
            AccountCode = account.Code,
            AccountName = account.Name,
            AccountTypeName = account.AccountTypeName,
            UnmappedLineCount = lines.Count(x => string.IsNullOrWhiteSpace(x.SuggestedTargetCode) && !x.MappingStatus.StartsWith("حفظ؛", StringComparison.Ordinal)),
            NoChangeLineCount = lines.Count(x => x.MappingStatus.StartsWith("حفظ؛", StringComparison.Ordinal)),
            ConditionalLineCount = lines.Count(x => !string.IsNullOrWhiteSpace(x.SuggestedTargetCode)),
            ConfirmedLineCount = 0,
            SuggestedMappings = suggestedMappings,
            Lines = lines
        };

        return View(model);
    }

    // ادغام حساب‌های قدیمیِ بدون گردش با سرفصل‌های استاندارد؛ حساب‌های بانکی در مسیر سطح پنجم جداگانه کدگذاری می‌شوند.
    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Policy = "Account.Edit")]
    public async Task<IActionResult> FinalizeEmptyLegacyAccounts()
    {
        var tenantId = _currentTenant.TenantId;
        if (!tenantId.HasValue) return Forbid();

        await using var transaction = await _context.Database.BeginTransactionAsync(
            System.Data.IsolationLevel.Serializable);

        try
        {
            var targetCodes = new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["خرید کالا"] = "80201",
                ["چک‌های دریافتنی"] = "10301",
                ["هزینه‌های عمومی"] = "80212",
                ["هزینه سوخت (بنزین)"] = "80205",
                ["اتومبیل"] = "80202",
                ["میوه فروشی"] = "80210",
                ["خوار و بار فروشی"] = "80207",
                ["رستوران و کافه"] = "80208",
                ["قبض و اینترنت موبایل"] = "80209",
                ["حمل و نقل عمومی"] = "80206",
                ["نان"] = "80211",
                ["هدیه و کادو"] = "80301"
            };

            var legacyNames = targetCodes.Keys
                .Concat(new[] { "پرداختنی", "سود بانکی" })
                .ToArray();

            var legacyAccounts = await _context.Accounts
                .Where(x => x.TenantId == tenantId.Value
                    && x.LevelNumber == 0
                    && legacyNames.Contains(x.Name))
                .ToListAsync();

            var targets = await _context.Accounts
                .Where(x => x.TenantId == tenantId.Value
                    && new[] { "80201", "10301", "80212", "80205", "80202", "80210", "80207",
                        "80208", "80209", "80206", "80211", "80301", "30203", "80401", "80402", "80403" }
                        .Contains(x.Code!))
                .ToListAsync();

            MyFirstCoreApp.Domain.Entities.Accounting.Account GetTarget(string code)
            {
                var matches = targets.Where(x => x.Code == code).ToList();
                if (matches.Count != 1 || !matches[0].IsActive
                    || matches[0].LevelNumber <= 0 || !matches[0].IsPostingAllowed)
                    throw new InvalidOperationException($"حساب مقصد {code} وجود ندارد، تکراری است یا مجاز به ثبت نیست.");
                return matches[0];
            }

            var targetByCode = targetCodes.Values
                .Concat(new[] { "30203", "80401", "80402", "80403" })
                .Distinct(StringComparer.Ordinal)
                .ToDictionary(code => code, GetTarget, StringComparer.Ordinal);

            var sourceIds = legacyAccounts.Select(x => x.Id).ToArray();
            if (sourceIds.Length == 0)
            {
                await transaction.RollbackAsync();
                TempData["Success"] = "حساب قدیمیِ غیر بانکی برای ادغام باقی نمانده است.";
                return RedirectToAction(nameof(Index));
            }

            foreach (var source in legacyAccounts)
            {
                if (source.IsDefault)
                    throw new InvalidOperationException($"حساب «{source.Name}» پیش‌فرض است و باید جداگانه بررسی شود.");

                if (await _context.Accounts.AnyAsync(x => x.TenantId == tenantId.Value
                    && x.ParentId == source.Id && !x.IsDeleted))
                    throw new InvalidOperationException($"حساب «{source.Name}» زیرحساب دارد و قابل ادغام خودکار نیست.");

                // همان دامنه‌ای که گزارش تطبیق نمایش می‌دهد: فقط سطرهای فعالِ همین مستأجر
                // و اسناد متعلق به همان مستأجر مانع ادغام هستند. سطرهای حذف نرم‌شده
                // نباید باعث مغایرت کاذب بین گزارش «بدون گردش» و عملیات نهایی‌سازی شوند.
                if (await _context.TransactionLines.AnyAsync(x =>
                    x.TenantId == tenantId.Value
                    && x.AccountId == source.Id
                    && !x.IsDeleted
                    && x.Transaction.TenantId == tenantId.Value))
                    throw new InvalidOperationException($"حساب «{source.Name}» هنوز سطر سند فعال دارد؛ ابتدا گردش‌های آن باید تعیین تکلیف شوند.");

                if (await _context.Payments.AnyAsync(x => x.TenantId == tenantId.Value && x.BankAccountId == source.Id)
                    || await _context.Cheques.AnyAsync(x => x.TenantId == tenantId.Value && x.BankAccountId == source.Id)
                    || await _context.BankFinancingPayments.AnyAsync(x => x.TenantId == tenantId.Value && x.BankAccountId == source.Id)
                    || await _context.BankAccountTransfers.AnyAsync(x => x.TenantId == tenantId.Value
                        && (x.FromBankAccountId == source.Id || x.ToBankAccountId == source.Id))
                    || await _context.ProjectExpensePayments.AnyAsync(x => x.TenantId == tenantId.Value && x.AccountId == source.Id))
                    throw new InvalidOperationException($"حساب «{source.Name}» در پرداخت، چک، انتقال بانکی یا پرداخت هزینه به‌عنوان حساب بانکی استفاده شده است؛ ادغام خودکار متوقف شد.");

                var financingRows = await _context.BankFinancings
                    .Where(x => x.TenantId == tenantId.Value
                        && (x.DisbursementAccountId == source.Id
                            || x.LiabilityAccountId == source.Id
                            || x.InterestExpenseAccountId == source.Id
                            || x.LateFeeExpenseAccountId == source.Id))
                    .ToListAsync();

                var feeSettings = await _context.TenantPaymentSettings
                    .Where(x => x.TenantId == tenantId.Value
                        && (x.CashFeeExpenseAccountId == source.Id
                            || x.BankTransferFeeExpenseAccountId == source.Id
                            || x.CardFeeExpenseAccountId == source.Id
                            || x.PosFeeExpenseAccountId == source.Id
                            || x.InternetFeeExpenseAccountId == source.Id
                            || x.OtherFeeExpenseAccountId == source.Id))
                    .ToListAsync();

                if (source.Name == "پرداختنی")
                {
                    if (financingRows.Any(x => x.DisbursementAccountId == source.Id
                        || x.InterestExpenseAccountId == source.Id || x.LateFeeExpenseAccountId == source.Id)
                        || feeSettings.Count > 0)
                        throw new InvalidOperationException("حساب پرداختنی در جایگاهی غیر از بدهی تسهیلات استفاده شده است؛ ادغام خودکار متوقف شد.");

                    foreach (var financing in financingRows)
                        financing.LiabilityAccountId = targetByCode["30203"].Id;
                }
                else if (source.Name == "سود بانکی")
                {
                    if (financingRows.Any(x => x.DisbursementAccountId == source.Id
                        || x.LiabilityAccountId == source.Id))
                        throw new InvalidOperationException("حساب سود بانکی در جایگاه بانک یا بدهی تسهیلات استفاده شده است؛ ادغام خودکار متوقف شد.");

                    foreach (var financing in financingRows)
                    {
                        if (financing.InterestExpenseAccountId == source.Id)
                            financing.InterestExpenseAccountId = targetByCode["80401"].Id;
                        if (financing.LateFeeExpenseAccountId == source.Id)
                            financing.LateFeeExpenseAccountId = targetByCode["80403"].Id;
                    }

                    foreach (var settings in feeSettings)
                    {
                        if (settings.CashFeeExpenseAccountId == source.Id) settings.CashFeeExpenseAccountId = targetByCode["80402"].Id;
                        if (settings.BankTransferFeeExpenseAccountId == source.Id) settings.BankTransferFeeExpenseAccountId = targetByCode["80402"].Id;
                        if (settings.CardFeeExpenseAccountId == source.Id) settings.CardFeeExpenseAccountId = targetByCode["80402"].Id;
                        if (settings.PosFeeExpenseAccountId == source.Id) settings.PosFeeExpenseAccountId = targetByCode["80402"].Id;
                        if (settings.InternetFeeExpenseAccountId == source.Id) settings.InternetFeeExpenseAccountId = targetByCode["80402"].Id;
                        if (settings.OtherFeeExpenseAccountId == source.Id) settings.OtherFeeExpenseAccountId = targetByCode["80402"].Id;
                    }
                }
                else
                {
                    if (financingRows.Count > 0 || feeSettings.Count > 0)
                        throw new InvalidOperationException($"حساب «{source.Name}» در تنظیمات تسهیلات یا کارمزد استفاده شده است و مقصد آن باید جداگانه بررسی شود.");

                    var target = targetByCode[targetCodes[source.Name]];
                    var expenses = await _context.ProjectExpenses
                        .Where(x => x.TenantId == tenantId.Value && x.ExpenseAccountId == source.Id)
                        .ToListAsync();

                    foreach (var expense in expenses)
                        expense.ExpenseAccountId = target.Id;

                    if (source.Name == "اتومبیل")
                        target.Name = "هزینه خودرو";
                }

                // Persist reference changes inside the still-open transaction before verifying them.
                // EF queries execute against the database; without this flush they see the old account IDs
                // and falsely report that the source account is still referenced. Any later failure rolls
                // the whole transaction back, so no partial cleanup is committed.
                await _context.SaveChangesAsync();

                var hasRemainingExpenseReference = await _context.ProjectExpenses.AnyAsync(
                    x => x.TenantId == tenantId.Value && x.ExpenseAccountId == source.Id);
                var hasRemainingFinancingReference = await _context.BankFinancings.AnyAsync(x =>
                    x.TenantId == tenantId.Value
                    && (x.DisbursementAccountId == source.Id
                        || x.LiabilityAccountId == source.Id
                        || x.InterestExpenseAccountId == source.Id
                        || x.LateFeeExpenseAccountId == source.Id));
                var hasRemainingFeeReference = await _context.TenantPaymentSettings.AnyAsync(x =>
                    x.TenantId == tenantId.Value
                    && (x.CashFeeExpenseAccountId == source.Id
                        || x.BankTransferFeeExpenseAccountId == source.Id
                        || x.CardFeeExpenseAccountId == source.Id
                        || x.PosFeeExpenseAccountId == source.Id
                        || x.InternetFeeExpenseAccountId == source.Id
                        || x.OtherFeeExpenseAccountId == source.Id));

                if (hasRemainingExpenseReference || hasRemainingFinancingReference || hasRemainingFeeReference)
                    throw new InvalidOperationException($"پس از تعیین مقصد، هنوز ارجاع عملیاتی به حساب «{source.Name}» باقی مانده است؛ هیچ حسابی حذف نرم نمی‌شود.");

                source.IsDeleted = true;
                source.DeletedAt = DateTime.UtcNow;
                source.UpdatedAt = DateTime.UtcNow;
            }

            await _context.SaveChangesAsync();
            await transaction.CommitAsync();

            _logger.LogInformation(
                "Empty legacy accounts merged into chart accounts for tenant {TenantId}. Accounts: {@Accounts}",
                tenantId.Value,
                legacyAccounts.Select(x => new { x.Id, x.Name }));

            TempData["Success"] = $"{legacyAccounts.Count:N0} حساب قدیمیِ بدون گردش با سرفصل‌های استاندارد ادغام و از فهرست حساب‌های قدیمی خارج شدند. حساب‌های بانکی شخصی دست‌نخورده باقی ماندند.";
            return RedirectToAction(nameof(Index));
        }
        catch (Exception ex)
        {
            await transaction.RollbackAsync();
            _logger.LogWarning(ex, "Empty legacy account finalization was blocked for tenant {TenantId}.", tenantId.Value);
            TempData["Error"] = "ادغام انجام نشد: " + ex.Message + " هیچ تغییری از این عملیات در دیتابیس باقی نماند.";
            return RedirectToAction(nameof(Index));
        }
    }

    private static (string? Code, string? Name, string Status, string Reason) GetMappingSuggestion(string name, string accountType)
    {
        // پیشنهادها فقط راهنمای بررسی هستند؛ این صفحه هیچ گردش یا حسابی را جابه‌جا نمی‌کند.
        var exact = name.Trim() switch
        {
            "اتومبیل" => ("80202", "هزینه خودرو"),
            "هزینه‌های عمومی" => ("80212", "هزینه‌های عمومی و متفرقه"),
            "درآمد فروش" => ("60101", "فروش کالا"),
            "خرید کالا" => ("80201", "خرید کالا"),
            "چک‌های دریافتنی" => ("10301", "اسناد دریافتنی تجاری"),
            "تخفیف فروش" => ("60103", "تخفیفات فروش"),
            "چک‌های پرداختنی" => ("30101", "اسناد پرداختنی تجاری"),
            "برگشت از فروش" => ("60102", "برگشت از فروش"),
            "برگشت از خرید" => ("80203", "برگشت از خرید"),
            "تخفیف خرید" => ("80204", "تخفیفات خرید"),
            "تراز افتتاحیه" => ("903", "تراز افتتاحیه"),
            "هزینه سوخت (بنزین)" => ("80205", "هزینه سوخت و انرژی"),
            "حمل و نقل عمومی" => ("80206", "هزینه حمل و نقل"),
            "خوار و بار فروشی" => ("80207", "هزینه مواد غذایی و خواربار"),
            "میوه فروشی" => ("80210", "هزینه میوه"),
            "نان" => ("80211", "هزینه نان"),
            "رستوران و کافه" => ("80208", "هزینه پذیرایی و رستوران"),
            "قبض و اینترنت موبایل" => ("80209", "هزینه آب، برق، گاز و ارتباطات"),
            "هدیه و کادو" => ("80301", "هزینه هدایا و امور رفاهی"),
            _ => ((string?)null, (string?)null)
        };

        if (name.Trim() == "دریافتنی")
            return (null, null, "ترکیبی؛ تفکیک مطالبات لازم است", "بخش عمده گردش به فاکتورها و دریافت‌وپرداخت مربوط است، اما وام پرداختی و اسناد دستی هم وجود دارد. فقط سطرهای مطالبات تجاری به 10302 و وام‌های پرداختی به سایر حساب‌های دریافتنی منتقل شوند.");

        if (name.Trim() == "پرداختنی")
            return (null, null, "حساب ترکیبی؛ تفکیک سطرها لازم است", "فاکتورهای خرید و سطر بدهکار حساب پرداختنی هنگام صدور چک به 3010301 مربوط‌اند؛ سطر بستانکار حساب قدیمی «چک‌های پرداختنی» به 30101 منتقل می‌شود. هزینه‌های پرداختنی عادی به 30202، اما ۱۲ هزینه شرکتی پروژه که مالک از حساب شخصی پرداخت کرده به حساب جاری مالک 506 مربوط‌اند؛ سطرهای هزینه و پرداخت آن‌ها هر دو در 506 تطبیق می‌شوند و سطر بانک شخصی در حساب بانکی خودش باقی می‌ماند. تسهیلات بانکی شخصی مالک به 30203 و قرض‌های غیربانکی به 30201 مربوط‌اند. پرداخت فروشندگان فقط با تخصیص واقعی فاکتور تطبیق داده می‌شود.");

        if (name.Trim() == "سود بانکی")
            return (null, null, "ترکیبی؛ تفکیک هزینه مالی لازم است", "اقساط تسهیلات به تفکیک اصل و سود بررسی و بخش سود به 80401 منتقل شود؛ کارمزد انتقال و خدمات بانکی به 80402 و جرائم تأییدشده به 80403 برود. این حساب، حساب بانکی نیست.");

        if (name.Trim() == "بانک")
            return (null, null, "حساب بانکی شخصی؛ مالکیت تأییدشده", "طبق تأیید کاربر، این حساب نیز شخصی است. پنج گردش دریافت تسهیلات شخصی و گردش پرداخت هزینه کارت هدیه نباید به موجودی بانک شرکت نگاشت شوند؛ هزینه شخصی از حساب شخصی پرداخت شده است.");

        if (name.Trim() == "بانک تجارت حساب حقوق شرکت یلدا")
            return (null, null, "حساب بانکی شخصی؛ مالکیت تأییدشده", "طبق تأیید کاربر، این حساب متعلق به خود ایشان است و شرکت یلدا فقط حقوق را به آن واریز می‌کند؛ بنابراین به موجودی بانک شرکت 1010101 نگاشت نمی‌شود. واریز حقوق درآمد شخصی است و پرداخت اقساط وام‌های شخصی نیز از گردش‌های شخصی محسوب می‌شود.");

        if (accountType == "Bank" || name.Contains("بانک", StringComparison.Ordinal))
            return (null, null, "حساب بانکی شخصی؛ بدون نگاشت به بانک شرکت", "حساب‌های بانکی شخصی باید با مالکیت و تفصیلی بانکی خود حفظ شوند و به موجودی بانک شرکت منتقل نشوند.");

        if (exact.Item1 != null)
        {
            var reason = name.Trim() == "هزینه‌های عمومی"
                ? "این ۱۲ گردش طبق تأیید کاربر مربوط به اجرای پروژه و ماهیت آن‌ها شرکتی است؛ چون از حساب بانکی شخصی مالک پرداخت شده‌اند، هزینه در 80212 باقی می‌ماند و طرف مقابل پرداخت باید حساب جاری مالک 506 باشد، نه بانک شرکت. این پیشنهاد به معنی انتقال خودکار گردش‌ها نیست."
                : "نام حساب با یک سرفصل استاندارد متناظر است؛ این پیشنهاد به معنی انتقال خودکار نیست و گردش‌ها و ماهیت شخصی/شرکتی باید تأیید شوند.";
            return (exact.Item1, exact.Item2, "پیشنهاد مشخص؛ نیازمند تأیید", reason);
        }

        return (null, null, "نیازمند بررسی", "برای تعیین کد استاندارد، شرح گردش‌ها، حساب‌های مقابل و کاربرد حساب باید بررسی شود.");
    }

    private static string GetScopeName(string scope) => scope switch
    {
        "Personal" => "شخصی",
        "Business" => "شرکتی",
        _ => "تعیین‌نشده"
    };

    private static string GetInvoiceTypeName(string invoiceType) => invoiceType switch
    {
        "Purchase" => "خرید",
        "PurchaseReturn" => "برگشت از خرید",
        "Sale" => "فروش",
        "SalesReturn" => "برگشت از فروش",
        "PreInvoice" => "پیش‌فاکتور",
        _ => invoiceType
    };

    private static bool IsConfirmedBusinessProjectExpense(int expenseId)
        => expenseId is 7 or 8 or 9 or 1002 or 1003 or 1014 or 1004 or 1010 or 1011 or 1013 or 1015 or 1020;

    private static (string? Code, string? Name, string Status, string Reason) GetLineMappingSuggestion(
        string accountName, string? referenceType)
    {
        if (accountName == "دریافتنی")
            return (null, null, "حساب ترکیبی؛ تفکیک سطرها لازم است", "فاکتورهای فروش و دریافت‌های تخصیص‌یافته به فاکتورهای فروش به 10302؛ وام‌های پرداختی و بازپرداخت آن‌ها به 10401. دریافت‌های دستی و پرداخت‌های فاقد تخصیص کامل بدون حدس باقی می‌مانند.");

        if (accountName == "پرداختنی")
            return referenceType switch
            {
                "Invoice" => (null, null, "نیازمند بررسی نوع فاکتور", "فقط فاکتور خرید و برگشت از خرید به حساب پرداختنی تجاری نگاشت می‌شوند؛ نوع فاکتور از رکورد اصلی خوانده می‌شود."),
                "Cheque" => (null, null, "نیازمند بررسی جهت سطر چک", "فقط سطر بدهکارِ حساب پرداختنی در سند چک صادرشده به 3010301 منتقل می‌شود."),
                "BankFinancing" or "BankFinancingPayment" => ("30203", "تسهیلات بانکی شخصی مالک - کوتاه‌مدت", "شخصی؛ کوتاه‌مدت طبق تصمیم کاربر", "تمام تسهیلات بانکی شخصی کوتاه‌مدت‌اند؛ اصل بدهی به 30203 و فقط اصل پرداخت‌شده از آن کسر می‌شود."),
                "LoanTaken" or "LoanTakenRepayment" => ("30201", "قرض‌ها و وام‌های دریافتی غیربانکی", "قرض شخصی؛ تسویه‌شده", "قرض ۵۰ میلیون تومانی از آقای امیرخانی و بازپرداخت آن در 30201 ثبت می‌شود؛ طلب از آقای محمدی مستقل و در 10401 است."),
                "Payment" => (null, null, "نیازمند تطبیق با تخصیص فاکتور", "فقط پرداختی که تمام مبلغ آن با تخصیص‌های واقعی فاکتور خرید/برگشت خرید برابر باشد به 3010301 منتقل می‌شود."),
                "ProjectExpense" or "ProjectExpensePayment" => ("30202", "هزینه‌های پرداختنی و تسویه‌نشده", "پیشنهاد حساب واسط؛ کنترل هزینه پروژه", "هزینه‌های عادی در 30202 تسویه می‌شوند؛ ۱۲ هزینه شرکتی تأییدشده که مالک از حساب شخصی پرداخت کرده، به 506 مربوط‌اند."),
                _ => (null, null, "نیازمند بررسی", "برای این سطر مرجع کافی برای تعیین مقصد قطعی وجود ندارد؛ سطر بدون تغییر باقی می‌ماند.")
            };

        if (accountName == "سود بانکی")
            return (null, null, "نیازمند تطبیق با رکورد مالی", "سود دقیق تسهیلات به 80401، کارمزد دقیق انتقال/پرداخت به 80402 و جریمه دقیق تسهیلات به 80403 نگاشت می‌شود.");

        if (accountName.Contains("بانک", StringComparison.Ordinal))
            return (null, null, "حفظ؛ حساب بانکی شخصی", "طبق تأیید کاربر این حساب بانکی شخصی است؛ به موجودی بانک شرکت منتقل نمی‌شود و با نام و مالکیت فعلی حفظ می‌شود.");

        var exact = accountName.Trim() switch
        {
            "اتومبیل" => ("80202", "هزینه خودرو"),
            "هزینه‌های عمومی" => ("80212", "هزینه‌های عمومی و متفرقه"),
            "درآمد فروش" => ("60101", "فروش کالا"),
            "خرید کالا" => ("80201", "خرید کالا"),
            "چک‌های دریافتنی" => ("10301", "اسناد دریافتنی تجاری"),
            "تخفیف فروش" => ("60103", "تخفیفات فروش"),
            "چک‌های پرداختنی" => ("30101", "اسناد پرداختنی تجاری"),
            "برگشت از فروش" => ("60102", "برگشت از فروش"),
            "برگشت از خرید" => ("80203", "برگشت از خرید"),
            "تخفیف خرید" => ("80204", "تخفیفات خرید"),
            "تراز افتتاحیه" => ("903", "تراز افتتاحیه"),
            "هزینه سوخت (بنزین)" => ("80205", "هزینه سوخت و انرژی"),
            "حمل و نقل عمومی" => ("80206", "هزینه حمل و نقل"),
            "خوار و بار فروشی" => ("80207", "هزینه مواد غذایی و خواربار"),
            "میوه فروشی" => ("80210", "هزینه میوه"),
            "نان" => ("80211", "هزینه نان"),
            "رستوران و کافه" => ("80208", "هزینه پذیرایی و رستوران"),
            "قبض و اینترنت موبایل" => ("80209", "هزینه آب، برق، گاز و ارتباطات"),
            "هدیه و کادو" => ("80301", "هزینه هدایا و امور رفاهی"),
            _ => ((string?)null, (string?)null)
        };

        if (exact.Item1 != null)
            return (exact.Item1, exact.Item2, "مقصد مشخص؛ قابل انتقال", "این حساب با سرفصل استاندارد متناظر است؛ پیشنهاد برای تمام سطرهای این حساب یکسان است و ماهیت شخصی/شرکتی تاریخی جداگانه حفظ می‌شود.");

        return (null, null, "نیازمند بررسی", "برای این حساب هنوز مقصد استاندارد قابل اتکا مشخص نشده است؛ سطر بدون تغییر باقی می‌ماند.");
    }

    private async Task<Dictionary<int, (int Count, string Summary)>> GetOperationalReferenceSummaryAsync(
        int tenantId,
        int[] accountIds)
    {
        var references = new List<(int AccountId, string Kind)>();
        if (accountIds.Length == 0)
            return new Dictionary<int, (int Count, string Summary)>();

        void Add(IEnumerable<int?> ids, string kind)
        {
            references.AddRange(ids
                .Where(id => id.HasValue && accountIds.Contains(id.Value))
                .Select(id => (id!.Value, kind)));
        }

        Add(await _context.SetIncludingDeleted<MyFirstCoreApp.Domain.Entities.Banking.Payment>()
            .Where(x => x.TenantId == tenantId && x.BankAccountId.HasValue && accountIds.Contains(x.BankAccountId.Value))
            .Select(x => x.BankAccountId).ToListAsync(), "پرداخت/دریافت");

        Add(await _context.SetIncludingDeleted<MyFirstCoreApp.Domain.Entities.Banking.Cheque>()
            .Where(x => x.TenantId == tenantId && x.BankAccountId.HasValue && accountIds.Contains(x.BankAccountId.Value))
            .Select(x => x.BankAccountId).ToListAsync(), "چک");

        Add(await _context.SetIncludingDeleted<MyFirstCoreApp.Domain.Entities.Banking.BankFinancingPayment>()
            .Where(x => x.TenantId == tenantId && x.BankAccountId.HasValue && accountIds.Contains(x.BankAccountId.Value))
            .Select(x => x.BankAccountId).ToListAsync(), "پرداخت تسهیلات");

        var transfers = await _context.SetIncludingDeleted<MyFirstCoreApp.Domain.Entities.Banking.BankAccountTransfer>()
            .Where(x => x.TenantId == tenantId
                && (accountIds.Contains(x.FromBankAccountId) || accountIds.Contains(x.ToBankAccountId)))
            .Select(x => new { x.FromBankAccountId, x.ToBankAccountId })
            .ToListAsync();
        Add(transfers.Select(x => (int?)x.FromBankAccountId), "انتقال بانکی");
        Add(transfers.Select(x => (int?)x.ToBankAccountId), "انتقال بانکی");

        Add(await _context.SetIncludingDeleted<MyFirstCoreApp.Domain.Entities.Projects.ProjectExpensePayment>()
            .Where(x => x.TenantId == tenantId && accountIds.Contains(x.AccountId))
            .Select(x => (int?)x.AccountId).ToListAsync(), "پرداخت هزینه پروژه");

        Add(await _context.SetIncludingDeleted<MyFirstCoreApp.Domain.Entities.Projects.ProjectExpense>()
            .Where(x => x.TenantId == tenantId && accountIds.Contains(x.ExpenseAccountId))
            .Select(x => (int?)x.ExpenseAccountId).ToListAsync(), "حساب هزینه پروژه");

        var feeSettings = await _context.SetIncludingDeleted<MyFirstCoreApp.Domain.Entities.Tenancy.TenantPaymentSetting>()
            .AsNoTracking()
            .Where(x => x.TenantId == tenantId
                && ((x.CashFeeExpenseAccountId.HasValue && accountIds.Contains(x.CashFeeExpenseAccountId.Value))
                    || (x.BankTransferFeeExpenseAccountId.HasValue && accountIds.Contains(x.BankTransferFeeExpenseAccountId.Value))
                    || (x.CardFeeExpenseAccountId.HasValue && accountIds.Contains(x.CardFeeExpenseAccountId.Value))
                    || (x.PosFeeExpenseAccountId.HasValue && accountIds.Contains(x.PosFeeExpenseAccountId.Value))
                    || (x.InternetFeeExpenseAccountId.HasValue && accountIds.Contains(x.InternetFeeExpenseAccountId.Value))
                    || (x.OtherFeeExpenseAccountId.HasValue && accountIds.Contains(x.OtherFeeExpenseAccountId.Value))))
            .Select(x => new
            {
                x.Id, x.CashFeeExpenseAccountId, x.BankTransferFeeExpenseAccountId,
                x.CardFeeExpenseAccountId, x.PosFeeExpenseAccountId,
                x.InternetFeeExpenseAccountId, x.OtherFeeExpenseAccountId,
                x.IsDeleted, x.DeletedAt, x.DeletedBy
            }).ToListAsync();
        foreach (var setting in feeSettings)
        {
            void AddFeeReference(int? id, string kind)
            {
                if (id.HasValue && accountIds.Contains(id.Value))
                    rows.Add(new LegacyOperationalReferenceAudit
                    {
                        AccountId = id.Value, RecordId = setting.Id, Kind = kind,
                        IsDeleted = setting.IsDeleted, DeletedAt = setting.DeletedAt, DeletedBy = setting.DeletedBy,
                        Description = "تنظیم حساب هزینه کارمزد شرکت"
                    });
            }
            AddFeeReference(setting.CashFeeExpenseAccountId, "کارمزد وجه نقد");
            AddFeeReference(setting.BankTransferFeeExpenseAccountId, "کارمزد انتقال بانکی");
            AddFeeReference(setting.CardFeeExpenseAccountId, "کارمزد کارت به کارت");
            AddFeeReference(setting.PosFeeExpenseAccountId, "کارمزد کارتخوان");
            AddFeeReference(setting.InternetFeeExpenseAccountId, "کارمزد خدمات اینترنتی");
            AddFeeReference(setting.OtherFeeExpenseAccountId, "سایر کارمزدها");
        }

        var financings = await _context.SetIncludingDeleted<MyFirstCoreApp.Domain.Entities.Banking.BankFinancing>()
            .Where(x => x.TenantId == tenantId
                && (accountIds.Contains(x.DisbursementAccountId)
                    || accountIds.Contains(x.LiabilityAccountId)
                    || (x.InterestExpenseAccountId.HasValue && accountIds.Contains(x.InterestExpenseAccountId.Value))
                    || (x.LateFeeExpenseAccountId.HasValue && accountIds.Contains(x.LateFeeExpenseAccountId.Value))))
            .Select(x => new
            {
                x.DisbursementAccountId,
                x.LiabilityAccountId,
                x.InterestExpenseAccountId,
                x.LateFeeExpenseAccountId
            })
            .ToListAsync();
        Add(financings.Select(x => (int?)x.DisbursementAccountId), "حساب تسهیلات");
        Add(financings.Select(x => (int?)x.LiabilityAccountId), "حساب تسهیلات");
        Add(financings.Select(x => x.InterestExpenseAccountId), "حساب سود تسهیلات");
        Add(financings.Select(x => x.LateFeeExpenseAccountId), "حساب جریمه تسهیلات");

        var feeSettings = await _context.TenantPaymentSettings
            .IgnoreQueryFilters()
            .Where(x => x.TenantId == tenantId
                && ((x.CashFeeExpenseAccountId.HasValue && accountIds.Contains(x.CashFeeExpenseAccountId.Value))
                    || (x.BankTransferFeeExpenseAccountId.HasValue && accountIds.Contains(x.BankTransferFeeExpenseAccountId.Value))
                    || (x.CardFeeExpenseAccountId.HasValue && accountIds.Contains(x.CardFeeExpenseAccountId.Value))
                    || (x.PosFeeExpenseAccountId.HasValue && accountIds.Contains(x.PosFeeExpenseAccountId.Value))
                    || (x.InternetFeeExpenseAccountId.HasValue && accountIds.Contains(x.InternetFeeExpenseAccountId.Value))
                    || (x.OtherFeeExpenseAccountId.HasValue && accountIds.Contains(x.OtherFeeExpenseAccountId.Value))))
            .Select(x => new
            {
                x.CashFeeExpenseAccountId,
                x.BankTransferFeeExpenseAccountId,
                x.CardFeeExpenseAccountId,
                x.PosFeeExpenseAccountId,
                x.InternetFeeExpenseAccountId,
                x.OtherFeeExpenseAccountId
            })
            .ToListAsync();
        Add(feeSettings.Select(x => x.CashFeeExpenseAccountId), "تنظیمات کارمزد");
        Add(feeSettings.Select(x => x.BankTransferFeeExpenseAccountId), "تنظیمات کارمزد");
        Add(feeSettings.Select(x => x.CardFeeExpenseAccountId), "تنظیمات کارمزد");
        Add(feeSettings.Select(x => x.PosFeeExpenseAccountId), "تنظیمات کارمزد");
        Add(feeSettings.Select(x => x.InternetFeeExpenseAccountId), "تنظیمات کارمزد");
        Add(feeSettings.Select(x => x.OtherFeeExpenseAccountId), "تنظیمات کارمزد");

        return references
            .GroupBy(x => x.AccountId)
            .ToDictionary(
                g => g.Key,
                g =>
                {
                    var counts = g.GroupBy(x => x.Kind).ToDictionary(x => x.Key, x => x.Count());
                    return (
                        Count: counts.Values.Sum(),
                        Summary: string.Join("، ", counts.OrderBy(x => x.Key).Select(x => $"{x.Key}: {x.Value:N0}")));
                });
    }

    private async Task<List<LegacyOperationalReferenceAudit>> GetOperationalReferenceAuditAsync(int tenantId, int[] accountIds)
    {
        var rows = new List<LegacyOperationalReferenceAudit>();
        if (accountIds.Length == 0) return rows;

        rows.AddRange(await _context.SetIncludingDeleted<MyFirstCoreApp.Domain.Entities.Banking.Payment>()
            .AsNoTracking().Where(x => x.TenantId == tenantId && x.BankAccountId.HasValue && accountIds.Contains(x.BankAccountId.Value))
            .Select(x => new LegacyOperationalReferenceAudit { AccountId = x.BankAccountId!.Value, RecordId = x.Id, Kind = "پرداخت/دریافت", IsDeleted = x.IsDeleted, DeletedAt = x.DeletedAt, DeletedBy = x.DeletedBy, Description = $"شماره {x.Number} | مبلغ {x.Amount}" }).ToListAsync());

        rows.AddRange(await _context.SetIncludingDeleted<MyFirstCoreApp.Domain.Entities.Banking.Cheque>()
            .AsNoTracking().Where(x => x.TenantId == tenantId && x.BankAccountId.HasValue && accountIds.Contains(x.BankAccountId.Value))
            .Select(x => new LegacyOperationalReferenceAudit { AccountId = x.BankAccountId!.Value, RecordId = x.Id, Kind = "چک", IsDeleted = x.IsDeleted, DeletedAt = x.DeletedAt, DeletedBy = x.DeletedBy, Description = $"شماره چک {x.ChequeNumber} | مبلغ {x.Amount}" }).ToListAsync());

        rows.AddRange(await _context.SetIncludingDeleted<MyFirstCoreApp.Domain.Entities.Banking.BankFinancingPayment>()
            .AsNoTracking().Where(x => x.TenantId == tenantId && x.BankAccountId.HasValue && accountIds.Contains(x.BankAccountId.Value))
            .Select(x => new LegacyOperationalReferenceAudit { AccountId = x.BankAccountId!.Value, RecordId = x.Id, Kind = "پرداخت تسهیلات", IsDeleted = x.IsDeleted, DeletedAt = x.DeletedAt, DeletedBy = x.DeletedBy, Description = $"تسهیلات {x.BankFinancingId} | مبلغ {x.Amount}" }).ToListAsync());

        var transfers = await _context.SetIncludingDeleted<MyFirstCoreApp.Domain.Entities.Banking.BankAccountTransfer>()
            .AsNoTracking().Where(x => x.TenantId == tenantId && (accountIds.Contains(x.FromBankAccountId) || accountIds.Contains(x.ToBankAccountId)))
            .Select(x => new { x.Id, x.FromBankAccountId, x.ToBankAccountId, x.Number, x.Amount, x.IsDeleted, x.DeletedAt, x.DeletedBy }).ToListAsync();
        foreach (var x in transfers)
        {
            if (accountIds.Contains(x.FromBankAccountId)) rows.Add(new LegacyOperationalReferenceAudit { AccountId = x.FromBankAccountId, RecordId = x.Id, Kind = "انتقال بانکی (مبدأ)", IsDeleted = x.IsDeleted, DeletedAt = x.DeletedAt, DeletedBy = x.DeletedBy, Description = $"شماره {x.Number} | مبلغ {x.Amount}" });
            if (accountIds.Contains(x.ToBankAccountId)) rows.Add(new LegacyOperationalReferenceAudit { AccountId = x.ToBankAccountId, RecordId = x.Id, Kind = "انتقال بانکی (مقصد)", IsDeleted = x.IsDeleted, DeletedAt = x.DeletedAt, DeletedBy = x.DeletedBy, Description = $"شماره {x.Number} | مبلغ {x.Amount}" });
        }

        rows.AddRange(await _context.SetIncludingDeleted<MyFirstCoreApp.Domain.Entities.Projects.ProjectExpensePayment>()
            .AsNoTracking().Where(x => x.TenantId == tenantId && accountIds.Contains(x.AccountId))
            .Select(x => new LegacyOperationalReferenceAudit { AccountId = x.AccountId, RecordId = x.Id, Kind = "پرداخت هزینه پروژه", IsDeleted = x.IsDeleted, DeletedAt = x.DeletedAt, DeletedBy = x.DeletedBy, Description = $"هزینه {x.ProjectExpenseId} | تاریخ {x.Date} | مبلغ {x.Amount}" }).ToListAsync());

        rows.AddRange(await _context.SetIncludingDeleted<MyFirstCoreApp.Domain.Entities.Projects.ProjectExpense>()
            .AsNoTracking().Where(x => x.TenantId == tenantId && accountIds.Contains(x.ExpenseAccountId))
            .Select(x => new LegacyOperationalReferenceAudit { AccountId = x.ExpenseAccountId, RecordId = x.Id, Kind = "حساب هزینه پروژه", IsDeleted = x.IsDeleted, DeletedAt = x.DeletedAt, DeletedBy = x.DeletedBy, Description = $"هزینه شماره {x.Number} | تاریخ {x.Date} | مبلغ {x.Amount} | ماهیت {x.AccountingScope}" }).ToListAsync());

        var financings = await _context.SetIncludingDeleted<MyFirstCoreApp.Domain.Entities.Banking.BankFinancing>()
            .AsNoTracking().Where(x => x.TenantId == tenantId && (accountIds.Contains(x.DisbursementAccountId) || accountIds.Contains(x.LiabilityAccountId) || (x.InterestExpenseAccountId.HasValue && accountIds.Contains(x.InterestExpenseAccountId.Value)) || (x.LateFeeExpenseAccountId.HasValue && accountIds.Contains(x.LateFeeExpenseAccountId.Value))))
            .Select(x => new { x.Id, x.Title, x.DisbursementAccountId, x.LiabilityAccountId, x.InterestExpenseAccountId, x.LateFeeExpenseAccountId, x.IsDeleted, x.DeletedAt, x.DeletedBy }).ToListAsync();
        foreach (var x in financings)
        {
            void AddReference(int? id, string kind)
            {
                if (id.HasValue && accountIds.Contains(id.Value))
                    rows.Add(new LegacyOperationalReferenceAudit { AccountId = id.Value, RecordId = x.Id, Kind = kind, IsDeleted = x.IsDeleted, DeletedAt = x.DeletedAt, DeletedBy = x.DeletedBy, Description = x.Title });
            }
            AddReference(x.DisbursementAccountId, "حساب پرداخت تسهیلات");
            AddReference(x.LiabilityAccountId, "حساب بدهی تسهیلات");
            AddReference(x.InterestExpenseAccountId, "حساب سود تسهیلات");
            AddReference(x.LateFeeExpenseAccountId, "حساب جریمه تسهیلات");
        }
        return rows.OrderBy(x => x.AccountId).ThenBy(x => x.Kind).ThenBy(x => x.RecordId).ToList();
    }

    private static readonly string[] LegacyAuditAccountNames =
    {
        "خرید کالا", "چک‌های دریافتنی", "هزینه‌های عمومی", "هزینه سوخت (بنزین)",
        "اتومبیل", "میوه فروشی", "خوار و بار فروشی", "رستوران و کافه",
        "قبض و اینترنت موبایل", "حمل و نقل عمومی", "نان", "هدیه و کادو",
        "پرداختنی", "سود بانکی", "دریافتنی", "چک‌های پرداختنی",
        "درآمد فروش", "تخفیف فروش", "برگشت از فروش", "برگشت از خرید",
        "تخفیف خرید", "تراز افتتاحیه", "بانک", "بانک تجارت حساب حقوق شرکت یلدا"
    };

    private sealed class LegacyOperationalReferenceAudit
    {
        public int AccountId { get; set; }
        public int RecordId { get; set; }
        public string Kind { get; set; } = string.Empty;
        public bool IsDeleted { get; set; }
        public DateTime? DeletedAt { get; set; }
        public string? DeletedBy { get; set; }
        public string Description { get; set; } = string.Empty;
    }

    private sealed class LegacyExportLine
    {
        public int AccountId { get; set; }
        public int TransactionId { get; set; }
        public int TransactionNumber { get; set; }
        public DateOnly TransactionDate { get; set; }
        public bool IsPosted { get; set; }
        public string? ReferenceType { get; set; }
        public int? ReferenceId { get; set; }
        public string? TransactionDescription { get; set; }
        public int LineNumber { get; set; }
        public int LineId { get; set; }
        public string Scope { get; set; } = string.Empty;
        public decimal Debit { get; set; }
        public decimal Credit { get; set; }
        public string? LineDescription { get; set; }
        public string? ContactName { get; set; }
        public bool IsLineDeleted { get; set; }
        public bool IsTransactionDeleted { get; set; }
        public DateTime? LineDeletedAt { get; set; }
        public string? LineDeletedBy { get; set; }
        public DateTime? TransactionDeletedAt { get; set; }
        public string? TransactionDeletedBy { get; set; }
    }

    private sealed class LegacyExportCounterpart
    {
        public int TransactionId { get; set; }
        public int AccountId { get; set; }
        public string? AccountCode { get; set; }
        public string AccountName { get; set; } = string.Empty;
        public decimal Debit { get; set; }
        public decimal Credit { get; set; }
        public bool IsLineDeleted { get; set; }
        public bool IsTransactionDeleted { get; set; }
        public bool IsAccountDeleted { get; set; }
    }

    private sealed class InvoiceSourceInfo
    {
        public int Id { get; set; }
        public int Number { get; set; }
        public string? SupplierInvoiceNumber { get; set; }
        public string InvoiceType { get; set; } = string.Empty;
        public string? ContactName { get; set; }
        public decimal TotalAmount { get; set; }
    }

    private sealed class ChequeSourceInfo
    {
        public int Id { get; set; }
        public string ChequeNumber { get; set; } = string.Empty;
        public string Direction { get; set; } = string.Empty;
        public decimal Amount { get; set; }
        public string? ContactName { get; set; }
        public int? InvoiceNumber { get; set; }
        public string AccountingScope { get; set; } = string.Empty;
    }

    private sealed class PaymentSourceInfo
    {
        public int Id { get; set; }
        public int Number { get; set; }
        public decimal Amount { get; set; }
        public decimal AllocatedAmount { get; set; }
        public string? ContactName { get; set; }
        public string? BankAccountName { get; set; }
        public string BankOwnershipScope { get; set; } = "Unclassified";
        public List<PaymentAllocationSourceInfo> Allocations { get; set; } = new();
    }

    private sealed class PaymentAllocationSourceInfo
    {
        public int InvoiceNumber { get; set; }
        public string InvoiceType { get; set; } = string.Empty;
        public decimal Amount { get; set; }
    }

    private sealed class FinancingSourceInfo
    {
        public int Id { get; set; }
        public string Title { get; set; } = string.Empty;
        public string? ContractNumber { get; set; }
        public decimal OriginalPrincipalAmount { get; set; }
        public bool IsClosed { get; set; }
        public List<FinancingInstallmentSourceInfo> Installments { get; set; } = new();
    }

    private sealed class FinancingInstallmentSourceInfo
    {
        public DateOnly DueDate { get; set; }
        public decimal? PrincipalAmount { get; set; }
        public decimal SettledPrincipal { get; set; }
    }

    private sealed class FinancingPaymentSourceInfo
    {
        public int Id { get; set; }
        public int FinancingId { get; set; }
        public DateOnly Date { get; set; }
        public decimal Amount { get; set; }
        public decimal BankFee { get; set; }
        public string Status { get; set; } = string.Empty;
        public decimal PrincipalPaid { get; set; }
        public decimal InterestPaid { get; set; }
        public decimal LateFeePaid { get; set; }
        public string? BankAccountName { get; set; }
    }

    private sealed class ProjectExpenseSourceInfo
    {
        public int Id { get; set; }
        public int Number { get; set; }
        public decimal Amount { get; set; }
        public decimal PaidAmount { get; set; }
        public int PaymentCount { get; set; }
        public string Description { get; set; } = string.Empty;
        public string ExpenseAccountName { get; set; } = string.Empty;
        public string AccountingScope { get; set; } = string.Empty;
    }

    private sealed class BankTransferSourceInfo
    {
        public int Id { get; set; }
        public int Number { get; set; }
        public DateOnly Date { get; set; }
        public decimal Amount { get; set; }
        public decimal BankFee { get; set; }
        public string FromAccountName { get; set; } = string.Empty;
        public string ToAccountName { get; set; } = string.Empty;
        public string Status { get; set; } = string.Empty;
    }

    private sealed class ProjectExpensePaymentSourceInfo
    {
        public int Id { get; set; }
        public int ExpenseId { get; set; }
        public int ExpenseNumber { get; set; }
        public decimal Amount { get; set; }
        public decimal BankFee { get; set; }
        public decimal ExpenseAmount { get; set; }
        public decimal ExpensePaidAmount { get; set; }
        public int ExpensePaymentCount { get; set; }
        public string ExpenseDescription { get; set; } = string.Empty;
        public string BankAccountName { get; set; } = string.Empty;
        public string BankOwnershipScope { get; set; } = "Unclassified";
        public string AccountingScope { get; set; } = string.Empty;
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
