using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using MyFirstCoreApp.Application.Common.Interfaces;
using MyFirstCoreApp.Areas.Accounting.ViewModels.AccountChartTemplate;
using MyFirstCoreApp.Domain.Entities.Accounting;
using MyFirstCoreApp.Domain.Enums;
using MyFirstCoreApp.Infrastructure.Accounting;
using MyFirstCoreApp.Infrastructure.Persistence;

namespace MyFirstCoreApp.Areas.Accounting.Controllers;

[Area("Accounting")]
[Authorize]
public class AccountChartTemplateController : Controller
{
    private readonly ApplicationDbContext _context;
    private readonly ICurrentTenant _currentTenant;

    public AccountChartTemplateController(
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

        return View(await BuildPreviewAsync(tenantId.Value));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Policy = "Account.Create")]
    public async Task<IActionResult> Import()
    {
        var tenantId = _currentTenant.TenantId;
        if (!tenantId.HasValue) return Forbid();

        // پیش‌نمایش و اعمال تغییرات در یک تراکنش Serializable انجام می‌شوند
        // تا بین کنترل گردش حساب و اصلاح ساختار، ثبت هم‌زمانی وارد نشود.
        await using var transaction = await _context.Database.BeginTransactionAsync(
            System.Data.IsolationLevel.Serializable);

        var preview = await BuildPreviewAsync(tenantId.Value);
        if (!preview.CanImport)
        {
            await transaction.RollbackAsync();
            TempData["Error"] = preview.BlockReason ?? "امکان بارگذاری الگو وجود ندارد.";
            return View("Index", preview);
        }

        try
        {
            var nodes = AccountChartTemplate.GetNodes();
            var groupNodes = nodes.Where(x => x.LevelNumber == 1).ToList();

            var categories = await _context.AccountCategories
                .Where(x => x.TenantId == tenantId.Value)
                .ToListAsync();

            var categoryByGroup = new Dictionary<string, AccountCategory>();
            foreach (var group in groupNodes)
            {
                var categoryCode = AccountChartTemplate.CategoryCodePrefix + group.Code;
                var category = categories.FirstOrDefault(x => x.Code == categoryCode);

                if (category == null)
                {
                    category = new AccountCategory
                    {
                        TenantId = tenantId.Value,
                        Code = categoryCode,
                        Name = group.Name,
                        Description = "دسته‌بندی سیستمی گروه حساب در الگوی کدینگ",
                        DefaultAccountType = AccountType.General,
                        IsActive = true,
                        SortOrder = int.Parse(group.Code)
                    };
                    _context.AccountCategories.Add(category);
                }

                categoryByGroup.Add(group.Code, category);
            }

            await _context.SaveChangesAsync();

            var existingAccounts = await _context.Accounts
                .Where(x => x.TenantId == tenantId.Value && x.Code != null)
                .ToListAsync();

            var accountByCode = existingAccounts
                .Where(x => x.LevelNumber > 0)
                .ToDictionary(x => x.Code!, x => x, StringComparer.Ordinal);

            // اصلاح مجوز ثبت حساب‌های موجودی که در نسخه جدید والد شده‌اند؛
            // BuildPreview فقط در صورت نداشتن گردش، این تغییر را مجاز می‌داند.
            var expectedPostingByCode = nodes.ToDictionary(
                x => x.Code,
                x => !nodes.Any(child => child.ParentCode == x.Code),
                StringComparer.Ordinal);

            foreach (var existing in accountByCode.Values)
            {
                if (expectedPostingByCode.TryGetValue(existing.Code!, out var expectedPosting))
                {
                    // حساب‌های تفصیلی عملیاتی (مانند حساب‌های بانکی شخصی) ممکن است
                    // زیر یک برگ الگو ایجاد شده باشند؛ والد دارای فرزند نباید محل ثبت باشد.
                    var hasExistingChildren = existingAccounts.Any(x => x.ParentId == existing.Id);
                    existing.IsPostingAllowed = expectedPosting && !hasExistingChildren;
                }
            }

            foreach (var node in nodes.OrderBy(x => x.LevelNumber).ThenBy(x => x.Code, StringComparer.Ordinal))
            {
                if (accountByCode.ContainsKey(node.Code))
                    continue;

                Account? parent = null;
                if (node.ParentCode != null)
                    parent = accountByCode[node.ParentCode];

                var groupCode = node.Code[..1];
                var account = new Account
                {
                    TenantId = tenantId.Value,
                    Name = node.Name,
                    Code = node.Code,
                    LevelNumber = node.LevelNumber,
                    Parent = parent,
                    Nature = node.Nature,
                    IsPostingAllowed = !nodes.Any(x => x.ParentCode == node.Code),
                    AccountCategoryId = categoryByGroup[groupCode].Id,
                    AccountType = AccountType.General,
                    IsActive = true,
                    IsDefault = false,
                    Description = "ثبت‌شده از الگوی پایه کدینگ حسابداری"
                };

                _context.Accounts.Add(account);
                accountByCode.Add(node.Code, account);
            }

            await _context.SaveChangesAsync();
            await transaction.CommitAsync();

            var importedCount = preview.NewCount;
            var updatedCount = preview.UpdateCount;
            TempData["Success"] = $"الگوی کدینگ با موفقیت بارگذاری شد. {importedCount:N0} حساب جدید ایجاد و {updatedCount:N0} حساب والد از نظر مجوز ثبت اصلاح شد؛ {preview.ExistingCount:N0} حساب موجود بدون تغییر باقی ماند.";
            return RedirectToAction(nameof(Index));
        }
        catch (Exception)
        {
            await transaction.RollbackAsync();
            TempData["Error"] = "بارگذاری الگو انجام نشد. هیچ تغییری از این عملیات در دیتابیس باقی نماند؛ لطفاً تنظیمات و تعارض کدها را بررسی کنید.";
            return RedirectToAction(nameof(Index));
        }
    }

    private async Task<AccountChartTemplateViewModel> BuildPreviewAsync(int tenantId)
    {
        var nodes = AccountChartTemplate.GetNodes();
        var model = new AccountChartTemplateViewModel
        {
            TotalCount = nodes.Count
        };

        var setting = await _context.AccountCodingSettings
            .Include(x => x.Levels)
            .SingleOrDefaultAsync(x => x.TenantId == tenantId);

        var expectedLengths = new[] { 1, 2, 2, 2 };
        if (setting == null)
        {
            model.BlockReason = "ابتدا تنظیمات کدینگ حسابداری شرکت را ذخیره کنید.";
        }
        else
        {
            var levels = setting.Levels.ToDictionary(x => x.LevelNumber, x => x);
            var valid = expectedLengths.Select((length, index) =>
                levels.TryGetValue(index + 1, out var level) && level.CodeLength == length).All(x => x);

            if (!valid)
                model.BlockReason = "برای این الگو، طول کد سطوح اول تا چهارم باید به‌ترتیب ۱، ۲، ۲ و ۲ رقم باشد. تنظیمات کدینگ را اصلاح کنید.";
            else
                model.SettingsReady = true;
        }

        // همه حساب‌ها را می‌خوانیم تا زیرحساب‌های عملیاتی بدون کد نیز در کنترل ساختار دیده شوند.
        var accounts = await _context.Accounts
            .Where(x => x.TenantId == tenantId)
            .ToListAsync();

        var accountsByCode = accounts
            .Where(x => x.Code != null)
            .GroupBy(x => x.Code!, StringComparer.Ordinal)
            .ToDictionary(x => x.Key, x => x.ToList(), StringComparer.Ordinal);

        var accountIds = accounts.Select(x => x.Id).ToArray();
        var accountsWithLines = await _context.TransactionLines
            .Where(x => x.TenantId == tenantId && accountIds.Contains(x.AccountId))
            .Select(x => x.AccountId)
            .Distinct()
            .ToListAsync();
        var accountsWithLinesSet = accountsWithLines.ToHashSet();

        // وابستگی‌های عملیاتی مستقیم به حساب‌ها؛ صرفاً کنترل TransactionLines کافی نیست.
        // این ارجاعات ممکن است در فرم‌ها و تنظیمات ماژول‌ها استفاده شوند، حتی اگر سندی نساخته باشند.
        var candidateParentIds = nodes
            .Where(x => nodes.Any(child => child.ParentCode == x.Code))
            .SelectMany(x => accountsByCode.TryGetValue(x.Code, out var matches) && matches.Count == 1
                ? matches
                : Enumerable.Empty<MyFirstCoreApp.Domain.Entities.Accounting.Account>())
            .Select(x => x.Id)
            .ToHashSet();

        var operationalReferences = new Dictionary<int, List<string>>();
        void AddOperationalReference(int? accountId, string source)
        {
            if (!accountId.HasValue || !candidateParentIds.Contains(accountId.Value))
                return;

            if (!operationalReferences.TryGetValue(accountId.Value, out var sources))
                operationalReferences[accountId.Value] = sources = new List<string>();

            if (!sources.Contains(source))
                sources.Add(source);
        }

        var financingReferences = await _context.BankFinancings
            .Where(x => x.TenantId == tenantId)
            .Select(x => new
            {
                x.DisbursementAccountId,
                x.LiabilityAccountId,
                x.InterestExpenseAccountId,
                x.LateFeeExpenseAccountId
            }).ToListAsync();

        foreach (var item in financingReferences)
        {
            AddOperationalReference(item.DisbursementAccountId, "حساب دریافت اصل تسهیلات");
            AddOperationalReference(item.LiabilityAccountId, "حساب بدهی تسهیلات");
            AddOperationalReference(item.InterestExpenseAccountId, "حساب هزینه سود تسهیلات");
            AddOperationalReference(item.LateFeeExpenseAccountId, "حساب هزینه جرائم تسهیلات");
        }

        var paymentSettingsReferences = await _context.TenantPaymentSettings
            .Where(x => x.TenantId == tenantId)
            .Select(x => new
            {
                x.CashFeeExpenseAccountId,
                x.BankTransferFeeExpenseAccountId,
                x.CardFeeExpenseAccountId,
                x.PosFeeExpenseAccountId,
                x.InternetFeeExpenseAccountId,
                x.OtherFeeExpenseAccountId
            }).ToListAsync();

        foreach (var item in paymentSettingsReferences)
        {
            AddOperationalReference(item.CashFeeExpenseAccountId, "تنظیمات کارمزد پرداخت نقدی");
            AddOperationalReference(item.BankTransferFeeExpenseAccountId, "تنظیمات کارمزد انتقال بانکی");
            AddOperationalReference(item.CardFeeExpenseAccountId, "تنظیمات کارمزد کارت‌به‌کارت");
            AddOperationalReference(item.PosFeeExpenseAccountId, "تنظیمات کارمزد کارت‌خوان");
            AddOperationalReference(item.InternetFeeExpenseAccountId, "تنظیمات کارمزد پرداخت اینترنتی");
            AddOperationalReference(item.OtherFeeExpenseAccountId, "تنظیمات سایر کارمزدها");
        }

        var projectExpenseAccountIds = await _context.ProjectExpenses
            .Where(x => x.TenantId == tenantId)
            .Select(x => x.ExpenseAccountId)
            .Distinct().ToListAsync();
        foreach (var id in projectExpenseAccountIds)
            AddOperationalReference(id, "حساب هزینه پروژه");

        var projectPaymentAccountIds = await _context.ProjectExpensePayments
            .Where(x => x.TenantId == tenantId)
            .Select(x => x.AccountId)
            .Distinct().ToListAsync();
        foreach (var id in projectPaymentAccountIds)
            AddOperationalReference(id, "حساب پرداخت هزینه پروژه");

        var transferReferences = await _context.BankAccountTransfers
            .Where(x => x.TenantId == tenantId)
            .Select(x => new { x.FromBankAccountId, x.ToBankAccountId })
            .ToListAsync();
        foreach (var item in transferReferences)
        {
            AddOperationalReference(item.FromBankAccountId, "حساب مبدأ انتقال بانکی");
            AddOperationalReference(item.ToBankAccountId, "حساب مقصد انتقال بانکی");
        }

        var paymentBankAccountIds = await _context.Payments
            .Where(x => x.TenantId == tenantId && x.BankAccountId.HasValue)
            .Select(x => x.BankAccountId)
            .Distinct().ToListAsync();
        foreach (var id in paymentBankAccountIds)
            AddOperationalReference(id, "حساب بانکی پرداخت");

        var chequeBankAccountIds = await _context.Cheques
            .Where(x => x.TenantId == tenantId && x.BankAccountId.HasValue)
            .Select(x => x.BankAccountId)
            .Distinct().ToListAsync();
        foreach (var id in chequeBankAccountIds)
            AddOperationalReference(id, "حساب بانکی چک");

        var financingPaymentBankAccountIds = await _context.BankFinancingPayments
            .Where(x => x.TenantId == tenantId && x.BankAccountId.HasValue)
            .Select(x => x.BankAccountId)
            .Distinct().ToListAsync();
        foreach (var id in financingPaymentBankAccountIds)
            AddOperationalReference(id, "حساب بانکی پرداخت قسط تسهیلات");

        var categories = await _context.AccountCategories
            .Where(x => x.TenantId == tenantId && x.Code != null)
            .ToListAsync();

        foreach (var group in nodes.Where(x => x.LevelNumber == 1))
        {
            var categoryCode = AccountChartTemplate.CategoryCodePrefix + group.Code;
            var categoryMatches = categories.Where(x => x.Code == categoryCode).ToList();
            if (categoryMatches.Count > 1)
            {
                model.Conflicts.Add($"برای کد دسته‌بندی رزروشده «{categoryCode}» بیش از یک رکورد وجود دارد.");
            }
            else if (categoryMatches.Count == 1 &&
                (categoryMatches[0].Name != group.Name || categoryMatches[0].DefaultAccountType != AccountType.General))
            {
                model.Conflicts.Add($"کد دسته‌بندی رزروشده «{categoryCode}» قبلاً با مشخصات دیگری استفاده شده است.");
            }
        }

        foreach (var node in nodes.OrderBy(x => x.LevelNumber).ThenBy(x => x.Code, StringComparer.Ordinal))
        {
            var status = "جدید";
            var isConflict = false;

            if (accountsByCode.TryGetValue(node.Code, out var matches))
            {
                if (matches.Count != 1 || matches[0].LevelNumber == 0)
                {
                    status = "تعارض کد";
                    isConflict = true;
                    model.Conflicts.Add($"کد «{node.Code}» قبلاً برای یک حساب عملیاتی یا چند حساب استفاده شده است.");
                }
                else
                {
                    var existing = matches[0];
                    var parentMatches = node.ParentCode == null
                        ? existing.ParentId == null
                        : accountsByCode.TryGetValue(node.ParentCode, out var parents)
                            && parents.Count == 1
                            && existing.ParentId == parents[0].Id;

                    var hasChildren = accounts.Any(x => x.ParentId == existing.Id);
                    var expectedPostingAllowed = !nodes.Any(x => x.ParentCode == node.Code) && !hasChildren;
                    var hasLines = accountsWithLinesSet.Contains(existing.Id);
                    var postingMismatch = existing.IsPostingAllowed != expectedPostingAllowed;
                    var hasOperationalReferences = operationalReferences.TryGetValue(existing.Id, out var referenceSources);
                    var structuralConflict = expectedPostingAllowed && hasChildren;
                    var unsafePostingChange = postingMismatch &&
                        ((expectedPostingAllowed && hasChildren)
                         || (!expectedPostingAllowed && hasLines)
                         || (!expectedPostingAllowed && hasOperationalReferences));

                    if (existing.Name != node.Name
                        || existing.LevelNumber != node.LevelNumber
                        || !parentMatches
                        || existing.Nature != node.Nature
                        || existing.AccountType != AccountType.General
                        || structuralConflict
                        || unsafePostingChange)
                    {
                        status = "تعارض مشخصات";
                        isConflict = true;
                        var dependencyMessage = hasOperationalReferences && referenceSources != null
                            ? $" وابستگی‌های مستقیم: {string.Join("، ", referenceSources)}."
                            : string.Empty;
                        model.Conflicts.Add($"حساب کد «{node.Code}» از نظر نام، سطح، والد، ماهیت یا ساختار ثبت با الگو مطابقت ندارد. اگر حساب گردش، وابستگی عملیاتی یا زیرحساب خارج از الگو دارد، تغییر ساختاری آن خودکار انجام نمی‌شود.{dependencyMessage}");
                    }
                    else if (postingMismatch)
                    {
                        status = "اصلاح ساختار";
                        model.UpdateCount++;
                    }
                    else
                    {
                        status = "موجود";
                        model.ExistingCount++;
                    }
                }
            }

            model.Rows.Add(new AccountChartTemplateRowViewModel
            {
                Code = node.Code,
                Name = node.Name,
                LevelNumber = node.LevelNumber,
                ParentCode = node.ParentCode,
                NatureName = node.Nature switch
                {
                    AccountNature.Debit => "بدهکار",
                    AccountNature.Credit => "بستانکار",
                    _ => "خنثی"
                },
                Status = status,
                IsConflict = isConflict
            });
        }

        model.NewCount = model.Rows.Count(x => x.Status == "جدید");
        model.ConflictCount = model.Conflicts.Count;

        if (model.BlockReason == null && model.ConflictCount > 0)
            model.BlockReason = "برای جلوگیری از تغییر اطلاعات قبلی، بارگذاری تا رفع تعارض‌های زیر متوقف شده است.";

        model.CanImport = model.SettingsReady && model.ConflictCount == 0
            && (model.NewCount > 0 || model.UpdateCount > 0);
        if (model.SettingsReady && model.ConflictCount == 0
            && model.NewCount == 0 && model.UpdateCount == 0)
            model.BlockReason = "تمام حساب‌های این الگو قبلاً ایجاد شده‌اند؛ تغییر یا حساب جدیدی برای بارگذاری وجود ندارد.";

        return model;
    }
}
