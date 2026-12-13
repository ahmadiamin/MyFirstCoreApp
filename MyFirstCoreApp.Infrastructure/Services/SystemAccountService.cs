using Microsoft.EntityFrameworkCore;
using MyFirstCoreApp.Application.Interfaces;
using MyFirstCoreApp.Domain.Entities.Accounting;
using MyFirstCoreApp.Domain.Enums;
using MyFirstCoreApp.Infrastructure.Accounting;
using MyFirstCoreApp.Infrastructure.Persistence;

namespace MyFirstCoreApp.Infrastructure.Services;

public class SystemAccountService : ISystemAccountService
{
    private static readonly IReadOnlyDictionary<(string Name, AccountType Type), string> TemplateCodes =
        new Dictionary<(string Name, AccountType Type), string>
        {
            [("بانک", AccountType.Bank)] = "1010101",
            [("صندوق", AccountType.Cash)] = "1010201",
            [("دریافتنی", AccountType.Receivable)] = "10302",
            [("پرداختنی", AccountType.Payable)] = "3010301",
            [("جاری مالک", AccountType.Payable)] = "506",
            [("درآمد فروش", AccountType.Income)] = "60101",
            [("برگشت از خرید", AccountType.Income)] = "80203",
            [("تخفیف خرید", AccountType.Income)] = "80204",
            [("خرید کالا", AccountType.Expense)] = "80201",
            [("هزینه‌های عمومی", AccountType.Expense)] = "80212",
            [("برگشت از فروش", AccountType.Expense)] = "60102",
            [("تخفیف فروش", AccountType.Expense)] = "60103",
            [("چک‌های دریافتنی", AccountType.Contra)] = "10301",
            [("چک‌های پرداختنی", AccountType.Contra)] = "30101",
            [("تراز افتتاحیه", AccountType.Capital)] = "903"
        };

    private readonly ApplicationDbContext _context;

    public SystemAccountService(ApplicationDbContext context)
    {
        _context = context;
    }

    public async Task<Account> GetOrCreateAsync(int tenantId, string name, AccountType type)
    {
        if (TemplateCodes.TryGetValue((name, type), out var code))
            return await EnsureTemplateAccountAsync(tenantId, code);

        // حساب‌های قدیمیِ خارج از نگاشت فقط در صورت وجود استفاده می‌شوند؛
        // حساب سطح صفر جدید به‌صورت خودکار ساخته نمی‌شود.
        var legacy = await _context.Accounts.FirstOrDefaultAsync(a =>
            a.TenantId == tenantId && a.Name == name && a.AccountType == type);

        return legacy ?? throw new InvalidOperationException(
            $"برای حساب سیستمی «{name}» نگاشت کدینگ تعریف نشده است. ابتدا الگوی حسابداری را تکمیل کنید.");
    }

    private async Task<Account> EnsureTemplateAccountAsync(int tenantId, string code)
    {
        var nodes = AccountChartTemplate.GetNodes();
        var node = nodes.SingleOrDefault(x => x.Code == code)
            ?? throw new InvalidOperationException($"کد حساب سیستمی «{code}» در الگوی حسابداری تعریف نشده است.");

        Account? parent = null;
        if (node.ParentCode != null)
            parent = await EnsureTemplateAccountAsync(tenantId, node.ParentCode);

        var existing = await _context.Accounts.FirstOrDefaultAsync(x =>
            x.TenantId == tenantId && x.Code == node.Code);

        var expectedPosting = !nodes.Any(x => x.ParentCode == node.Code);
        if (existing != null)
        {
            if (existing.Name != node.Name
                || existing.LevelNumber != node.LevelNumber
                || existing.ParentId != parent?.Id
                || existing.Nature != node.Nature
                || existing.IsPostingAllowed != expectedPosting
                || !existing.IsActive)
            {
                throw new InvalidOperationException(
                    $"حساب کد «{node.Code}» با الگوی حسابداری همخوانی ندارد. ابتدا پیش‌نمایش و بارگذاری الگوی کدینگ را بررسی کنید.");
            }

            return existing;
        }

        if (parent == null)
        {
            var categoryCode = AccountChartTemplate.CategoryCodePrefix + node.Code;
            var category = await _context.AccountCategories.FirstOrDefaultAsync(x =>
                x.TenantId == tenantId && x.Code == categoryCode);

            if (category == null)
            {
                category = new AccountCategory
                {
                    TenantId = tenantId,
                    Code = categoryCode,
                    Name = node.Name,
                    Description = "دسته‌بندی سیستمی گروه حساب در الگوی کدینگ",
                    DefaultAccountType = AccountType.General,
                    IsActive = true,
                    SortOrder = int.Parse(node.Code)
                };
                _context.AccountCategories.Add(category);
                await _context.SaveChangesAsync();
            }
            else if (category.Name != node.Name || category.DefaultAccountType != AccountType.General || !category.IsActive)
            {
                throw new InvalidOperationException(
                    $"دسته‌بندی کدینگ «{categoryCode}» با الگوی حسابداری همخوانی ندارد.");
            }

            parent = null;
            var group = new Account
            {
                TenantId = tenantId,
                Name = node.Name,
                Code = node.Code,
                LevelNumber = node.LevelNumber,
                Nature = node.Nature,
                IsPostingAllowed = expectedPosting,
                AccountCategoryId = category.Id,
                AccountType = AccountType.General,
                IsActive = true,
                Description = "ایجادشده از الگوی پایه کدینگ حسابداری"
            };
            _context.Accounts.Add(group);
            await _context.SaveChangesAsync();
            return group;
        }

        // حساب والد نباید هم‌زمان محل ثبت سند و والد حساب‌های تفصیلی باشد.
        if (parent.IsPostingAllowed)
        {
            var hasLines = await _context.TransactionLines.AnyAsync(x =>
                x.TenantId == tenantId && x.AccountId == parent.Id && !x.IsDeleted);
            if (hasLines)
                throw new InvalidOperationException(
                    $"حساب والد «{parent.Code} - {parent.Name}» گردش دارد و نمی‌توان بدون بررسی ساختاری زیرحساب جدید برای آن ساخت.");

            parent.IsPostingAllowed = false;
        }

        var account = new Account
        {
            TenantId = tenantId,
            Name = node.Name,
            Code = node.Code,
            LevelNumber = node.LevelNumber,
            ParentId = parent.Id,
            Nature = node.Nature,
            IsPostingAllowed = expectedPosting,
            AccountCategoryId = parent.AccountCategoryId,
            AccountType = AccountType.General,
            IsActive = true,
            Description = "ایجادشده از الگوی پایه کدینگ حسابداری"
        };

        _context.Accounts.Add(account);
        await _context.SaveChangesAsync();
        return account;
    }
}
