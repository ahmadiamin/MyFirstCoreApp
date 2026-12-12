using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc.Rendering;
using MyFirstCoreApp.Domain.Enums;

namespace MyFirstCoreApp.Areas.Invoicing.ViewModels.InvoiceNumbering;

public class InvoiceNumberingSettingsViewModel
{
    public int FiscalYearId { get; set; }
    public string FiscalYearName { get; set; } = string.Empty;
    public List<SelectListItem> FiscalYears { get; set; } = new();
    public List<InvoiceNumberingRowViewModel> Rows { get; set; } = new();
}

public class InvoiceNumberingRowViewModel
{
    public InvoiceType InvoiceType { get; set; }
    public string TypeTitle { get; set; } = string.Empty;

    [Required, StringLength(50)]
    [Display(Name = "پیشوند")]
    public string Prefix { get; set; } = "{YEAR}-{TYPE}-";

    [StringLength(50)]
    [Display(Name = "پسوند")]
    public string Suffix { get; set; } = string.Empty;

    [Range(1, 12)]
    [Display(Name = "تعداد ارقام")]
    public int PaddingLength { get; set; } = 5;

    [Range(1, int.MaxValue)]
    [Display(Name = "شماره شروع")]
    public int StartNumber { get; set; } = 1;

    public int NextNumber { get; set; }
    public string Preview { get; set; } = string.Empty;
}