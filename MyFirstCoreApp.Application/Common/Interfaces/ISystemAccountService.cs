using MyFirstCoreApp.Domain.Entities.Accounting;
using MyFirstCoreApp.Domain.Enums;

namespace MyFirstCoreApp.Application.Interfaces;

/// <summary>
/// حساب‌های سیستمی موردنیاز ثبت اسناد خودکار را به حساب‌های برگرفته از الگوی کدینگ متصل می‌کند.
/// برای نام‌های شناخته‌شده، حساب برگرفته از کد ثابت الگو پیدا یا در ساختار استاندارد ایجاد می‌شود؛
/// ایجاد حساب عملیاتی جدید در سطح صفر مجاز نیست. حساب‌های قدیمیِ خارج از نگاشت فقط در صورت وجود
/// قابل استفاده‌اند تا گردش تاریخی آن‌ها بدون تصمیم صریح جابه‌جا نشود.
/// </summary>
public interface ISystemAccountService
{
    Task<Account> GetOrCreateAsync(int tenantId, string name, AccountType type);
}
