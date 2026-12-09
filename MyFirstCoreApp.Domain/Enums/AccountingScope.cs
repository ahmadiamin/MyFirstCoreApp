namespace MyFirstCoreApp.Domain.Enums;

/// <summary>
/// محدوده تعلق هر سطر سند حسابداری.
/// مقدار صفر برای داده‌های قدیمی و اسنادی است که هنوز بررسی نشده‌اند.
/// </summary>
public enum AccountingScope
{
    Unclassified = 0,
    Personal = 1,
    Business = 2
}
