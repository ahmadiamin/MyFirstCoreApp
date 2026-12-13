using MyFirstCoreApp.Domain.Entities.Accounting;
using MyFirstCoreApp.Domain.Enums;

namespace MyFirstCoreApp.Application.Interfaces;

/// <summary>حساب‌های سیستمی را از نگاشت مستقل هر شرکت resolve می‌کند.</summary>
public interface ISystemAccountService
{
    Task<Account> GetOrCreateAsync(int tenantId, SystemAccountKey key);
}
