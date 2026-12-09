using Microsoft.EntityFrameworkCore;
using MyFirstCoreApp.Application.Common.Interfaces;
using MyFirstCoreApp.Application.Common.Utilities;
using MyFirstCoreApp.Domain.Entities.Accounting;
using MyFirstCoreApp.Infrastructure.Persistence;

namespace MyFirstCoreApp.Infrastructure.Services;

/// <summary>تولید و اعتبارسنجی کد حساب با توجه به الگوی اختصاصی شرکت.</summary>
public sealed class AccountCodingService : IAccountCodingService
{
    private readonly ApplicationDbContext _context;
    private readonly ICurrentTenant _currentTenant;

    public AccountCodingService(ApplicationDbContext context, ICurrentTenant currentTenant)
    {
        _context = context;
        _currentTenant = currentTenant;
    }

    public async Task<string> GenerateNextCodeAsync(
        int levelNumber,
        int? parentId,
        CancellationToken cancellationToken = default)
    {
        var tenantId = _currentTenant.TenantId
            ?? throw new InvalidOperationException("شرکت فعال مشخص نشده است.");

        var setting = await _context.AccountCodingSettings
            .Include(x => x.Levels)
            .SingleOrDefaultAsync(x => x.TenantId == tenantId, cancellationToken)
            ?? throw new InvalidOperationException("تنظیمات کدینگ شرکت ثبت نشده است.");

        var level = setting.Levels.SingleOrDefault(x => x.LevelNumber == levelNumber)
            ?? throw new InvalidOperationException("سطح انتخاب‌شده در تنظیمات کدینگ تعریف نشده است.");

        if (level.CodeLength is < 1 or > 18)
            throw new InvalidOperationException("طول کد هر سطح باید بین ۱ تا ۱۸ رقم باشد.");

        var prefix = string.Empty;

        if (parentId.HasValue)
        {
            var parent = await _context.Accounts
                .SingleOrDefaultAsync(x => x.Id == parentId.Value && x.TenantId == tenantId, cancellationToken)
                ?? throw new InvalidOperationException("حساب والد پیدا نشد.");

            if (parent.IsPostingAllowed)
                throw new InvalidOperationException("برای حسابی که ثبت سند روی آن مجاز است، نمی‌توان زیرحساب تعریف کرد.");

            if (parent.LevelNumber != levelNumber - 1)
                throw new InvalidOperationException("سطح حساب والد با ساختار کدینگ مطابقت ندارد.");

            prefix = parent.Code ?? throw new InvalidOperationException("حساب والد کد ندارد.");
        }
        else if (levelNumber != 1)
        {
            throw new InvalidOperationException("برای این سطح، انتخاب حساب والد الزامی است.");
        }

        var siblingCodes = await _context.Accounts
            .Where(x => x.TenantId == tenantId && x.ParentId == parentId && x.LevelNumber == levelNumber && x.Code != null)
            .Select(x => x.Code!)
            .ToListAsync(cancellationToken);

        var maxSuffix = siblingCodes
            .Where(code => code.StartsWith(prefix, StringComparison.Ordinal) && code.Length == prefix.Length + level.CodeLength)
            .Select(code => long.TryParse(code[prefix.Length..], out var value) ? value : 0L)
            .DefaultIfEmpty(0L)
            .Max();

        var maximumSuffix = long.Parse(new string('9', level.CodeLength));
        if (maxSuffix >= maximumSuffix)
            throw new InvalidOperationException("ظرفیت شماره‌گذاری این سطح تکمیل شده است.");

        return prefix + (maxSuffix + 1).ToString($"D{level.CodeLength}");
    }

    public async Task<string?> ValidateAccountAsync(
        Account account,
        CancellationToken cancellationToken = default)
    {
        var tenantId = _currentTenant.TenantId;
        if (!tenantId.HasValue)
            return "شرکت فعال مشخص نشده است.";

        var setting = await _context.AccountCodingSettings
            .Include(x => x.Levels)
            .SingleOrDefaultAsync(x => x.TenantId == tenantId.Value, cancellationToken);

        if (setting == null)
            return "ابتدا تنظیمات کدینگ شرکت را ثبت کنید.";

        var level = setting.Levels.SingleOrDefault(x => x.LevelNumber == account.LevelNumber);
        if (level == null)
            return "سطح حساب در تنظیمات کدینگ تعریف نشده است.";

        if (level.CodeLength is < 1 or > 18)
            return "طول کد سطح باید بین ۱ تا ۱۸ رقم باشد.";

        account.Code = string.IsNullOrWhiteSpace(account.Code)
            ? account.Code
            : PersianDate.NormalizeDigits(account.Code.Trim());

        if (string.IsNullOrWhiteSpace(account.Code) || account.Code.Any(c => c < '0' || c > '9'))
            return "کد حساب باید فقط شامل رقم باشد.";

        string prefix = string.Empty;

        if (account.LevelNumber == 1)
        {
            if (account.ParentId.HasValue)
                return "حساب سطح اول نباید حساب والد داشته باشد.";
        }
        else
        {
            if (!account.ParentId.HasValue)
                return "انتخاب حساب والد الزامی است.";

            var parent = await _context.Accounts
                .SingleOrDefaultAsync(x => x.Id == account.ParentId.Value && x.TenantId == tenantId.Value, cancellationToken);

            if (parent == null)
                return "حساب والد معتبر نیست.";

            if (parent.IsPostingAllowed)
                return "حساب والد مجاز به ثبت سند است و نمی‌تواند زیرحساب داشته باشد.";

            if (parent.LevelNumber != account.LevelNumber - 1)
                return "سطح حساب والد با ساختار کدینگ مطابقت ندارد.";

            prefix = parent.Code ?? string.Empty;
        }

        if (account.Code.Length != prefix.Length + level.CodeLength || !account.Code.StartsWith(prefix, StringComparison.Ordinal))
            return $"طول کد این سطح باید {level.CodeLength} رقم بیشتر از کد حساب والد باشد.";

        if (account.IsPostingAllowed && await _context.Accounts.AnyAsync(
                x => x.TenantId == tenantId.Value && x.ParentId == account.Id && x.Id != account.Id,
                cancellationToken))
            return "حساب دارای زیرحساب است و نمی‌تواند محل ثبت سند باشد.";

        var duplicate = await _context.Accounts.AnyAsync(
            x => x.TenantId == tenantId.Value && x.LevelNumber > 0 && x.Id != account.Id && x.Code == account.Code,
            cancellationToken);

        if (duplicate)
            return "این کد حساب قبلاً در شرکت استفاده شده است.";

        return null;
    }
}
