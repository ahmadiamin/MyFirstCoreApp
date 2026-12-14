namespace MyFirstCoreApp.Domain.Enums;

/// <summary>
/// شناسه معنایی حساب‌هایی که اسناد خودکار برنامه به آن‌ها نیاز دارند.
/// این شناسه‌ها مستقل از کد و نام حساب واقعی هر شرکت هستند.
/// </summary>
public enum SystemAccountKey
{
    Bank = 1,
    Cash = 2,
    Receivable = 3,
    Payable = 4,
    OwnerCurrent = 5,
    SalesRevenue = 6,
    PurchaseReturn = 7,
    PurchaseDiscount = 8,
    Purchase = 9,
    GeneralExpense = 10,
    SalesReturn = 11,
    SalesDiscount = 12,
    ReceivableCheques = 13,
    PayableCheques = 14,
    OpeningBalance = 15,
    CashFeeExpense = 16,
    BankTransferFeeExpense = 17,
    CardFeeExpense = 18,
    PosFeeExpense = 19,
    InternetFeeExpense = 20,
    OtherFeeExpense = 21
}
