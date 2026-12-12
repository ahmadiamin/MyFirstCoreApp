using System.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using MyFirstCoreApp.Application.Common.Interfaces;
using MyFirstCoreApp.Domain.Entities.Accounting;
using MyFirstCoreApp.Domain.Enums;
using MyFirstCoreApp.Infrastructure.Persistence;

namespace MyFirstCoreApp.Areas.Accounting.Controllers;

[Area("Accounting")]
[Authorize]
public class LegacyBankAccountCodingController : Controller
{
    private readonly ApplicationDbContext _context;
    private readonly ICurrentTenant _currentTenant;

    private static readonly (string Name, string Suffix)[] BankAccounts =
    {
        ("بانک", "01"),
        ("بانک پاسارگاد امین احمدی", "02"),
        ("بانک تجارت حساب حقوق شرکت یلدا", "03"),
        ("بانک سپه امین احمدی", "04"),
        ("بلو بانک امین احمدی", "05")
    };

    public LegacyBankAccountCodingController(ApplicationDbContext context, ICurrentTenant currentTenant)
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

        var accounts = await _context.Accounts
            .Where(x => x.TenantId == tenantId.Value && BankAccounts.Select(b => b.Name).Contains(x.Name))
            .OrderBy(x => x.Name)
            .Select(x => new { x.Name, x.Code, x.LevelNumber, x.BankOwnershipScope })
            .ToListAsync();

        ViewBag.Accounts = accounts;
        return View();
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Policy = "Account.Edit")]
    public async Task<IActionResult> Apply()
    {
        var tenantId = _currentTenant.TenantId;
        if (!tenantId.HasValue) return Forbid();

        await using var transaction = await _context.Database.BeginTransactionAsync(IsolationLevel.Serializable);
        try
        {
            var setting = await _context.AccountCodingSettings
                .Include(x => x.Levels)
                .SingleOrDefaultAsync(x => x.TenantId == tenantId.Value);

            if (setting == null)
            {
                TempData["Error"] = "ابتدا تنظیمات کدینگ حسابداری شرکت را ثبت کنید.";
                await transaction.RollbackAsync();
                return RedirectToAction(nameof(Index));
            }

            var expectedLengths = new[] { 1, 2, 2, 2 };
            var existingLevels = setting.Levels.OrderBy(x => x.LevelNumber).ToList();
            if (existingLevels.Count < 4 ||
                expectedLengths.Where((length, index) =>
                    existingLevels.SingleOrDefault(x => x.LevelNumber == index + 1)?.CodeLength != length).Any())
            {
                TempData["Error"] = "طول سطوح اول تا چهارم باید به‌ترتیب ۱، ۲، ۲ و ۲ رقم باشد.";
                await transaction.RollbackAsync();
                return RedirectToAction(nameof(Index));
            }

            var fifthLevel = existingLevels.SingleOrDefault(x => x.LevelNumber == 5);
            if (fifthLevel == null)
            {
                setting.Levels.Add(new AccountCodingLevel
                {
                    TenantId = tenantId.Value,
                    LevelNumber = 5,
                    Title = "تفصیلی بانکی",
                    CodeLength = 2,
                    IsPostingAllowedByDefault = true
                });
            }
            else if (fifthLevel.CodeLength != 2)
            {
                TempData["Error"] = "سطح پنجم از قبل تعریف شده اما طول کد آن ۲ رقم نیست؛ ابتدا تنظیمات آن را اصلاح کنید.";
                await transaction.RollbackAsync();
                return RedirectToAction(nameof(Index));
            }

            var parent = await _context.Accounts
                .SingleOrDefaultAsync(x => x.TenantId == tenantId.Value
                    && x.Code == "1010101" && x.LevelNumber == 4);

            if (parent == null || parent.AccountType != AccountType.General)
            {
                TempData["Error"] = "حساب والد 1010101 (ریالی) پیدا نشد یا مشخصات آن با الگو مطابقت ندارد.";
                await transaction.RollbackAsync();
                return RedirectToAction(nameof(Index));
            }

            if (await _context.TransactionLines.AnyAsync(x => x.TenantId == tenantId.Value && x.AccountId == parent.Id))
            {
                TempData["Error"] = "حساب 1010101 گردش سند مستقیم دارد؛ برای جلوگیری از تغییر ساختار حساب دارای گردش، عملیات متوقف شد.";
                await transaction.RollbackAsync();
                return RedirectToAction(nameof(Index));
            }

            var accounts = await _context.Accounts
                .Where(x => x.TenantId == tenantId.Value
                    && BankAccounts.Select(b => b.Name).Contains(x.Name))
                .ToListAsync();

            foreach (var bank in BankAccounts)
            {
                if (accounts.Count(x => x.Name == bank.Name && x.AccountType == AccountType.Bank) != 1)
                {
                    TempData["Error"] = $"حساب بانکی «{bank.Name}» پیدا نشد یا نام آن تکراری است؛ هیچ تغییری اعمال نشد.";
                    await transaction.RollbackAsync();
                    return RedirectToAction(nameof(Index));
                }
            }

            var bankIds = accounts.Where(x => x.AccountType == AccountType.Bank).Select(x => x.Id).ToHashSet();
            var otherChildren = await _context.Accounts
                .Where(x => x.TenantId == tenantId.Value && x.ParentId == parent.Id && !bankIds.Contains(x.Id))
                .AnyAsync();

            if (otherChildren)
            {
                TempData["Error"] = "حساب 1010101 زیرحساب دیگری غیر از پنج حساب بانکی موردنظر دارد؛ ساختار بدون تغییر باقی ماند.";
                await transaction.RollbackAsync();
                return RedirectToAction(nameof(Index));
            }

            foreach (var bank in BankAccounts)
            {
                var account = accounts.Single(x => x.Name == bank.Name && x.AccountType == AccountType.Bank);
                var targetCode = parent.Code + bank.Suffix;

                if (account.LevelNumber != 0 &&
                    !(account.LevelNumber == 5 && account.ParentId == parent.Id && account.Code == targetCode))
                {
                    TempData["Error"] = $"حساب «{bank.Name}» قبلاً در سطح یا ساختار دیگری کدگذاری شده است؛ ابتدا باید آن مورد بررسی شود.";
                    await transaction.RollbackAsync();
                    return RedirectToAction(nameof(Index));
                }

                if (account.LevelNumber == 0 && account.ParentId.HasValue)
                {
                    TempData["Error"] = $"حساب «{bank.Name}» از قبل والد دارد؛ عملیات خودکار متوقف شد.";
                    await transaction.RollbackAsync();
                    return RedirectToAction(nameof(Index));
                }

                var duplicateCode = await _context.Accounts.AnyAsync(x =>
                    x.TenantId == tenantId.Value && x.Id != account.Id && x.Code == targetCode);
                if (duplicateCode)
                {
                    TempData["Error"] = $"کد {targetCode} قبلاً برای حساب دیگری استفاده شده است.";
                    await transaction.RollbackAsync();
                    return RedirectToAction(nameof(Index));
                }

                account.Code = targetCode;
                account.LevelNumber = 5;
                account.ParentId = parent.Id;
                account.Nature = AccountNature.Debit;
                account.IsPostingAllowed = true;
                account.BankOwnershipScope = AccountingScope.Personal;
                account.UpdatedAt = DateTime.UtcNow;
            }

            parent.IsPostingAllowed = false;
            parent.UpdatedAt = DateTime.UtcNow;

            await _context.SaveChangesAsync();
            await transaction.CommitAsync();

            TempData["Success"] = "سطح پنجم کدینگ ایجاد شد و پنج حساب بانکی شخصی با کد مستقل زیر 1010101 قرار گرفتند. شناسه حساب‌ها و گردش‌های آن‌ها تغییر نکرد.";
            return RedirectToAction(nameof(Index));
        }
        catch
        {
            await transaction.RollbackAsync();
            TempData["Error"] = "کدگذاری انجام نشد؛ عملیات به‌صورت کامل برگشت داده شد. هیچ تغییر ناقصی در حساب‌ها باقی نماند.";
            return RedirectToAction(nameof(Index));
        }
    }
}
