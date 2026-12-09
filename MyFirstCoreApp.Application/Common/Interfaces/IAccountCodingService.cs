using MyFirstCoreApp.Domain.Entities.Accounting;

namespace MyFirstCoreApp.Application.Common.Interfaces;

/// <summary>قواعد تولید و اعتبارسنجی کدینگ حساب‌ها.</summary>
public interface IAccountCodingService
{
    Task<string> GenerateNextCodeAsync(int levelNumber, int? parentId, CancellationToken cancellationToken = default);
    Task<string?> ValidateAccountAsync(Account account, CancellationToken cancellationToken = default);
}
