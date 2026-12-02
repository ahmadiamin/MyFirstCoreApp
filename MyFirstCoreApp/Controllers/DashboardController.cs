using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using MyFirstCoreApp.Application.Common.Utilities;
using MyFirstCoreApp.Application.Interfaces;
using MyFirstCoreApp.Domain.Entities.Identity;
using MyFirstCoreApp.Domain.Entities.Dashboard;
using MyFirstCoreApp.Infrastructure.Persistence.Seed;
using MyFirstCoreApp.Domain.Enums;
using MyFirstCoreApp.Infrastructure.Persistence;
using MyFirstCoreApp.Models.ViewModels;

namespace MyFirstCoreApp.Controllers
{
    [Authorize]
    public class DashboardController : Controller
    {
        private readonly ApplicationDbContext _context;
        private readonly ITenantService _tenantService;
        private readonly UserManager<ApplicationUser> _userManager;
        private readonly IDashboardService _dashboardService;
        private readonly IAuthorizationService _authorization;
        private readonly TimeProvider _timeProvider;
        private readonly ILogger<DashboardController> _logger;
        private readonly ILoginCapacityService _capacityService;
        private readonly ILoginCapacityAccessor _capacityAccessor;

        public DashboardController(
            ApplicationDbContext context,
            ITenantService tenantService,
            UserManager<ApplicationUser> userManager,
            IDashboardService dashboardService,
            IAuthorizationService authorization,
            TimeProvider timeProvider,
            ILogger<DashboardController> logger,
            ILoginCapacityService capacityService,
            ILoginCapacityAccessor capacityAccessor)
        {
            _context = context;
            _tenantService = tenantService;
            _userManager = userManager;
            _dashboardService = dashboardService;
            _authorization = authorization;
            _timeProvider = timeProvider;
            _logger = logger;
            _capacityService = capacityService;
            _capacityAccessor = capacityAccessor;
        }

        public async Task<IActionResult> Index()
        {
            var userId = _userManager.GetUserId(User);
            if (string.IsNullOrEmpty(userId))
                return Challenge();

            // چک Tenant پیش‌فرض
            var tenantIdClaim = User.FindFirst("TenantId")?.Value;

            if (string.IsNullOrEmpty(tenantIdClaim))
            {
                // کسی که هم مدیر است و هم کارمند، اول می‌گوید با کدام سمت وارد می‌شود
                // (با یک سمت یا بدون سمت، سؤالی پرسیده نمی‌شود)
                var capacity = await _capacityService.GetAsync(userId);

                if (capacity.NeedsChoice && _capacityAccessor.GetChosen(userId) == null)
                    return RedirectToAction("Choose", "Capacity", new { area = "Tenancy" });

                var tenants = await _tenantService.GetUserTenantsAsync(userId);

                if (!tenants.Any())
                    return RedirectToAction("Create", "Tenant", new { area = "Tenancy" });

                return RedirectToAction("Select", "Tenant", new { area = "Tenancy" });
            }

            var tenantId = int.Parse(tenantIdClaim);

            await DashboardWidgetSeeder.EnsureTenantAsync(_context, tenantId);
            var widgetSettings = await _context.TenantDashboardWidgets.AsNoTracking()
                .Where(x => x.TenantId == tenantId && x.IsEnabled && x.WidgetDefinition.IsActive)
                .Select(x => new DashboardWidgetSettingItem
                {
                    Id = x.Id, Key = x.WidgetDefinition.Key, Title = x.TitleOverride ?? x.WidgetDefinition.Title,
                    TitleOverride = x.TitleOverride, Icon = x.IconOverride ?? x.WidgetDefinition.Icon,
                    IconOverride = x.IconOverride, OutputType = x.OutputTypeOverride ?? x.WidgetDefinition.OutputType,
                    Size = x.Size, SortOrder = x.SortOrder, IsEnabled = x.IsEnabled,
                    RequiredPermission = x.WidgetDefinition.RequiredPermission
                }).ToListAsync();

            // اطلاعات Tenant
            var tenant = await _tenantService.GetByIdAsync(tenantId);
            var isOwner = await _tenantService.IsUserOwnerAsync(tenantId, userId);

            var model = new DashboardViewModel
            {
                TenantName = tenant?.Name ?? "",
                TenantLegalName = tenant?.LegalName,
                IsTenantOwner = isOwner,

                // ویجت‌ها فقط برای کاربرانِ دارای دسترسیِ مربوطه (همان دسترسی‌های موجود)
                ShowSystemStats = await HasAsync("User.View"),
                ShowFinance = await HasAsync("Report.Ledger"),
                ShowCheques = await HasAsync("Cheque.View"),
                ShowInvoices = await HasAsync("Invoice.View"),
                ShowProjectSummary = await HasAsync("Project.Report.View"),
                ShowBankFinancingSummary = await HasAsync("BankFinancing.Report.View")
            };

            model.Widgets = widgetSettings.ToDictionary(x => x.Key, StringComparer.OrdinalIgnoreCase);
            model.ShowSystemStats = model.ShowSystemStats && model.Widgets.ContainsKey("system-stats");
            model.ShowFinance = model.ShowFinance && (model.Widgets.ContainsKey("finance-summary") ||
                model.Widgets.ContainsKey("balances-summary") || model.Widgets.ContainsKey("monthly-flow"));
            model.ShowCheques = model.ShowCheques && (model.Widgets.ContainsKey("cheques-summary") ||
                model.Widgets.ContainsKey("cheques-due") || model.Widgets.ContainsKey("monthly-obligations"));
            model.ShowInvoices = model.ShowInvoices && model.Widgets.ContainsKey("invoices-summary");
            model.ShowProjectSummary = model.ShowProjectSummary && model.Widgets.ContainsKey("projects-summary");
            model.ShowBankFinancingSummary = model.ShowBankFinancingSummary &&
                (model.Widgets.ContainsKey("bank-financing-summary") || model.Widgets.ContainsKey("monthly-obligations"));

            if (model.ShowBankFinancingSummary)
            {
                var today = _timeProvider.Today();
                var financings = await _context.BankFinancings.AsNoTracking()
                    .Where(x => x.TenantId == tenantId)
                    .Select(x => new { x.Id, x.OriginalPrincipalAmount, x.IsClosed })
                    .ToListAsync();

                var principalRepayments = await _context.BankFinancingPaymentAllocations.AsNoTracking()
                    .Where(x => x.TenantId == tenantId &&
                        x.BankFinancingPayment.TenantId == tenantId &&
                        x.BankFinancingPayment.Status == BankFinancingPaymentStatus.Settled)
                    .GroupBy(x => x.Installment.BankFinancingId)
                    .Select(g => new { FinancingId = g.Key, Amount = g.Sum(x => x.PrincipalAmount) })
                    .ToListAsync();

                var repaidLookup = principalRepayments.ToDictionary(x => x.FinancingId, x => x.Amount);
                model.BankFinancingCount = financings.Count(x => !x.IsClosed);
                model.BankFinancingOutstandingPrincipal = financings.Sum(x =>
                    Math.Max(0, x.OriginalPrincipalAmount -
                        (repaidLookup.TryGetValue(x.Id, out var repaid) ? repaid : 0m)));

                var overdueInstallments = await _context.BankFinancingInstallments.AsNoTracking()
                    .Where(x => x.TenantId == tenantId && x.BankFinancing.TenantId == tenantId &&
                        !x.BankFinancing.IsClosed && x.DueDate < today)
                    .Select(x => new
                    {
                        x.Amount,
                        x.LateFeeAmount,
                        Settled = x.PaymentAllocations
                            .Where(a => a.TenantId == tenantId &&
                                a.BankFinancingPayment.Status == BankFinancingPaymentStatus.Settled)
                            .Sum(a => (decimal?)a.Amount) ?? 0m
                    })
                    .ToListAsync();

                var overdueRows = overdueInstallments
                    .Select(x => new { Remaining = Math.Max(0, x.Amount + x.LateFeeAmount - x.Settled) })
                    .Where(x => x.Remaining > 0)
                    .ToList();
                model.OverdueBankFinancingInstallmentCount = overdueRows.Count;
                model.OverdueBankFinancingAmount = overdueRows.Sum(x => x.Remaining);
            }

            // تعهدات ماهانه: مانده تمام اقساط و چک‌های تسویه‌نشده در ماه جاری و ۱۱ ماه بعد، حتی اگر سررسیدشان گذشته باشد.
            if (model.ShowBankFinancingSummary || model.ShowCheques)
            {
                var today = _timeProvider.Today();
                var firstMonth = PersianDate.StartOfMonth(today);
                var endExclusive = PersianDate.AddMonths(firstMonth, 12);
                var monthNames = new[] { "فروردین", "اردیبهشت", "خرداد", "تیر", "مرداد", "شهریور",
                    "مهر", "آبان", "آذر", "دی", "بهمن", "اسفند" };

                var monthlyRows = Enumerable.Range(0, 12).Select(i =>
                {
                    var monthDate = PersianDate.AddMonths(firstMonth, i);
                    var parts = PersianDate.ToParts(monthDate);
                    return new DashboardMonthlyObligationItem
                    {
                        MonthKey = $"{parts.Year:0000}/{parts.Month:00}",
                        MonthLabel = $"{monthNames[parts.Month - 1]} {parts.Year}"
                    };
                }).ToList();

                if (model.ShowBankFinancingSummary)
                {
                    var installmentRows = await _context.BankFinancingInstallments.AsNoTracking()
                        .Where(x => x.TenantId == tenantId &&
                            x.BankFinancing.TenantId == tenantId &&
                            !x.BankFinancing.IsClosed &&
                            x.DueDate >= firstMonth && x.DueDate < endExclusive)
                        .Select(x => new
                        {
                            x.DueDate,
                            x.Amount,
                            x.LateFeeAmount,
                            SettledAmount = x.PaymentAllocations
                                .Where(a => a.TenantId == tenantId &&
                                    a.BankFinancingPayment.TenantId == tenantId &&
                                    a.BankFinancingPayment.Status == BankFinancingPaymentStatus.Settled)
                                .Sum(a => (decimal?)a.Amount) ?? 0m
                        })
                        .ToListAsync();

                    var installmentTotals = installmentRows
                        .Select(x =>
                        {
                            var totalAmount = x.Amount + x.LateFeeAmount;
                            return new
                            {
                                Parts = PersianDate.ToParts(x.DueDate),
                                Paid = Math.Min(totalAmount, x.SettledAmount),
                                Remaining = Math.Max(0m, totalAmount - x.SettledAmount)
                            };
                        })
                        // اقساط تسویه‌شده نیز برای نمایش مجموع پرداختی ماه حفظ می‌شوند.
                        .GroupBy(x => $"{x.Parts.Year:0000}/{x.Parts.Month:00}")
                        .ToDictionary(g => g.Key, g => new
                        {
                            PaidAmount = g.Sum(x => x.Paid),
                            Amount = g.Sum(x => x.Remaining),
                            Count = g.Count()
                        });

                    foreach (var month in monthlyRows)
                    {
                        if (installmentTotals.TryGetValue(month.MonthKey, out var total))
                        {
                            month.InstallmentPaidAmount = total.PaidAmount;
                            month.InstallmentAmount = total.Amount;
                            month.InstallmentCount = total.Count;
                        }
                    }
                }

                if (model.ShowCheques)
                {
                    var chequeRows = await _context.Cheques.AsNoTracking()
                        .Where(x => x.TenantId == tenantId && !x.IsDeleted &&
                            x.Direction == ChequeDirection.Issued &&
                            (x.Status == ChequeStatus.InProgress ||
                             x.Status == ChequeStatus.RePresented ||
                             x.Status == ChequeStatus.Bounced) &&
                            x.DueDate >= firstMonth && x.DueDate < endExclusive)
                        .Select(x => new { x.DueDate, x.Amount })
                        .ToListAsync();

                    var chequeTotals = chequeRows
                        .GroupBy(x =>
                        {
                            var parts = PersianDate.ToParts(x.DueDate);
                            return $"{parts.Year:0000}/{parts.Month:00}";
                        })
                        .ToDictionary(g => g.Key, g => new { Amount = g.Sum(x => x.Amount), Count = g.Count() });

                    foreach (var month in monthlyRows)
                    {
                        if (chequeTotals.TryGetValue(month.MonthKey, out var total))
                        {
                            month.ChequeAmount = total.Amount;
                            month.ChequeCount = total.Count;
                        }
                    }
                }

                model.MonthlyObligations = monthlyRows;
            }

            if (model.ShowProjectSummary)
            {
                var today = _timeProvider.Today();
                model.ActiveProjectCount = await _context.Projects.CountAsync(x => x.TenantId == tenantId && x.Status == ProjectStatus.Active);
                model.OnHoldProjectCount = await _context.Projects.CountAsync(x => x.TenantId == tenantId && x.Status == ProjectStatus.OnHold);
                model.CompletedProjectCount = await _context.Projects.CountAsync(x => x.TenantId == tenantId && x.Status == ProjectStatus.Completed);

                var delayedStagesQuery = _context.ProjectStages.AsNoTracking()
                    .Where(x =>
                        x.TenantId == tenantId &&
                        x.Project.TenantId == tenantId &&
                        x.PlannedEndDate.HasValue &&
                        x.PlannedEndDate.Value < today &&
                        x.Status != ProjectStageStatus.Completed &&
                        x.Status != ProjectStageStatus.Skipped &&
                        x.Status != ProjectStageStatus.Cancelled);

                model.DelayedProjectStageCount = await delayedStagesQuery.CountAsync();
                var delayedStages = await delayedStagesQuery
                    .OrderBy(x => x.PlannedEndDate)
                    .Take(4)
                    .Select(x => new
                    {
                        x.ProjectId,
                        ProjectTitle = x.Project.Title,
                        StageTitle = x.Title,
                        PlannedEndDate = x.PlannedEndDate!.Value
                    })
                    .ToListAsync();
                model.DelayedProjectStages = delayedStages.Select(x => new DashboardDelayedStageItem
                {
                    ProjectId = x.ProjectId,
                    ProjectTitle = x.ProjectTitle,
                    StageTitle = x.StageTitle,
                    PlannedEndDate = x.PlannedEndDate,
                    DelayDays = today.DayNumber - x.PlannedEndDate.DayNumber
                }).ToList();
            }

            // آمار سیستم (کاربران این شرکت؛ نقش‌ها/دسترسی‌ها/منوها سراسری‌اند، فقط برای دارندگان User.View)
            if (model.ShowSystemStats)
            {
                model.UserCount = await _context.UserTenants
                    .Where(ut => ut.TenantId == tenantId && !ut.IsDeleted)
                    .CountAsync();

                model.RoleCount = await _context.Roles.CountAsync();
                model.PermissionCount = await _context.Permissions.CountAsync(x => x.IsActive);
                model.MenuCount = await _context.Menus.CountAsync(x => x.IsActive);
            }

            // شمارنده‌های حسابداری (مقدار واقعی؛ قبلاً همه ۰ بودند)
            model.ContactCount = await _context.Contacts
                .CountAsync(c => c.TenantId == tenantId && c.IsActive);

            model.ProductCount = await _context.Products
                .CountAsync(p => p.TenantId == tenantId && p.IsActive);

            model.InvoiceCount = await _context.Invoices
                .CountAsync(i => i.TenantId == tenantId);

            model.ChequeCount = await _context.Cheques
                .CountAsync(c => c.TenantId == tenantId
                              && (c.Status == ChequeStatus.InProgress || c.Status == ChequeStatus.RePresented));

            // خلاصه‌ی مالی: اگر نشد (مثلاً Migration پروسیجرها هنوز اجرا نشده)،
            // داشبورد نمی‌شکند؛ فقط بخش مالی نمایش داده نمی‌شود و خطا لاگ می‌شود.
            if (model.ShowFinance || model.ShowCheques || model.ShowInvoices)
            {
                try
                {
                    var summary = await _dashboardService.GetSummaryAsync();

                    model.Summary = summary;
                    model.TotalSales = summary.SalesTotal;
                    model.TotalPurchases = summary.PurchasesTotal;
                    model.FiscalRangeText =
                        $"{PersianDate.Format(summary.FiscalFrom)} تا {PersianDate.Format(summary.FiscalTo)}";
                    model.TodayText = PersianDate.Format(summary.Today);
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "خلاصه‌ی مالی داشبورد در دسترس نبود");
                }
            }

            if (string.IsNullOrEmpty(model.TodayText))
                model.TodayText = PersianDate.Format(_timeProvider.Today());

            return View(model);
        }


        [HttpGet]
        public async Task<IActionResult> Configure()
        {
            var tenantId = GetCurrentTenantId();
            if (tenantId == null) return Forbid();
            var userId = _userManager.GetUserId(User);
            if (string.IsNullOrEmpty(userId) || !await _tenantService.IsUserOwnerAsync(tenantId.Value, userId))
                return Forbid();

            await DashboardWidgetSeeder.EnsureTenantAsync(_context, tenantId.Value);
            var model = new DashboardConfigureViewModel
            {
                Widgets = await _context.TenantDashboardWidgets
                    .Where(x => x.TenantId == tenantId.Value && x.WidgetDefinition.IsActive)
                    .OrderBy(x => x.SortOrder)
                    .Select(x => new DashboardWidgetSettingItem
                    {
                        Id = x.Id, Key = x.WidgetDefinition.Key, Title = x.WidgetDefinition.Title,
                        TitleOverride = x.TitleOverride, Icon = x.WidgetDefinition.Icon,
                        IconOverride = x.IconOverride, OutputType = x.WidgetDefinition.OutputType,
                        Size = x.Size, SortOrder = x.SortOrder, IsEnabled = x.IsEnabled,
                        RequiredPermission = x.WidgetDefinition.RequiredPermission
                    }).ToListAsync()
            };
            return View(model);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Configure(DashboardConfigureViewModel model)
        {
            var tenantId = GetCurrentTenantId();
            if (tenantId == null) return Forbid();
            var userId = _userManager.GetUserId(User);
            if (string.IsNullOrEmpty(userId) || !await _tenantService.IsUserOwnerAsync(tenantId.Value, userId))
                return Forbid();

            var rows = await _context.TenantDashboardWidgets
                .Where(x => x.TenantId == tenantId.Value).ToListAsync();
            foreach (var item in model.Widgets ?? new List<DashboardWidgetSettingItem>())
            {
                var row = rows.FirstOrDefault(x => x.Id == item.Id);
                if (row == null) continue;
                if (item.Size is not ("sm" or "md" or "lg" or "full") ||
                    (item.TitleOverride?.Length ?? 0) > 200 ||
                    (item.IconOverride?.Length ?? 0) > 100)
                    return BadRequest("اندازه، عنوان یا آیکون یکی از ویجت‌ها معتبر نیست.");
                row.IsEnabled = item.IsEnabled;
                row.TitleOverride = string.IsNullOrWhiteSpace(item.TitleOverride) ? null : item.TitleOverride.Trim();
                row.IconOverride = string.IsNullOrWhiteSpace(item.IconOverride) ? null : item.IconOverride.Trim();
                row.Size = item.Size;
                row.SortOrder = item.SortOrder;
            }
            await _context.SaveChangesAsync();
            TempData["Success"] = "چیدمان داشبورد شرکت ذخیره شد.";
            return RedirectToAction(nameof(Index));
        }

        private int? GetCurrentTenantId()
            => int.TryParse(User.FindFirst("TenantId")?.Value, out var tenantId) ? tenantId : null;

        [HttpGet]
        public async Task<IActionResult> MonthlyObligations(string monthKey)
        {
            var tenantIdClaim = User.FindFirst("TenantId")?.Value;
            if (!int.TryParse(tenantIdClaim, out var tenantId))
                return Forbid();

            var parts = (monthKey ?? string.Empty).Split('/');
            if (parts.Length != 2 ||
                !int.TryParse(parts[0], out var year) ||
                !int.TryParse(parts[1], out var month) ||
                month is < 1 or > 12 ||
                !PersianDate.TryParse($"{year:0000}/{month:00}/01", out var from))
                return BadRequest(new { message = "ماه انتخاب‌شده معتبر نیست." });

            var to = PersianDate.AddMonths(from, 1);

            // مجوزهای هر بخش جداگانه بررسی می‌شوند تا جزئیات فقط برای کاربران مجاز برگردد.
            var canViewInstallments = await HasAsync("BankFinancing.Report.View");
            var canViewCheques = await HasAsync("Cheque.View");

            var installmentItems = new List<object>();
            if (canViewInstallments)
            {
                var installments = await _context.BankFinancingInstallments.AsNoTracking()
                    .Where(x => x.TenantId == tenantId &&
                        x.BankFinancing.TenantId == tenantId &&
                        !x.BankFinancing.IsClosed &&
                        x.DueDate >= from && x.DueDate < to)
                    .Select(x => new
                    {
                        x.InstallmentNumber,
                        x.DueDate,
                        FinancingTitle = x.BankFinancing.Title,
                        TotalAmount = x.Amount + x.LateFeeAmount,
                        SettledAmount = x.PaymentAllocations
                            .Where(a => a.TenantId == tenantId &&
                                a.BankFinancingPayment.TenantId == tenantId &&
                                a.BankFinancingPayment.Status == BankFinancingPaymentStatus.Settled)
                            .Sum(a => (decimal?)a.Amount) ?? 0m
                    })
                    .ToListAsync();

                installmentItems = installments
                    .Select(x => new
                    {
                        title = x.FinancingTitle,
                        number = x.InstallmentNumber,
                        dueDate = PersianDate.Format(x.DueDate),
                        totalAmount = x.TotalAmount,
                        paidAmount = Math.Min(x.TotalAmount, x.SettledAmount),
                        remainingAmount = Math.Max(0m, x.TotalAmount - x.SettledAmount)
                    })
                    .OrderBy(x => x.dueDate)
                    .ThenBy(x => x.number)
                    .Cast<object>()
                    .ToList();
            }

            var chequeItems = new List<object>();
            if (canViewCheques)
            {
                var cheques = await _context.Cheques.AsNoTracking()
                    .Where(x => x.TenantId == tenantId && !x.IsDeleted &&
                        x.Direction == ChequeDirection.Issued &&
                        (x.Status == ChequeStatus.InProgress ||
                         x.Status == ChequeStatus.RePresented ||
                         x.Status == ChequeStatus.Bounced) &&
                        x.DueDate >= from && x.DueDate < to)
                    .Select(x => new
                    {
                        x.ChequeNumber,
                        x.DueDate,
                        x.Amount,
                        ContactName = x.Contact != null ? x.Contact.Name : null,
                        x.Status
                    })
                    .ToListAsync();

                chequeItems = cheques.Select(x => new
                {
                    number = x.ChequeNumber,
                    contact = x.ContactName,
                    dueDate = PersianDate.Format(x.DueDate),
                    amount = x.Amount,
                    status = x.Status == ChequeStatus.Bounced ? "برگشتی" :
                        x.Status == ChequeStatus.RePresented ? "ارائه مجدد" : "در جریان"
                }).OrderBy(x => x.dueDate).Cast<object>().ToList();
            }

            return Json(new { installments = installmentItems, cheques = chequeItems });
        }

        private async Task<bool> HasAsync(string policy)
            => (await _authorization.AuthorizeAsync(User, policy)).Succeeded;
    }
}
