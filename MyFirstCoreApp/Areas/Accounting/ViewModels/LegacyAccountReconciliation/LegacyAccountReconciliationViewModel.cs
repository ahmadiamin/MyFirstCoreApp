namespace MyFirstCoreApp.Areas.Accounting.ViewModels.LegacyAccountReconciliation;

public class LegacyAccountReconciliationViewModel
{
    public int TotalAccounts { get; set; }
    public int AccountsWithActivity { get; set; }
    public int TotalLines { get; set; }
    public decimal PostedDebit { get; set; }
    public decimal PostedCredit { get; set; }
    public List<LegacyAccountReconciliationRowViewModel> Rows { get; set; } = new();
}

public class LegacyAccountReconciliationRowViewModel
{
    public int Id { get; set; }
    public string? Code { get; set; }
    public string Name { get; set; } = string.Empty;
    public string AccountTypeName { get; set; } = string.Empty;
    public int LevelNumber { get; set; }
    public bool IsDeleted { get; set; }
    public bool IsActive { get; set; }
    public string AccountStatusName { get; set; } = string.Empty;
    public int DeletedLineCount { get; set; }
    public int DeletedTransactionLineCount { get; set; }
    public int OperationalReferenceCount { get; set; }
    public string OperationalReferenceSummary { get; set; } = string.Empty;
    public string? SuggestedCode { get; set; }
    public string? SuggestedName { get; set; }
    public string SuggestionStatus { get; set; } = "نیازمند بررسی";
    public string SuggestionReason { get; set; } = string.Empty;
    public int TotalLineCount { get; set; }
    public int PostedLineCount { get; set; }
    public int DraftLineCount { get; set; }
    public decimal PostedDebit { get; set; }
    public decimal PostedCredit { get; set; }
    public decimal NetBalance => PostedDebit - PostedCredit;
    public List<LegacyAccountMovementViewModel> Movements { get; set; } = new();
}

public class LegacyAccountMovementViewModel
{
    public int AccountId { get; set; }
    public string? ReferenceType { get; set; }
    public string ReferenceTypeName { get; set; } = string.Empty;
    public bool IsPosted { get; set; }
    public bool IsLineDeleted { get; set; }
    public bool IsTransactionDeleted { get; set; }
    public int LineCount { get; set; }
    public decimal Debit { get; set; }
    public decimal Credit { get; set; }
}
