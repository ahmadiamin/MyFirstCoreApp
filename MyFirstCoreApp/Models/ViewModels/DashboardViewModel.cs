using MyFirstCoreApp.Application.CustomerPortal;
using MyFirstCoreApp.Application.Dashboard;
using MyFirstCoreApp.Domain.Enums;

namespace MyFirstCoreApp.Models.ViewModels
{
    public class DashboardViewModel
    {
        public Dictionary<string, DashboardWidgetSettingItem> Widgets { get; set; } = new(StringComparer.OrdinalIgnoreCase);
        public List<DashboardAccountBalanceItem> AccountBalances { get; set; } = new();
        // ---------- اطلاعات شرکت ----------
        public string TenantName { get; set; } = string.Empty;
        public string? TenantLegalName { get; set; }
        public bool IsTenantOwner { get; set; }

        // ---------- آمار سیستم (فقط برای کاربرانِ دارای دسترسی) ----------
        public bool ShowSystemStats { get; set; }
        public int UserCount { get; set; }
        public int RoleCount { get; set; }
        public int PermissionCount { get; set; }
        public int MenuCount { get; set; }

        // ---------- شمارنده‌های حسابداری (حالا مقدار واقعی دارند) ----------
        public int ContactCount { get; set; }
        public int ProductCount { get; set; }
        public int InvoiceCount { get; set; }

        /// <summary>چک‌های در انتظار وصول (در جریان + ارائه‌مجدد).</summary>
        public int ChequeCount { get; set; }

        public decimal TotalSales { get; set; }
        public decimal TotalPurchases { get; set; }

        // ---------- ویجت‌های مالی (بر اساس دسترسی کاربر) ----------
        public bool ShowFinance { get; set; }      // Report.Ledger
        public bool ShowCheques { get; set; }      // Cheque.View
        public bool ShowInvoices { get; set; }     // Invoice.View
        public bool ShowProjectSummary { get; set; } // Project.Report.View
        public bool ShowBankFinancingSummary { get; set; } // BankFinancing.Report.View
        public bool ShowAccountBalances { get; set; }
        public List<DashboardAccountBalanceItem> AccountBalances { get; set; } = new();
        public int BankFinancingCount { get; set; }
        public decimal BankFinancingOutstandingPrincipal { get; set; }
        public int OverdueBankFinancingInstallmentCount { get; set; }
        public decimal OverdueBankFinancingAmount { get; set; }
        public List<DashboardMonthlyObligationItem> MonthlyObligations { get; set; } = [];
        public int ActiveProjectCount { get; set; }
        public int OnHoldProjectCount { get; set; }
        public int CompletedProjectCount { get; set; }
        public int DelayedProjectStageCount { get; set; }
        public List<DashboardDelayedStageItem> DelayedProjectStages { get; set; } = [];

        /// <summary>null یعنی خلاصه‌ی مالی در دسترس نبود (مثلاً پروسیجر نصب نشده)؛ بقیه‌ی داشبورد نمایش داده می‌شود.</summary>
        public DashboardSummary? Summary { get; set; }

        public string FiscalRangeText { get; set; } = string.Empty;
        public string TodayText { get; set; } = string.Empty;

        // ---------- اعتبار پیامک ----------
        public bool ShowSystemSmsBalance { get; set; }
        public SmsBalanceResult? SystemSmsBalance { get; set; }

        public bool ShowTenantSmsBalance { get; set; }
        public SmsBalanceResult? TenantSmsBalance { get; set; }
    }

    public sealed class DashboardAccountBalanceItem
    {
        public int Id { get; set; }
        public string Name { get; set; } = string.Empty;
        public string? Code { get; set; }
        public decimal Balance { get; set; }
        public bool IsVisible { get; set; }
    }

    public sealed class DashboardMonthlyObligationItem
    {
        public string MonthKey { get; set; } = string.Empty;
        public string MonthLabel { get; set; } = string.Empty;
        public decimal InstallmentPaidAmount { get; set; }
        public decimal InstallmentAmount { get; set; } // مانده قابل پرداخت
        public int InstallmentCount { get; set; }
        public decimal ChequeAmount { get; set; }
        public int ChequeCount { get; set; }
    }

    public sealed class DashboardDelayedStageItem
    {
        public int ProjectId { get; set; }
        public string ProjectTitle { get; set; } = string.Empty;
        public string StageTitle { get; set; } = string.Empty;
        public DateOnly PlannedEndDate { get; set; }
        public int DelayDays { get; set; }
    }
}


public sealed class DashboardAccountBalanceItem
{
    public int AccountId { get; set; }
    public string Name { get; set; } = string.Empty;
    public string? Code { get; set; }
    public decimal Balance { get; set; }
    public string BalanceSide { get; set; } = "تسویه";
    public bool IsVisible { get; set; }
}
