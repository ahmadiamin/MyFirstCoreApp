namespace MyFirstCoreApp.Areas.Accounting.ViewModels.LegacyAccountReconciliation;

public class LegacyAccountReconciliationDetailsViewModel
{
    public int AccountId { get; set; }
    public string? AccountCode { get; set; }
    public string AccountName { get; set; } = string.Empty;
    public string AccountTypeName { get; set; } = string.Empty;
    public int UnmappedLineCount { get; set; }
    public int NoChangeLineCount { get; set; }
    public int ConditionalLineCount { get; set; }
    public int ConfirmedLineCount { get; set; }
    public List<LegacyAccountSuggestedMappingSummaryViewModel> SuggestedMappings { get; set; } = new();
    public List<LegacyAccountDocumentLineViewModel> Lines { get; set; } = new();
}

public class LegacyAccountSuggestedMappingSummaryViewModel
{
    public string TargetCode { get; set; } = string.Empty;
    public string TargetName { get; set; } = string.Empty;
    public int LineCount { get; set; }
    public int PostedLineCount { get; set; }
    public int PersonalScopeLineCount { get; set; }
    public int BusinessScopeLineCount { get; set; }
    public int UnclassifiedScopeLineCount { get; set; }
    public decimal Debit { get; set; }
    public decimal Credit { get; set; }
}

public class LegacyAccountDocumentLineViewModel
{
    public int TransactionLineId { get; set; }
    public int TransactionId { get; set; }
    public int TransactionNumber { get; set; }
    public DateOnly TransactionDate { get; set; }
    public string? TransactionDescription { get; set; }
    public string? ReferenceType { get; set; }
    public int? ReferenceId { get; set; }
    public int TransactionType { get; set; }
    public string TransactionTypeName { get; set; } = string.Empty;
    public string AccountingScopeName { get; set; } = string.Empty;
    public bool IsPosted { get; set; }
    public int LineNumber { get; set; }
    public decimal Debit { get; set; }
    public decimal Credit { get; set; }
    public string? Description { get; set; }
    public string? ContactName { get; set; }
    public string? SuggestedTargetCode { get; set; }
    public string? SuggestedTargetName { get; set; }
    public string MappingStatus { get; set; } = "نیازمند بررسی";
    public string MappingReason { get; set; } = string.Empty;
    public string? SourceDetail { get; set; }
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
