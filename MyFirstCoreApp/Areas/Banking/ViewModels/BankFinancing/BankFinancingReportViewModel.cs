using MyFirstCoreApp.Application.Common.Utilities;

namespace MyFirstCoreApp.Areas.Banking.ViewModels.BankFinancing;

public sealed class BankFinancingReportViewModel
{
    public string? FromDate { get; set; }
    public string? ToDate { get; set; }
    public DateOnly AsOfDate { get; set; }
    public decimal TotalOriginalPrincipal { get; set; }
    public decimal TotalPrincipalRepaid { get; set; }
    public decimal TotalOutstandingPrincipal { get; set; }
    public decimal TotalSettledPayments { get; set; }
    public decimal TotalPendingPayments { get; set; }
    public int ActiveFinancingCount { get; set; }
    public int OverdueInstallmentCount { get; set; }
    public decimal TotalOverdueAmount { get; set; }
    public List<BankFinancingReportRow> Financings { get; set; } = [];
    public List<BankFinancingOverdueInstallmentRow> OverdueInstallments { get; set; } = [];
}

public sealed class BankFinancingReportRow
{
    public int Id { get; set; }
    public string Title { get; set; } = string.Empty;
    public string? ContractNumber { get; set; }
    public string BankName { get; set; } = "—";
    public DateOnly ContractDate { get; set; }
    public decimal OriginalPrincipal { get; set; }
    public decimal PrincipalRepaid { get; set; }
    public decimal OutstandingPrincipal { get; set; }
    public decimal SettledPayments { get; set; }
    public decimal PendingPayments { get; set; }
    public int InstallmentCount { get; set; }
    public int OverdueInstallmentCount { get; set; }
    public decimal OverdueAmount { get; set; }
    public bool IsClosed { get; set; }
}

public sealed class BankFinancingOverdueInstallmentRow
{
    public int FinancingId { get; set; }
    public string FinancingTitle { get; set; } = string.Empty;
    public int InstallmentId { get; set; }
    public int InstallmentNumber { get; set; }
    public DateOnly DueDate { get; set; }
    public decimal Amount { get; set; }
    public decimal SettledAmount { get; set; }
    public decimal PendingAmount { get; set; }
    public decimal RemainingAmount { get; set; }
    public int DelayDays { get; set; }
}
