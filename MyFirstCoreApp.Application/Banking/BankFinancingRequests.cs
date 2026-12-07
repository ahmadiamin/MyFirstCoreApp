using MyFirstCoreApp.Domain.Enums;

namespace MyFirstCoreApp.Application.Banking;

public sealed class CreateBankFinancingRequest
{
    public string Title { get; set; } = string.Empty;
    public string? ContractNumber { get; set; }
    public int? BankContactId { get; set; }
    public DateOnly ContractDate { get; set; }
    public DateOnly DisbursementDate { get; set; }
    public decimal OriginalPrincipalAmount { get; set; }
    public int DisbursementAccountId { get; set; }
    public int LiabilityAccountId { get; set; }
    public int? InterestExpenseAccountId { get; set; }
    public int? LateFeeExpenseAccountId { get; set; }
    public string? Description { get; set; }
}

public sealed class AddBankFinancingInstallmentRequest
{
    public int InstallmentNumber { get; set; }
    public DateOnly DueDate { get; set; }
    public decimal Amount { get; set; }
    public decimal? PrincipalAmount { get; set; }
    public decimal? InterestAmount { get; set; }
    public decimal LateFeeAmount { get; set; }
    public string? Notes { get; set; }
}

public sealed class RegisterBankFinancingPaymentRequest
{
    public DateOnly Date { get; set; }
    public decimal Amount { get; set; }
    public decimal BankFee { get; set; }
    public PaymentMethod PaymentMethod { get; set; }
    public int? BankAccountId { get; set; }
    public int? ChequeId { get; set; }
    public string? Reference { get; set; }
    public string? Description { get; set; }
    public List<BankFinancingPaymentAllocationRequest> Allocations { get; set; } = new();
}

public sealed class BankFinancingPaymentAllocationRequest
{
    public int InstallmentId { get; set; }
    public decimal Amount { get; set; }
    public decimal PrincipalAmount { get; set; }
    public decimal InterestAmount { get; set; }
    public decimal LateFeeAmount { get; set; }
}

public sealed class UpdateBankFinancingExpenseAccountsRequest
{
    public int? InterestExpenseAccountId { get; set; }
    public int? LateFeeExpenseAccountId { get; set; }
}
