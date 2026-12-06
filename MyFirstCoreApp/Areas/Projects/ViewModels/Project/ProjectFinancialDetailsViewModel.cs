using MyFirstCoreApp.Domain.Enums;

namespace MyFirstCoreApp.Areas.Projects.ViewModels.Project;

public sealed class ProjectFinancialDetailsViewModel
{
    public int ProjectId { get; set; }
    public string ProjectTitle { get; set; } = string.Empty;
    public string? ProjectCode { get; set; }
    public ProjectStatus Status { get; set; }
    public List<ProjectFinancialInvoiceRow> Invoices { get; set; } = [];
    public List<ProjectFinancialExpenseRow> Expenses { get; set; } = [];

    public decimal Sales => Invoices.Where(x => x.Type is InvoiceType.Sale or InvoiceType.SalesReturn).Sum(x => x.NetAmount);
    public decimal Purchases => Invoices.Where(x => x.Type is InvoiceType.Purchase or InvoiceType.PurchaseReturn).Sum(x => x.NetAmount);
    public decimal TotalSettlementDiscounts => Invoices.Sum(x => x.SettlementDiscount);
    public decimal TotalExpenses => Expenses.Sum(x => x.Amount);
    public decimal TotalCosts => Purchases + TotalExpenses;
    public decimal ProfitOrLoss => Sales - TotalCosts;
    public decimal ReceivedFromCustomers => Invoices.Where(x => x.Type is InvoiceType.Sale or InvoiceType.SalesReturn).Sum(x => x.PaidAmount);
    public decimal PaidToSuppliers => Invoices.Where(x => x.Type is InvoiceType.Purchase or InvoiceType.PurchaseReturn).Sum(x => x.PaidAmount);
    public decimal PaidProjectExpenses => Expenses.Sum(x => x.PaidAmount);
    public decimal CustomerReceivable => Sales - ReceivedFromCustomers;
    public decimal SupplierPayable => Purchases - PaidToSuppliers;
    public decimal UnpaidProjectExpenses => TotalExpenses - PaidProjectExpenses;
    public decimal NetCashFlow => ReceivedFromCustomers - PaidToSuppliers - PaidProjectExpenses;
}

public sealed class ProjectFinancialInvoiceRow
{
    public int InvoiceId { get; set; }
    public int Number { get; set; }
    public DateOnly Date { get; set; }
    public InvoiceType Type { get; set; }
    /// <summary>Allocated final invoice amount, after ordinary invoice discount and tax.</summary>
    public decimal Amount { get; set; }
    /// <summary>Allocated invoice header discount; already included in Amount.</summary>
    public decimal InvoiceDiscountAmount { get; set; }
    /// <summary>Allocated final settlement discount, deducted from project result.</summary>
    public decimal SettlementDiscount { get; set; }
    public decimal NetAmount => Amount - SettlementDiscount;
    public decimal PaidAmount { get; set; }
    public decimal RemainingAmount => NetAmount - PaidAmount;
}

public sealed class ProjectFinancialExpenseRow
{
    public int ExpenseId { get; set; }
    public int Number { get; set; }
    public DateOnly Date { get; set; }
    public string Description { get; set; } = string.Empty;
    public decimal Amount { get; set; }
    public decimal PaidAmount { get; set; }
    public decimal RemainingAmount => Amount - PaidAmount;
}
