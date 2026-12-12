using MyFirstCoreApp.Domain.Common;
using MyFirstCoreApp.Domain.Entities.Accounting;
using MyFirstCoreApp.Domain.Enums;

namespace MyFirstCoreApp.Domain.Entities.Invoicing;

/// <summary>تنظیم شماره‌گذاری یک نوع فاکتور در یک سال مالی و شرکت.</summary>
public class InvoiceNumberingSetting : TenantEntity
{
    public int FiscalYearId { get; set; }
    public FiscalYear FiscalYear { get; set; } = null!;
    public InvoiceType InvoiceType { get; set; }
    public string Prefix { get; set; } = "{YEAR}-{TYPE}-";
    public string Suffix { get; set; } = string.Empty;
    public int PaddingLength { get; set; } = 5;
    public int StartNumber { get; set; } = 1;
}