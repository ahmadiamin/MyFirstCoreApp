namespace MyFirstCoreApp.Areas.Accounting.ViewModels.LegacyAccountReconciliation;

public class LegacyAccountReconciliationDetailsViewModel
{
    public int AccountId { get; set; }
    public string? AccountCode { get; set; }
    public string AccountName { get; set; } = string.Empty;
    public string AccountTypeName { get; set; } = string.Empty;
    public List<LegacyAccountDocumentLineViewModel> Lines { get; set; } = new();
}

public class LegacyAccountDocumentLineViewModel
{
    public int TransactionId { get; set; }
    public int TransactionNumber { get; set; }
    public DateOnly TransactionDate { get; set; }
    public string? TransactionDescription { get; set; }
    public string? ReferenceType { get; set; }
    public bool IsPosted { get; set; }
    public int LineNumber { get; set; }
    public decimal Debit { get; set; }
    public decimal Credit { get; set; }
    public string? Description { get; set; }
    public string? ContactName { get; set; }
    public List<LegacyAccountCounterpartLineViewModel> Counterparts { get; set; } = new();
}

public class LegacyAccountCounterpartLineViewModel
{
    public int TransactionId { get; set; }
    public string? AccountCode { get; set; }
    public string AccountName { get; set; } = string.Empty;
    public decimal Debit { get; set; }
    public decimal Credit { get; set; }
    public string? ContactName { get; set; }
}
