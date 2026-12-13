using MyFirstCoreApp.Domain.Common;
using MyFirstCoreApp.Domain.Enums;

namespace MyFirstCoreApp.Domain.Entities.Accounting;

/// <summary>اتصال نقش حساب سیستمی به حساب واقعی در کدینگ یک شرکت.</summary>
public class SystemAccountMapping : TenantEntity
{
    public SystemAccountKey Key { get; set; }
    public int AccountId { get; set; }
    public Account Account { get; set; } = null!;
}
