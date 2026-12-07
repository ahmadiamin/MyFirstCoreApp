using MyFirstCoreApp.Domain.Common;
using MyFirstCoreApp.Domain.Entities.Accounting;
using MyFirstCoreApp.Domain.Entities.Contacts;

namespace MyFirstCoreApp.Domain.Entities.Banking;

/// <summary>
/// قرارداد تسهیلات دریافتی از بانک یا مؤسسه اعتباری.
/// اطلاعات قرارداد مستقل از ماژول عمومی قرض نگهداری می‌شود.
/// </summary>
public class BankFinancing : TenantEntity
{
    public string Title { get; set; } = string.Empty;
    public string? ContractNumber { get; set; }
    public int? BankContactId { get; set; }
    public Contact? BankContact { get; set; }

    public DateOnly ContractDate { get; set; }
    public DateOnly? DisbursementDate { get; set; }
    public decimal OriginalPrincipalAmount { get; set; }

    /// <summary>حساب بانکی دریافت‌کننده وجه وام.</summary>
    public int DisbursementAccountId { get; set; }
    public Account DisbursementAccount { get; set; } = null!;

    /// <summary>حساب بدهی تسهیلات که اصل وام در آن ثبت می‌شود.</summary>
    public int LiabilityAccountId { get; set; }
    public Account LiabilityAccount { get; set; } = null!;

    /// <summary>حساب هزینه سود؛ در صورت تفاوت قرارداد قابل انتخاب است.</summary>
    public int? InterestExpenseAccountId { get; set; }
    public Account? InterestExpenseAccount { get; set; }

    /// <summary>حساب هزینه جرایم دیرکرد اعلام‌شده توسط بانک.</summary>
    public int? LateFeeExpenseAccountId { get; set; }
    public Account? LateFeeExpenseAccount { get; set; }

    /// <summary>سند حسابداری دریافت اصل تسهیلات.</summary>
    public int? DisbursementTransactionId { get; set; }
    public Transaction? DisbursementTransaction { get; set; }

    public bool IsClosed { get; set; }
    public string? Description { get; set; }

    public ICollection<BankFinancingInstallment> Installments { get; set; }
        = new List<BankFinancingInstallment>();
}
