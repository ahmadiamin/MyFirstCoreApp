using MyFirstCoreApp.Domain.Common;
using MyFirstCoreApp.Domain.Enums;
using MyFirstCoreApp.Domain.Entities.Accounting;

namespace MyFirstCoreApp.Domain.Entities.Banking;

/// <summary>انتقال وجه بین حساب‌های بانکی متعلق به یک شرکت.</summary>
public sealed class BankAccountTransfer : TenantEntity
{
    public int Number { get; set; }
    public DateOnly Date { get; set; }
    public int FromBankAccountId { get; set; }
    public Account FromBankAccount { get; set; } = null!;
    public int ToBankAccountId { get; set; }
    public Accounting.Account ToBankAccount { get; set; } = null!;
    public decimal Amount { get; set; }
    public decimal BankFee { get; set; }
    public PaymentMethod PaymentMethod { get; set; } = PaymentMethod.BankTransfer;
    public PaymentStatus Status { get; set; } = PaymentStatus.Draft;
    public string? Reference { get; set; }
    public string? Description { get; set; }
    public int? TransactionId { get; set; }
    public Transaction? Transaction { get; set; }
}
