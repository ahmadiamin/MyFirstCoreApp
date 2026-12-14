using System.Data;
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

    // پیش‌نمایش کد بعدی؛ کد نهایی هنگام ذخیره مجدداً در سرور تولید می‌شود.
    [HttpGet]
    [Authorize(Policy = "Account.Create")]
    public async Task<IActionResult> GetNextCode(int levelNumber, int? parentId)
    {
        var tenantId = _currentTenant.TenantId;
        if (!tenantId.HasValue) return Forbid();
        if (levelNumber is < 1 or > 5)
            return BadRequest(new { success = false, message = "فقط پنج سطح اصلی کدینگ قابل ایجاد است." });

        var configured = await _context.AccountCodingLevels.AnyAsync(x =>
            x.TenantId == tenantId.Value && x.LevelNumber == levelNumber);
        if (!configured)
            return BadRequest(new { success = false, message = "این سطح در تنظیمات کدینگ تعریف نشده است." });

        var parentError = await ValidateSelectedParentAsync(parentId, levelNumber, tenantId.Value);
        if (!string.IsNullOrWhiteSpace(parentError))
            return BadRequest(new { success = false, message = parentError });

        try
        {
            var code = await _accountCodingService.GenerateNextCodeAsync(levelNumber, parentId);
            return Json(new { success = true, code });
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { success = false, message = ex.Message });
        }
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

        if (model.LevelNumber is < 1 or > 5)
            ModelState.AddModelError(nameof(model.LevelNumber), "برای حساب جدید باید یکی از پنج سطح اصلی کدینگ انتخاب شود.");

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
            ShebaNumber = NormalizeShebaNumber(model.ShebaNumber),
            BankOwnershipScope = model.AccountType is AccountType.Bank or AccountType.Cash ? model.BankOwnershipScope : AccountingScope.Unclassified,
            IsDefault = model.IsDefault,
            IsActive = model.IsActive,
            LevelNumber = model.LevelNumber,
            ParentId = model.ParentId,
            Nature = model.Nature,
            IsPostingAllowed = model.IsPostingAllowed
        };

        // شماره‌گذاری و ثبت حساب در یک تراکنش سریالی انجام می‌شود تا دو ثبت هم‌زمان کد یکسان نگیرند.
        await using (var transaction = await _context.Database.BeginTransactionAsync(IsolationLevel.Serializable))
        {
            await PrepareCodingAsync(entity, model);
            if (!ModelState.IsValid)
            {
                await transaction.RollbackAsync();
                await PopulateFormOptionsAsync(model);
                return View(model);
            }

            var parentError = await ConvertSelectedParentToNonPostingAsync(model.ParentId, tenantId.Value);
            if (!string.IsNullOrWhiteSpace(parentError))
            {
                await transaction.RollbackAsync();
                ModelState.AddModelError(nameof(model.ParentId), parentError);
                await PopulateFormOptionsAsync(model);
                return View(model);
            }

            _context.Accounts.Add(entity);
            await _context.SaveChangesAsync();
            await transaction.CommitAsync();
        }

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
        entity.ShebaNumber = NormalizeShebaNumber(model.ShebaNumber);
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

        await using (var transaction = await _context.Database.BeginTransactionAsync())
        {
            var parentError = await ConvertSelectedParentToNonPostingAsync(model.ParentId, tenantId.Value);
            if (!string.IsNullOrWhiteSpace(parentError))
            {
                await transaction.RollbackAsync();
                ModelState.AddModelError(nameof(model.ParentId), parentError);
                await PopulateFormOptionsAsync(model, id);
                return View(model);
            }

            await _context.SaveChangesAsync();
            await transaction.CommitAsync();
        }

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

        if (await _context.Accounts.AnyAsync(x => x.Id == accountId && x.IsDefault))
            references.Add("حساب پیش‌فرض");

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
            references.Add("تنظیمات قدیمی کارمزد پرداخت");

        if (await _context.SystemAccountMappings.AnyAsync(x =>
            x.AccountId == accountId && !x.IsDeleted))
            references.Add("نگاشت حساب‌های سیستمی");

        return references;
    }

    // ---- Helper ----

    private async Task PopulateFormOptionsAsync(AccountFormViewModel model, int? excludeAccountId = null)
    {
        model.CategoryOptions = await GetCategoryOptionsAsync();
        model.AccountTypeOptions = EnumExtensions.GetEnumSelectListWithDisplay<AccountType>();
        model.NatureOptions = EnumExtensions.GetEnumSelectListWithDisplay<AccountNature>();

        var tenantId = _currentTenant.TenantId;
        model.LevelOptions = new List<SelectListItem>();

        if (tenantId.HasValue)
        {
            // برای حساب‌های جدید فقط پنج سطح اصلی در دسترس است؛ سطح‌های قدیمی‌تر فقط در ویرایش همان حساب حفظ می‌شوند.
            var levels = await _context.AccountCodingLevels
                .Where(x => x.TenantId == tenantId.Value
                    && (x.LevelNumber <= 5 || (model.Id > 0 && x.LevelNumber == model.LevelNumber)))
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
                .Select(x => new
                {
                    x.Id, x.Name, x.Code, x.LevelNumber, x.IsPostingAllowed, x.IsDefault,
                    x.AccountCategoryId, x.AccountType, x.Nature
                })
                .ToListAsync();

            var parentBlockReasons = await GetParentBlockReasonsAsync(
                parents.Where(x => x.IsPostingAllowed).Select(x => x.Id).ToList(), tenantId.Value);

            model.ParentOptions = parents.Select(x => new SelectListItem
            {
                Value = x.Id.ToString(),
                Text = (x.Code ?? "") + " - " + x.Name
            }).ToList();
            model.ParentLevelMap = parents.ToDictionary(x => x.Id, x =>
            {
                var reasons = parentBlockReasons.TryGetValue(x.Id, out var found)
                    ? found
                    : new List<string>();
                return new ParentLevelInfo
                {
                    LevelNumber = x.LevelNumber,
                    IsPostingAllowed = x.IsPostingAllowed,
                    CanBeParent = !x.IsPostingAllowed || reasons.Count == 0,
                    ParentBlockReason = reasons.Count == 0 ? null : string.Join("، ", reasons),
                    AccountCategoryId = x.AccountCategoryId,
                    AccountType = (int)x.AccountType,
                    Nature = (int)x.Nature
                };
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
        if (model.LevelNumber is < 1 or > 5
            && (account.Id == 0 || originalLevelNumber != model.LevelNumber))
        {
            ModelState.AddModelError(nameof(model.LevelNumber), "ایجاد یا انتقال حساب فقط در پنج سطح اصلی کدینگ مجاز است.");
            return;
        }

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

        var parentEligibilityError = await ValidateSelectedParentAsync(model.ParentId, model.LevelNumber, tenantId.Value);
        if (!string.IsNullOrWhiteSpace(parentEligibilityError))
        {
            ModelState.AddModelError(nameof(model.ParentId), parentEligibilityError);
            return;
        }

        var isNewAccount = account.Id == 0;
        var hierarchyChanged = !isNewAccount
            && (originalLevelNumber != model.LevelNumber || originalParentId != model.ParentId);

        if (hierarchyChanged && await _context.Accounts.AnyAsync(x =>
                x.TenantId == tenantId.Value && x.ParentId == account.Id && x.Id != account.Id && !x.IsDeleted))
        {
            ModelState.AddModelError(nameof(model.ParentId),
                "حسابی که زیرحساب دارد، قابل انتقال به سطح یا حساب والد دیگری نیست.");
            return;
        }

        // کد حساب جدید همیشه در سرور ساخته می‌شود؛ در ویرایش عادی کد قبلی حفظ می‌شود.
        if (isNewAccount || hierarchyChanged)
        {
            try
            {
                model.Code = await _accountCodingService.GenerateNextCodeAsync(model.LevelNumber, model.ParentId);
            }
            catch (InvalidOperationException ex)
            {
                ModelState.AddModelError(nameof(model.ParentId), ex.Message);
                return;
            }
        }
        else
        {
            model.Code = originalCode ?? account.Code;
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

    private async Task<string?> ValidateSelectedParentAsync(int? parentId, int levelNumber, int tenantId)
    {
        if (levelNumber == 1)
            return parentId.HasValue ? "حساب سطح گروه نباید حساب والد داشته باشد." : null;

        if (!parentId.HasValue)
            return "برای این سطح، انتخاب حساب والد الزامی است.";

        var parent = await _context.Accounts
            .FirstOrDefaultAsync(x => x.Id == parentId.Value && x.TenantId == tenantId);
        if (parent == null)
            return "حساب والد معتبر نیست.";

        if (parent.LevelNumber != levelNumber - 1)
            return "سطح حساب والد با ساختار کدینگ مطابقت ندارد.";

        if (parent.IsPostingAllowed)
        {
            var references = await GetAccountReferencesAsync(parent.Id);
            if (references.Count > 0)
                return "این حساب به دلیل داشتن " + string.Join("، ", references) +
                    " قابل تبدیل به حساب والد نیست. حساب دیگری انتخاب کنید.";
        }

        return null;
    }

    private async Task<string?> ConvertSelectedParentToNonPostingAsync(int? parentId, int tenantId)
    {
        if (!parentId.HasValue)
            return null;

        var parent = await _context.Accounts
            .FirstOrDefaultAsync(x => x.Id == parentId.Value && x.TenantId == tenantId);
        if (parent == null)
            return "حساب والد معتبر نیست.";

        if (!parent.IsPostingAllowed)
            return null;

        var references = await GetAccountReferencesAsync(parent.Id);
        if (references.Count > 0)
            return "حساب والد در همین لحظه دارای " + string.Join("، ", references) +
                " است و امکان تبدیل آن به والد وجود ندارد.";

        parent.IsPostingAllowed = false;
        parent.UpdatedAt = DateTime.UtcNow;
        return null;
    }

    private async Task<Dictionary<int, List<string>>> GetParentBlockReasonsAsync(
        List<int> accountIds, int tenantId)
    {
        var result = new Dictionary<int, List<string>>();
        if (accountIds.Count == 0)
            return result;

        void Add(int? id, string reason)
        {
            if (!id.HasValue || !accountIds.Contains(id.Value))
                return;
            if (!result.TryGetValue(id.Value, out var reasons))
                result[id.Value] = reasons = new List<string>();
            if (!reasons.Contains(reason))
                reasons.Add(reason);
        }

        void AddMany(IEnumerable<int> ids, string reason)
        {
            foreach (var id in ids)
                Add(id, reason);
        }

        var lineIds = await _context.TransactionLines
            .Where(x => x.TenantId == tenantId && accountIds.Contains(x.AccountId) && !x.IsDeleted)
            .Select(x => x.AccountId).Distinct().ToListAsync();
        AddMany(lineIds, "گردش سند");

        var defaultIds = await _context.Accounts
            .Where(x => x.TenantId == tenantId && accountIds.Contains(x.Id) && x.IsDefault)
            .Select(x => x.Id).ToListAsync();
        AddMany(defaultIds, "حساب پیش‌فرض");

        var childIds = await _context.Accounts
            .Where(x => x.TenantId == tenantId && x.ParentId.HasValue
                && accountIds.Contains(x.ParentId.Value) && !x.IsDeleted)
            .Select(x => x.ParentId!.Value).Distinct().ToListAsync();
        AddMany(childIds, "دارای زیرحساب");

        var paymentIds = await _context.Payments
            .Where(x => x.TenantId == tenantId && x.BankAccountId.HasValue
                && accountIds.Contains(x.BankAccountId.Value) && !x.IsDeleted)
            .Select(x => x.BankAccountId!.Value).Distinct().ToListAsync();
        AddMany(paymentIds, "پرداخت یا دریافت");

        var chequeIds = await _context.Cheques
            .Where(x => x.TenantId == tenantId && x.BankAccountId.HasValue
                && accountIds.Contains(x.BankAccountId.Value) && !x.IsDeleted)
            .Select(x => x.BankAccountId!.Value).Distinct().ToListAsync();
        AddMany(chequeIds, "چک");

        var financingPaymentIds = await _context.BankFinancingPayments
            .Where(x => x.TenantId == tenantId && x.BankAccountId.HasValue
                && accountIds.Contains(x.BankAccountId.Value) && !x.IsDeleted)
            .Select(x => x.BankAccountId!.Value).Distinct().ToListAsync();
        AddMany(financingPaymentIds, "پرداخت قسط تسهیلات");

        var financingRows = await _context.BankFinancings
            .Where(x => x.TenantId == tenantId)
            .Select(x => new
            {
                x.DisbursementAccountId, x.LiabilityAccountId,
                x.InterestExpenseAccountId, x.LateFeeExpenseAccountId
            }).ToListAsync();
        foreach (var row in financingRows)
        {
            Add(row.DisbursementAccountId, "قرارداد تسهیلات");
            Add(row.LiabilityAccountId, "قرارداد تسهیلات");
            Add(row.InterestExpenseAccountId, "قرارداد تسهیلات");
            Add(row.LateFeeExpenseAccountId, "قرارداد تسهیلات");
        }

        var transferRows = await _context.BankAccountTransfers
            .Where(x => x.TenantId == tenantId && !x.IsDeleted)
            .Select(x => new { x.FromBankAccountId, x.ToBankAccountId }).ToListAsync();
        foreach (var row in transferRows)
        {
            Add(row.FromBankAccountId, "انتقال بانکی");
            Add(row.ToBankAccountId, "انتقال بانکی");
        }

        var expenseIds = await _context.ProjectExpenses
            .Where(x => x.TenantId == tenantId && !x.IsDeleted && accountIds.Contains(x.ExpenseAccountId))
            .Select(x => x.ExpenseAccountId).Distinct().ToListAsync();
        AddMany(expenseIds, "هزینه پروژه");

        var expensePaymentIds = await _context.ProjectExpensePayments
            .Where(x => x.TenantId == tenantId && !x.IsDeleted)
            .Select(x => x.AccountId).Distinct().ToListAsync();
        AddMany(expensePaymentIds, "پرداخت هزینه پروژه");

        var settingsRows = await _context.TenantPaymentSettings
            .Where(x => x.TenantId == tenantId)
            .Select(x => new
            {
                x.CashFeeExpenseAccountId, x.BankTransferFeeExpenseAccountId,
                x.CardFeeExpenseAccountId, x.PosFeeExpenseAccountId,
                x.InternetFeeExpenseAccountId, x.OtherFeeExpenseAccountId
            }).ToListAsync();
        foreach (var row in settingsRows)
        {
            Add(row.CashFeeExpenseAccountId, "تنظیمات کارمزد پرداخت");
            Add(row.BankTransferFeeExpenseAccountId, "تنظیمات کارمزد پرداخت");
            Add(row.CardFeeExpenseAccountId, "تنظیمات کارمزد پرداخت");
            Add(row.PosFeeExpenseAccountId, "تنظیمات کارمزد پرداخت");
            Add(row.InternetFeeExpenseAccountId, "تنظیمات کارمزد پرداخت");
            Add(row.OtherFeeExpenseAccountId, "تنظیمات کارمزد پرداخت");
        }

        return result;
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

    private static string? NormalizeShebaNumber(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return null;

        var normalized = value.Trim().Replace(" ", "");
        if (normalized.StartsWith("IR", StringComparison.OrdinalIgnoreCase))
            normalized = normalized[2..];

        return normalized;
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