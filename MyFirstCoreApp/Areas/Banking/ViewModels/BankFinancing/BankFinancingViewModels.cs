using Microsoft.AspNetCore.Mvc.Rendering;
using System.ComponentModel.DataAnnotations;
using MyFirstCoreApp.Domain.Entities.Banking;
using BankFinancingEntity = MyFirstCoreApp.Domain.Entities.Banking.BankFinancing;
using MyFirstCoreApp.Domain.Enums;

namespace MyFirstCoreApp.Areas.Banking.ViewModels.BankFinancing;

public sealed class BankFinancingIndexViewModel
{
    public List<BankFinancingListItem> Items { get; set; } = new();
}

public sealed class BankFinancingListItem
{
    public int Id { get; set; }
    public string Title { get; set; } = "";
    public string? ContractNumber { get; set; }
    public DateOnly ContractDate { get; set; }
    public decimal OriginalPrincipalAmount { get; set; }
    public decimal SettledAmount { get; set; }
    public decimal RemainingPrincipal { get; set; }
    public int InstallmentCount { get; set; }
    public bool IsClosed { get; set; }
}

public sealed class BankFinancingCreateViewModel
{
    public string Title { get; set; } = "";
    public string? ContractNumber { get; set; }
    public int? BankContactId { get; set; }
    [Required(ErrorMessage = "تاریخ قرارداد الزامی است.")]
    public string ContractDate { get; set; } = "";
    [Required(ErrorMessage = "تاریخ دریافت وجه الزامی است.")]
    public string DisbursementDate { get; set; } = "";
    public decimal OriginalPrincipalAmount { get; set; }
    public int DisbursementAccountId { get; set; }
    public int LiabilityAccountId { get; set; }
    public int? InterestExpenseAccountId { get; set; }
    public int? LateFeeExpenseAccountId { get; set; }
    public string? Description { get; set; }
    public List<SelectListItem> BankOptions { get; set; } = new();
    public List<SelectListItem> BankAccountOptions { get; set; } = new();
    public List<SelectListItem> LiabilityAccountOptions { get; set; } = new();
    public List<SelectListItem> ExpenseAccountOptions { get; set; } = new();
}

public sealed class BankFinancingDetailsViewModel
{
    public BankFinancingEntity Entity { get; set; } = null!;
    public DateOnly Today { get; set; }
    public List<BankFinancingInstallmentRow> Installments { get; set; } = new();
    public List<SelectListItem> BankAccountOptions { get; set; } = new();
    public List<SelectListItem> ChequeOptions { get; set; } = new();
    public List<SelectListItem> ExpenseAccountOptions { get; set; } = new();
    public List<BankFinancingPaymentRow> Payments { get; set; } = new();
}

public sealed class BankFinancingPaymentRow
{
    public int Id { get; set; }
    public DateOnly Date { get; set; }
    public decimal Amount { get; set; }
    public decimal BankFee { get; set; }
    public string Method { get; set; } = "";
    public string Status { get; set; } = "";
    public string? ChequeNumber { get; set; }
    public string InstallmentNumber { get; set; } = "";
    public bool CanDelete { get; set; }
}

public sealed class BankFinancingInstallmentRow
{
    public int Id { get; set; }
    public int Number { get; set; }
    public DateOnly DueDate { get; set; }
    public decimal Amount { get; set; }
    public decimal? PrincipalAmount { get; set; }
    public decimal? InterestAmount { get; set; }
    public decimal LateFeeAmount { get; set; }
    public decimal SettledAmount { get; set; }
    public decimal PendingAmount { get; set; }
    public decimal RemainingAmount { get; set; }
    public decimal RemainingPrincipalAmount { get; set; }
    public decimal RemainingInterestAmount { get; set; }
    public decimal RemainingLateFeeAmount { get; set; }
    public string? Notes { get; set; }
    public bool CanModify { get; set; }
}

public sealed class BankFinancingInstallmentFormViewModel
{
    public int FinancingId { get; set; }
    public int InstallmentId { get; set; }
    public int InstallmentNumber { get; set; }
    [Required(ErrorMessage = "تاریخ سررسید الزامی است.")]
    public string DueDate { get; set; } = "";
    public decimal Amount { get; set; }
    public decimal? PrincipalAmount { get; set; }
    public decimal? InterestAmount { get; set; }
    public decimal LateFeeAmount { get; set; }
    public string? Notes { get; set; }
}

public sealed class BankFinancingGenerateInstallmentsViewModel
{
    public int FinancingId { get; set; }
    public int SourceInstallmentId { get; set; }
    [Range(1, 120, ErrorMessage = "تعداد اقساط باید بین ۱ تا ۱۲۰ باشد.")]
    public int Count { get; set; } = 8;
    [Range(1, 12, ErrorMessage = "فاصله ماهانه باید بین ۱ تا ۱۲ باشد.")]
    public int IntervalMonths { get; set; } = 1;
}

public sealed class BankFinancingPaymentAllocationFormViewModel
{
    public int InstallmentId { get; set; }
    public decimal Amount { get; set; }
    public decimal PrincipalAmount { get; set; }
    public decimal InterestAmount { get; set; }
    public decimal LateFeeAmount { get; set; }
}

public sealed class BankFinancingPaymentFormViewModel
{
    public int FinancingId { get; set; }
    public int InstallmentId { get; set; }
    public List<BankFinancingPaymentAllocationFormViewModel> Allocations { get; set; } = new();
    [Required(ErrorMessage = "تاریخ پرداخت الزامی است.")]
    public string Date { get; set; } = "";
    public decimal Amount { get; set; }
    public decimal BankFee { get; set; }
    public decimal PrincipalAmount { get; set; }
    public decimal InterestAmount { get; set; }
    public decimal LateFeeAmount { get; set; }
    public PaymentMethod PaymentMethod { get; set; } = PaymentMethod.BankTransfer;
    public int? BankAccountId { get; set; }
    public int? ChequeId { get; set; }
    public string? Reference { get; set; }
    public string? Description { get; set; }
    public List<SelectListItem> BankAccountOptions { get; set; } = new();
    public List<SelectListItem> ChequeOptions { get; set; } = new();
}
