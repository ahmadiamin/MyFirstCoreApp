using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using MyFirstCoreApp.Application.Common.Interfaces;
using MyFirstCoreApp.Application.Common.Models;
using MyFirstCoreApp.Areas.Accounting.ViewModels.Account;
using MyFirstCoreApp.Domain.Entities.Accounting;
using MyFirstCoreApp.Domain.Enums;
using MyFirstCoreApp.Extensions;
using MyFirstCoreApp.Infrastructure.Persistence;

namespace MyFirstCoreApp.Areas.Accounting.Controllers;

[Area("Accounting")]
[Authorize]
public class AccountsController : Controller
{
    private readonly ApplicationDbContext _context;
    private readonly ICurrentTenant _currentTenant;
    private readonly IAccountCodingService _accountCodingService;

    public AccountsController(
        ApplicationDbContext context,
        ICurrentTenant currentTenant,
        IAccountCodingService accountCodingService)
    {
        _context = context;
        _currentTenant = currentTenant;
        _accountCodingService = accountCodingService;
    }

    // GET: /Accounting/Accounts
    [Authorize(Policy = "Account.View")]
    public async Task<IActionResult> Index()
    {
        var tenantId = _currentTenant.TenantId;
        if (!tenantId.HasValue) return Forbid();

        var items = await _context.Accounts
            .Where(x => x.TenantId == tenantId.Value)
            .Include(x => x.AccountCategory)
            .OrderBy(x => x.AccountCategory.SortOrder)
            .ThenBy(x => x.Name)
            .Select(x => new AccountListViewModel
            {
                Id = x.Id,
                Name = x.Name,
                Code = x.Code,
                LevelNumber = x.LevelNumber,
                ParentName = x.Parent != null ? x.Parent.Name : null,
                NatureName = GetAccountNatureName(x.Nature),
                IsPostingAllowed = x.IsPostingAllowed,
                CategoryName = x.AccountCategory.Name,
                AccountTypeName = GetAccountTypeName(x.AccountType),
                BankName = x.BankName,
                AccountNumber = x.AccountNumber,
                CurrentBalance = _context.TransactionLines
                    .Where(l => l.TenantId == tenantId.Value && l.AccountId == x.Id
                        && l.Transaction.TenantId == tenantId.Value && l.Transaction.IsPosted)
                    .Sum(l => (decimal?)(l.Debit - l.Credit)) ?? 0,
                IsActive = x.IsActive,
                IsDefault = x.IsDefault
            })
            .ToListAsync();

        return View(items);
    }

    // GET: /Accounting/Accounts/Tree
    [Authorize(Policy = "Account.View")]
    public IActionResult Tree() => View();

    // GET: /Accounting/Accounts/GetTreeData
    [HttpGet]
    [Authorize(Policy = "Account.View")]
    public async Task<IActionResult> GetTreeData()
    {
        var tenantId = _currentTenant.TenantId;
        if (!tenantId.HasValue) return Forbid();

        var maxLevel = await _context.AccountCodingLevels
            .Where(x => x.TenantId == tenantId.Value)
            .Select(x => (int?)x.LevelNumber)
            .MaxAsync() ?? 0;

        var accounts = await _context.Accounts
            .AsNoTracking()
            .Where(x => x.TenantId == tenantId.Value)
            .OrderBy(x => x.Code)
            .Select(x => new
            {
                id = x.Id,
                parentId = x.ParentId,
                code = x.Code,
                name = x.Name,
                levelNumber = x.LevelNumber,
                nature = (int)x.Nature,
                natureName = GetAccountNatureName(x.Nature),
                isPostingAllowed = x.IsPostingAllowed,
                isActive = x.IsActive,
                accountTypeName = GetAccountTypeName(x.AccountType),
                hasTransactions = _context.TransactionLines.Any(l =>
                    l.TenantId == tenantId.Value && l.AccountId == x.Id && !l.IsDeleted)
            })
            .ToListAsync();

        var parentIds = accounts.Where(x => x.parentId.HasValue)
            .Select(x => x.parentId!.Value).ToHashSet();

        return Json(new
        {
            maxLevel,
            accounts = accounts.Select(x => new
            {
                x.id, x.parentId, x.code, x.name, x.levelNumber, x.nature,
                x.natureName, x.isPostingAllowed, x.isActive, x.accountTypeName,
                x.hasTransactions, hasChildren = parentIds.Contains(x.id)
            })
        });
    }

    // GET: /Accounting/Accounts/Create
    [Authorize(Policy = "Account.Create")]
    public async Task<IActionResult> Create(int? parentId = null)
    {
        var model = new AccountFormViewModel();
        if (parentId.HasValue)
        {
            var tenantId = _currentTenant.TenantId;
            if (!tenantId.HasValue) return Forbid();

            var parent = await _context.Accounts.FirstOrDefaultAsync(x =>
                x.Id == parentId.Value && x.TenantId == tenantId.Value);
            if (parent == null) return NotFound();

            model.ParentId = parent.Id;
            model.LevelNumber = parent.LevelNumber + 1;
            model.AccountCategoryId = parent.AccountCategoryId;
            model.AccountType = parent.AccountType;
            model.Nature = parent.Nature;
            model.IsPostingAllowed = true;
        }

        await PopulateFormOptionsAsync(model);
        return View(model);
    }

    // POST: /Accounting/Accounts/Create
    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Policy = "Account.Create")]
    public async Task<IActionResult> Create(AccountFormViewModel model)
    {
        var tenantId = _currentTenant.TenantId;
        if (!tenantId.HasValue) return Forbid();

        if (!ModelState.IsValid)
        {
            await PopulateFormOptionsAsync(model);
            return View(model);
        }

        // اگه IsDefault = true، بقیه‌ی حساب‌های هم‌نوع رو از پیش‌فرض بودن دربیار
        if (model.IsDefault)
        {
            var defaults = await _context.Accounts
                .Where(x => x.TenantId == tenantId.Value && x.AccountType == model.AccountType && x.IsDefault)
                .ToListAsync();
            foreach (var d in defaults) d.IsDefault = false;
        }

        var entity = new Account
        {
            TenantId = tenantId.Value,
            Name = model.Name.Trim(),
            Code = model.Code?.Trim(),
            Description = model.Description?.Trim(),
            AccountCategoryId = model.AccountCategoryId,
            AccountType = model.AccountType,
            BankName = model.BankName?.Trim(),
            AccountNumber = model.AccountNumber?.Trim(),
            CardNumber = model.CardNumber?.Trim(),
            ShebaNumber = model.ShebaNumber?.Replace("IR","").Trim(),
            BankOwnershipScope = model.AccountType is AccountType.Bank or AccountType.Cash ? model.BankOwnershipScope : AccountingScope.Unclassified,
            IsDefault = model.IsDefault,
            IsActive = model.IsActive,
            LevelNumber = model.LevelNumber,
            ParentId = model.ParentId,
            Nature = model.Nature,
            IsPostingAllowed = model.IsPostingAllowed
        };

        await PrepareCodingAsync(entity, model);
        if (!ModelState.IsValid)
        {
            await PopulateFormOptionsAsync(model);
            return View(model);
        }

        _context.Accounts.Add(entity);
        await _context.SaveChangesAsync();

        TempData["Success"] = "حساب با موفقیت ثبت شد.";
        return RedirectToAction(nameof(Index));
    }

    // GET: /Accounting/Accounts/Edit/5
    [Authorize(Policy = "Account.Edit")]
    public async Task<IActionResult> Edit(int id)
    {
        var tenantId = _currentTenant.TenantId;
        if (!tenantId.HasValue) return Forbid();

        var entity = await _context.Accounts
            .FirstOrDefaultAsync(x => x.Id == id && x.TenantId == tenantId.Value);

        if (entity == null) return NotFound();

        var model = new AccountFormViewModel
        {
            Id = entity.Id,
            Name = entity.Name,
            Code = entity.Code,
            Description = entity.Description,
            AccountCategoryId = entity.AccountCategoryId,
            AccountType = entity.AccountType,
            BankName = entity.BankName,
            AccountNumber = entity.AccountNumber,
            CardNumber = entity.CardNumber,
            ShebaNumber = entity.ShebaNumber?.Replace("IR", "").Trim(),
            BankOwnershipScope = entity.BankOwnershipScope,
            IsDefault = entity.IsDefault,
            IsActive = entity.IsActive,
            LevelNumber = entity.LevelNumber,
            ParentId = entity.ParentId,
            Nature = entity.Nature,
            IsPostingAllowed = entity.IsPostingAllowed
        };

        await PopulateFormOptionsAsync(model, entity.Id);
        return View(model);
    }

    // POST: /Accounting/Accounts/Edit/5
    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Policy = "Account.Edit")]
    public async Task<IActionResult> Edit(int id, AccountFormViewModel model)
    {
        var tenantId = _currentTenant.TenantId;
        if (!tenantId.HasValue) return Forbid();

        if (id != model.Id) return BadRequest();

        if (!ModelState.IsValid)
        {
            await PopulateFormOptionsAsync(model, id);
            return View(model);
        }

        var entity = await _context.Accounts
            .FirstOrDefaultAsync(x => x.Id == id && x.TenantId == tenantId.Value);

        if (entity == null) return NotFound();

        var wasInChart = entity.LevelNumber > 0;
        var originalCode = entity.Code;
        var originalLevelNumber = entity.LevelNumber;
        var originalParentId = entity.ParentId;

        // اگه IsDefault = true، بقیه‌ی حساب‌های هم‌نوع رو از پیش‌فرض بودن دربیار
        if (model.IsDefault && !entity.IsDefault)
        {
            var defaults = await _context.Accounts
                .Where(x => x.TenantId == tenantId.Value
                         && x.AccountType == model.AccountType
                         && x.IsDefault
                         && x.Id != id)
                .ToListAsync();
            foreach (var d in defaults) d.IsDefault = false;
        }

        entity.Name = model.Name.Trim();
        entity.Code = model.Code?.Trim();
        entity.Description = model.Description?.Trim();
        entity.AccountCategoryId = model.AccountCategoryId;
        entity.AccountType = model.AccountType;
        entity.BankName = model.BankName?.Trim();
        entity.AccountNumber = model.AccountNumber?.Trim();
        entity.CardNumber = model.CardNumber?.Trim();
        entity.ShebaNumber = model.ShebaNumber?.Replace(" ", "").Trim();
        entity.BankOwnershipScope = model.AccountType is AccountType.Bank or AccountType.Cash ? model.BankOwnershipScope : AccountingScope.Unclassified;
        entity.IsDefault = model.IsDefault;
        entity.IsActive = model.IsActive;
        entity.LevelNumber = model.LevelNumber;
        entity.ParentId = model.ParentId;
        entity.Nature = model.Nature;
        entity.IsPostingAllowed = model.IsPostingAllowed;
        entity.UpdatedAt = DateTime.UtcNow;

        if (wasInChart && model.LevelNumber == 0)
        {
            var hasChildren = await _context.Accounts.AnyAsync(x => x.ParentId == id && x.Id != id);
            var hasLines = await _context.TransactionLines.AnyAsync(x => x.AccountId == id);
            if (hasChildren || hasLines)
                ModelState.AddModelError(nameof(model.LevelNumber), "حسابی که زیرحساب یا گردش سند دارد، نمی‌تواند از ساختار کدینگ خارج شود.");
        }

        await PrepareCodingAsync(entity, model, originalCode, originalLevelNumber, originalParentId);
        if (!ModelState.IsValid)
        {
            await PopulateFormOptionsAsync(model, id);
            return View(model);
        }

        await _context.SaveChangesAsync();

        TempData["Success"] = "حساب با موفقیت ویرایش شد.";
        return RedirectToAction(nameof(Index));
    }
    // POST: /Accounting/Accounts/Delete
    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Policy = "Account.Delete")]
    public async Task<IActionResult> Delete(int id)
    {
        var tenantId = _currentTenant.TenantId;
        if (!tenantId.HasValue) return Json(new { success = false, message = "Tenant not found" });

        try
        {
            var entity = await _context.Accounts
                .IgnoreQueryFilters()
                .FirstOrDefaultAsync(x => x.Id == id && x.TenantId == tenantId.Value);

            if (entity == null)
                return Json(new { success = false, message = "حساب پیدا نشد." });

            if (entity.IsDeleted)
                return Json(new { success = false, message = "این حساب قبلاً حذف شده است." });

            var references = await GetAccountReferencesAsync(id);
            if (entity.IsDefault)
                references.Add("حساب پیش‌فرض");
            if (references.Count > 0)
                return Json(new { success = false, message = "این حساب قابل حذف نیست؛ در موارد زیر استفاده شده است: " + string.Join("، ", references) });

            // حذف نرم؛ سوابق پایگاه داده برای حفظ یکپارچگی باقی می‌مانند.
            entity.IsDeleted = true;
            entity.DeletedAt = DateTime.UtcNow;
            await _context.SaveChangesAsync();

            return Json(new { success = true, message = "حساب با موفقیت از فهرست حساب‌ها حذف شد." });
        }
        catch (Exception ex)
        {
            return Json(new { success = false, message = ex.Message });
        }
    }
    // پاک‌سازی حساب‌های عملیاتی قدیمیِ خالی؛ حساب بانکی/صندوق و حساب پیش‌فرض هرگز خودکار حذف نمی‌شود.
    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Policy = "Account.Delete")]
    public async Task<IActionResult> CleanupEmptyLegacyAccounts()
    {
        var tenantId = _currentTenant.TenantId;
        if (!tenantId.HasValue)
            return Json(new { success = false, message = "شرکت فعال مشخص نشده است." });

        var candidates = await _context.Accounts
            .Where(x => x.TenantId == tenantId.Value
                && x.LevelNumber == 0
                && x.AccountType != AccountType.Bank
                && x.AccountType != AccountType.Cash)
            .ToListAsync();

        var deleted = 0;
        var retained = new List<string>();
        foreach (var account in candidates)
        {
            var references = await GetAccountReferencesAsync(account.Id);
            if (account.IsDefault)
                references.Add("حساب پیش‌فرض");

            if (references.Count > 0)
            {
                retained.Add(account.Name + " (" + string.Join("، ", references) + ")");
                continue;
            }

            account.IsDeleted = true;
            account.DeletedAt = DateTime.UtcNow;
            deleted++;
        }

        if (deleted > 0)
            await _context.SaveChangesAsync();

        return Json(new
        {
            success = true,
            deletedCount = deleted,
            retainedCount = retained.Count,
            retained,
            message = deleted == 0
                ? "حساب قدیمیِ خالی و قابل حذفی پیدا نشد."
                : $"{deleted} حساب قدیمیِ خالی از فهرست حذف شد."
        });
    }

    private async Task<List<string>> GetAccountReferencesAsync(int accountId)
    {
        var references = new List<string>();

        if (await _context.Accounts.AnyAsync(x => x.ParentId == accountId && !x.IsDeleted))
            references.Add("زیرحساب");

        if (await _context.TransactionLines.AnyAsync(x => x.AccountId == accountId && !x.IsDeleted))
            references.Add("اسناد حسابداری");

        if (await _context.Payments.AnyAsync(x => x.BankAccountId == accountId && !x.IsDeleted))
            references.Add("پرداخت‌ها و دریافت‌ها");

        if (await _context.Cheques.AnyAsync(x => x.BankAccountId == accountId && !x.IsDeleted))
            references.Add("چک‌ها");

        if (await _context.BankFinancingPayments.AnyAsync(x => x.BankAccountId == accountId && !x.IsDeleted))
            references.Add("پرداخت اقساط تسهیلات");

        if (await _context.BankFinancings.AnyAsync(x =>
            x.DisbursementAccountId == accountId
            || x.LiabilityAccountId == accountId
            || x.InterestExpenseAccountId == accountId
            || x.LateFeeExpenseAccountId == accountId))
            references.Add("قراردادهای تسهیلات");

        if (await _context.BankAccountTransfers.AnyAsync(x =>
            (x.FromBankAccountId == accountId || x.ToBankAccountId == accountId) && !x.IsDeleted))
            references.Add("انتقال‌های بانکی");

        if (await _context.ProjectExpenses.AnyAsync(x => x.ExpenseAccountId == accountId && !x.IsDeleted))
            references.Add("هزینه‌های پروژه");

        if (await _context.ProjectExpensePayments.AnyAsync(x => x.AccountId == accountId && !x.IsDeleted))
            references.Add("پرداخت هزینه‌های پروژه");

        if (await _context.TenantPaymentSettings.AnyAsync(x =>
            x.CashFeeExpenseAccountId == accountId
            || x.BankTransferFeeExpenseAccountId == accountId
            || x.CardFeeExpenseAccountId == accountId
            || x.PosFeeExpenseAccountId == accountId
            || x.InternetFeeExpenseAccountId == accountId
            || x.OtherFeeExpenseAccountId == accountId))
            references.Add("تنظیمات کارمزد پرداخت");

        return references;
    }

    // ---- Helper ----

    private async Task PopulateFormOptionsAsync(AccountFormViewModel model, int? excludeAccountId = null)
    {
        model.CategoryOptions = await GetCategoryOptionsAsync();
        model.AccountTypeOptions = EnumExtensions.GetEnumSelectListWithDisplay<AccountType>();
        model.NatureOptions = EnumExtensions.GetEnumSelectListWithDisplay<AccountNature>();

        var tenantId = _currentTenant.TenantId;
        model.LevelOptions = new List<SelectListItem>
        {
            new() { Value = "0", Text = "حساب عملیاتی قدیمی (بدون کدینگ)" }
        };

        if (tenantId.HasValue)
        {
            var levels = await _context.AccountCodingLevels
                .Where(x => x.TenantId == tenantId.Value)
                .OrderBy(x => x.LevelNumber)
                .ToListAsync();

            model.LevelPostingDefaults = levels.ToDictionary(x => x.LevelNumber, x => x.IsPostingAllowedByDefault);
            model.LevelOptions.AddRange(levels.Select(x => new SelectListItem
            {
                Value = x.LevelNumber.ToString(),
                Text = $"{x.LevelNumber} - {x.Title}"
            }));

            var parents = await _context.Accounts
                .Where(x => x.TenantId == tenantId.Value
                    && x.LevelNumber > 0
                    && (!excludeAccountId.HasValue || x.Id != excludeAccountId.Value))
                .OrderBy(x => x.Code)
                .Select(x => new { x.Id, x.Name, x.Code, x.LevelNumber, x.IsPostingAllowed })
                .ToListAsync();

            model.ParentOptions = parents.Select(x => new SelectListItem
            {
                Value = x.Id.ToString(),
                Text = (x.Code ?? "") + " - " + x.Name
            }).ToList();
            model.ParentLevelMap = parents.ToDictionary(x => x.Id, x => new ParentLevelInfo
            {
                LevelNumber = x.LevelNumber,
                IsPostingAllowed = x.IsPostingAllowed
            });
        }
        else
        {
            model.ParentOptions = new List<SelectListItem>();
        }
    }

    private async Task PrepareCodingAsync(
        Account account,
        AccountFormViewModel model,
        string? originalCode = null,
        int? originalLevelNumber = null,
        int? originalParentId = null)
    {
        if (model.LevelNumber <= 0)
        {
            account.LevelNumber = 0;
            account.ParentId = null;
            account.Code = model.Code?.Trim();
            return;
        }

        var tenantId = _currentTenant.TenantId;
        if (!tenantId.HasValue)
        {
            ModelState.AddModelError(string.Empty, "شرکت فعال مشخص نشده است.");
            return;
        }

        var setting = await _context.AccountCodingSettings
            .SingleOrDefaultAsync(x => x.TenantId == tenantId.Value);

        if (setting == null)
        {
            ModelState.AddModelError(nameof(model.LevelNumber), "ابتدا تنظیمات کدینگ حسابداری را ثبت کنید.");
            return;
        }

        if (!setting.AutoGenerateCodes && !setting.AllowManualCodeEdit)
        {
            ModelState.AddModelError(nameof(model.Code), "در تنظیمات کدینگ، نه تولید خودکار و نه ورود دستی کد فعال نیست.");
            return;
        }

        if (setting.AutoGenerateCodes)
        {
            var isNewAccount = account.Id == 0;
            var hierarchyChanged = !isNewAccount
                && (originalLevelNumber != model.LevelNumber || originalParentId != model.ParentId);
            var codeUnchanged = !isNewAccount
                && string.Equals(model.Code?.Trim(), originalCode, StringComparison.Ordinal);

            if (hierarchyChanged && await _context.Accounts.AnyAsync(x => x.ParentId == account.Id && x.Id != account.Id))
            {
                ModelState.AddModelError(nameof(model.ParentId),
                    "حسابی که زیرحساب دارد، قابل انتقال به سطح یا حساب والد دیگری نیست.");
                return;
            }

            if (!setting.AllowManualCodeEdit && !hierarchyChanged && !isNewAccount)
                model.Code = originalCode;

            var shouldGenerate = string.IsNullOrWhiteSpace(model.Code)
                || (!setting.AllowManualCodeEdit && (isNewAccount || hierarchyChanged))
                || (hierarchyChanged && codeUnchanged);

            if (shouldGenerate)
            {
                try
                {
                    model.Code = await _accountCodingService.GenerateNextCodeAsync(model.LevelNumber, model.ParentId);
                }
                catch (InvalidOperationException ex)
                {
                    ModelState.AddModelError(nameof(model.Code), ex.Message);
                    return;
                }
            }
        }

        account.Code = model.Code?.Trim();
        account.LevelNumber = model.LevelNumber;
        account.ParentId = model.ParentId;
        account.Nature = model.Nature;
        account.IsPostingAllowed = model.IsPostingAllowed;

        var validationError = await _accountCodingService.ValidateAccountAsync(account);
        if (!string.IsNullOrWhiteSpace(validationError))
            ModelState.AddModelError(nameof(model.Code), validationError);
    }

    private async Task<List<SelectListItem>> GetCategoryOptionsAsync()
    {
        var tenantId = _currentTenant.TenantId;
        if (!tenantId.HasValue) return new();

        return await _context.AccountCategories
            .Where(x => x.TenantId == tenantId.Value && x.IsActive)
            .OrderBy(x => x.SortOrder).ThenBy(x => x.Name)
            .Select(x => new SelectListItem
            {
                Value = x.Id.ToString(),
                Text = x.Name
            })
            .ToListAsync();
    }

    private static string GetAccountNatureName(AccountNature nature)
    {
        return nature switch
        {
            AccountNature.Debit => "بدهکار",
            AccountNature.Credit => "بستانکار",
            AccountNature.Neutral => "خنثی",
            _ => "-"
        };
    }

    private static string GetAccountTypeName(AccountType type)
    {
        return type switch
        {
            AccountType.Bank => "بانکی",
            AccountType.Cash => "نقدی",
            AccountType.Receivable => "دریافتنی",
            AccountType.Payable => "پرداختنی",
            AccountType.Capital => "سرمایه",
            AccountType.Income => "درآمد",
            AccountType.Expense => "هزینه",
            AccountType.Contra => "واسط",
            AccountType.General => "عمومی",
            _ => "-"
        };
    }

    // POST: /Accounting/Accounts/GetData
    [HttpPost]
    [Authorize(Policy = "Account.View")]
    public async Task<IActionResult> GetData([FromBody] AgGridRequest request)
    {
        var tenantId = _currentTenant.TenantId;
        if (!tenantId.HasValue) return Json(new { success = false });

        var query = _context.Accounts
            .Where(x => x.TenantId == tenantId.Value);

        if (!string.IsNullOrWhiteSpace(request.Search))
        {
            var s = request.Search.Trim();
            query = query.Where(x =>
                (x.Name != null && x.Name.Contains(s)) ||
                (x.Code != null && x.Code.Contains(s)) ||
                (x.BankName != null && x.BankName.Contains(s)) ||
                (x.AccountNumber != null && x.AccountNumber.Contains(s)));
        }

        var total = await query.CountAsync();

        query = request.SortBy switch
        {
            "name" => request.SortDir == "asc" ? query.OrderBy(x => x.Name) : query.OrderByDescending(x => x.Name),
            "currentBalance" => request.SortDir == "asc"
                ? query.OrderBy(x => _context.TransactionLines
                    .Where(l => l.TenantId == tenantId.Value && l.AccountId == x.Id
                        && l.Transaction.TenantId == tenantId.Value && l.Transaction.IsPosted)
                    .Sum(l => (decimal?)(l.Debit - l.Credit)) ?? 0)
                : query.OrderByDescending(x => _context.TransactionLines
                    .Where(l => l.TenantId == tenantId.Value && l.AccountId == x.Id
                        && l.Transaction.TenantId == tenantId.Value && l.Transaction.IsPosted)
                    .Sum(l => (decimal?)(l.Debit - l.Credit)) ?? 0),
            _ => query.OrderBy(x => x.Name)
        };

        var items = await query
            .Skip(request.StartRow)
            .Take(request.EndRow - request.StartRow)
            .Select(x => new
            {
                id = x.Id,
                name = x.Name,
                code = x.Code,
                levelNumber = x.LevelNumber,
                parentName = x.Parent != null ? x.Parent.Name : null,
                natureName = GetAccountNatureName(x.Nature),
                isPostingAllowed = x.IsPostingAllowed,
                categoryName = x.AccountCategory.Name,
                accountTypeName = GetAccountTypeName(x.AccountType),
                bankName = x.BankName,
                accountNumber = x.AccountNumber,
                currentBalance = _context.TransactionLines
                    .Where(l => l.TenantId == tenantId.Value && l.AccountId == x.Id
                        && l.Transaction.TenantId == tenantId.Value && l.Transaction.IsPosted)
                    .Sum(l => (decimal?)(l.Debit - l.Credit)) ?? 0,
                isDefault = x.IsDefault,
                isActive = x.IsActive
            })
            .ToListAsync();

        return Json(new { success = true, rows = items, lastRow = total });
    }



}