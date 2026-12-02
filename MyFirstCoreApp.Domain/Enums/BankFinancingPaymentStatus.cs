namespace MyFirstCoreApp.Domain.Enums;

public enum BankFinancingPaymentStatus
{
    /// <summary>پرداخت با چک در انتظار پاس‌شدن است.</summary>
    Pending = 1,

    /// <summary>وجه واقعاً از حساب بانکی/صندوق خارج شده است.</summary>
    Settled = 2,

    Cancelled = 3
}
