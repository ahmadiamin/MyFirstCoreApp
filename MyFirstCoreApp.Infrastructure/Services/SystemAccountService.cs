using Microsoft.EntityFrameworkCore;
using MyFirstCoreApp.Application.Interfaces;
using MyFirstCoreApp.Domain.Entities.Accounting;
using MyFirstCoreApp.Domain.Enums;
using MyFirstCoreApp.Infrastructure.Persistence;

namespace MyFirstCoreApp.Infrastructure.Services;

/// <summary>
/// حساب‌های سیستمی را فقط از نگاشت ذخیره‌شده برای همان شرکت دریافت می‌کند.
/// هیچ کد حساب یا ساختار کدینگ ثابتی در این سرویس وجود ندارد.
/// </summary>
public sealed class SystemAccountService : ISystemAccountService
{
    private readonly ApplicationDbContext _context;

    public SystemAccountService(ApplicationDbContext context) => _context = context;

    public async Task<Account> GetRequiredAsync(int tenantId, SystemAccountKey key)
    {
        var mapping = await _context.SystemAccountMappings
            .Include(x => x.Account)
            .SingleOrDefaultAsync(x => x.TenantId == tenantId && x.Key == key);

        if (mapping?.Account == null)
            throw new InvalidOperationException(
                $"حساب سیستمی «{GetDisplayName(key)}» برای این شرکت تنظیم نشده است. از بخش «نگاشت حساب‌های سیستمی» یک حساب معتبر انتخاب کنید.");

        var account = mapping.Account;
        if (account.TenantId != tenantId || !account.IsActive || !account.IsPostingAllowed)
            throw new InvalidOperationException(
                $"حساب انتخاب‌شده برای «{GetDisplayName(key)}» فعال نیست یا امکان ثبت سند روی آن وجود ندارد. تنظیم نگاشت حساب‌های سیستمی را اصلاح کنید.");

        return account;
    }

    public Task<Account> GetFeeExpenseAsync(int tenantId, PaymentMethod method)
    {
        var key = method switch
        {
            PaymentMethod.Cash => SystemAccountKey.CashFeeExpense,
            PaymentMethod.BankTransfer => SystemAccountKey.BankTransferFeeExpense,
            PaymentMethod.Card => SystemAccountKey.CardFeeExpense,
            PaymentMethod.Pos => SystemAccountKey.PosFeeExpense,
            PaymentMethod.Internet => SystemAccountKey.InternetFeeExpense,
            PaymentMethod.Other => SystemAccountKey.OtherFeeExpense,
            PaymentMethod.Cheque => throw new InvalidOperationException("برای روش پرداخت چک امکان ثبت کارمزد وجود ندارد."),
            _ => throw new InvalidOperationException("روش پرداخت برای تعیین حساب هزینه کارمزد معتبر نیست.")
        };
        return GetRequiredAsync(tenantId, key);
    }

    public static string GetDisplayName(SystemAccountKey key) => key switch
    {
        SystemAccountKey.Bank => "بانک",
        SystemAccountKey.Cash => "صندوق",
        SystemAccountKey.Receivable => "دریافتنی",
        SystemAccountKey.Payable => "پرداختنی",
        SystemAccountKey.OwnerCurrent => "جاری مالک",
        SystemAccountKey.SalesRevenue => "درآمد فروش",
        SystemAccountKey.PurchaseReturn => "برگشت از خرید",
        SystemAccountKey.PurchaseDiscount => "تخفیف خرید",
        SystemAccountKey.Purchase => "خرید کالا",
        SystemAccountKey.GeneralExpense => "هزینه‌های عمومی",
        SystemAccountKey.SalesReturn => "برگشت از فروش",
        SystemAccountKey.SalesDiscount => "تخفیف فروش",
        SystemAccountKey.ReceivableCheques => "چک‌های دریافتنی",
        SystemAccountKey.PayableCheques => "چک‌های پرداختنی",
        SystemAccountKey.OpeningBalance => "تراز افتتاحیه",
        SystemAccountKey.CashFeeExpense => "هزینه کارمزد پرداخت نقدی",
        SystemAccountKey.BankTransferFeeExpense => "هزینه کارمزد انتقال بانکی",
        SystemAccountKey.CardFeeExpense => "هزینه کارمزد کارت‌به‌کارت",
        SystemAccountKey.PosFeeExpense => "هزینه کارمزد کارت‌خوان",
        SystemAccountKey.InternetFeeExpense => "هزینه کارمزد پرداخت اینترنتی",
        SystemAccountKey.OtherFeeExpense => "هزینه کارمزد سایر روش‌ها",
        _ => key.ToString()
    };
}
