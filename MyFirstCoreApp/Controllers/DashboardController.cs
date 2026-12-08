using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using System.Security.Claims;
using System.Text.Json;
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
            var widgetRows = await _context.TenantDashboardWidgets.AsNoTracking()
                .Where(x => x.TenantId == tenantId && x.IsEnabled && x.WidgetDefinition.IsActive)
                .Select(x => new
                {
                    x.Id, Key = x.WidgetDefinition.Key, Title = x.TitleOverride ?? x.WidgetDefinition.Title,
                    x.TitleOverride, Icon = x.IconOverride ?? x.WidgetDefinition.Icon,
                    x.IconOverride, OutputType = x.OutputTypeOverride ?? x.WidgetDefinition.OutputType,
                    x.Size, x.SortOrder, x.IsEnabled, x.ConfigurationJson,
                    RequiredPermission = x.WidgetDefinition.RequiredPermission
                }).ToListAsync();
            var widgetSettings = widgetRows.Select(x =>
            {
                var configuration = ReadWidgetConfiguration(x.ConfigurationJson);
                return new DashboardWidgetSettingItem
                {
                    Id = x.Id, Key = x.Key, Title = x.Title, TitleOverride = x.TitleOverride,
                    Icon = x.Icon, IconOverride = x.IconOverride, OutputType = x.OutputType,
                    Size = x.Size, SortOrder = x.SortOrder, IsEnabled = x.IsEnabled,
                    RequiredPermission = x.RequiredPermission, InnerItemSizes = configuration.InnerItemSizes
                };
            }).ToList();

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
            model.ShowAccountBalances = await HasAsync("Report.Ledger") && model.Widgets.ContainsKey("account-balances");

            if (model.ShowAccountBalances)
            {
                var configJson = await _context.TenantDashboardWidgets.AsNoTracking().Where(x => x.TenantId == tenantId && x.WidgetDefinition.Key == "account-balances").Select(x => x.ConfigurationJson).FirstOrDefaultAsync();
                var selectedIds = JsonSerializer.Deserialize<List<int>>(configJson ?? "[]") ?? new List<int>();
                if (selectedIds.Count > 0)
                {
                    var today = _timeProvider.Today();
                    var fiscalStart = await _context.FiscalYears.Where(x => x.TenantId == tenantId && x.StartDate <= today && x.EndDate >= today).Select(x => (DateOnly?)x.StartDate).FirstOrDefaultAsync() ?? PersianDate.StartOfYear(today);
                    var accounts = await _context.Accounts.AsNoTracking().Where(a => a.TenantId == tenantId && a.IsActive && selectedIds.Contains(a.Id)).Select(a => new { a.Id, a.Name, a.Code, a.AccountType }).ToListAsync();
                    var balances = await _context.TransactionLines.AsNoTracking()
                        .Where(l => l.TenantId == tenantId && l.Transaction.TenantId == tenantId && l.Transaction.IsPosted && l.Transaction.Date <= today && selectedIds.Contains(l.AccountId) &&
                            ((l.Account.AccountType != AccountType.Income && l.Account.AccountType != AccountType.Expense) || l.Transaction.Date >= fiscalStart))
                        .GroupBy(l => l.AccountId).Select(g => new { AccountId = g.Key, Balance = g.Sum(l => l.Debit - l.Credit) })
                        .ToDictionaryAsync(x => x.AccountId, x => x.Balance);
                    var currentUser = await _userManager.FindByIdAsync(userId);
                    var userClaims = currentUser == null ? new List<Claim>() : (await _userManager.GetClaimsAsync(currentUser)).ToList();
                    model.AccountBalances = accounts.OrderBy(a => selectedIds.IndexOf(a.Id)).Select(a => new DashboardAccountBalanceItem
                    {
                        Id = a.Id, Name = a.Name, Code = a.Code,
                        Balance = Math.Abs(balances.TryGetValue(a.Id, out var value) ? value : 0m),
                        BalanceSide = !balances.TryGetValue(a.Id, out var sideValue) || sideValue == 0m ? "تسویه" : sideValue > 0m ? "بدهکار" : "بستانکار",
                        IsHealthy = !balances.TryGetValue(a.Id, out var healthValue) || healthValue == 0m ||
                            (a.AccountType is AccountType.Bank or AccountType.Cash or AccountType.Receivable or AccountType.Expense or AccountType.Contra
                                ? healthValue > 0m
                                : healthValue < 0m),
                        IsVisible = userClaims.Any(c => c.Type == $"DashboardAccountBalance:{tenantId}:{a.Id}" && c.Value == "visible")
                    }).ToList();
                }
            }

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
            var widgetRows = await _context.TenantDashboardWidgets.Include(x => x.WidgetDefinition)
                .Where(x => x.TenantId == tenantId.Value && x.WidgetDefinition.IsActive).OrderBy(x => x.SortOrder).ToListAsync();
            var model = new DashboardConfigureViewModel
            {
                Widgets = widgetRows.Select(x => new DashboardWidgetSettingItem
                {
                    Id = x.Id, Key = x.WidgetDefinition.Key, Title = x.WidgetDefinition.Title, TitleOverride = x.TitleOverride,
                    Icon = x.WidgetDefinition.Icon, IconOverride = x.IconOverride, OutputType = x.WidgetDefinition.OutputType,
                    Size = x.Size, SortOrder = x.SortOrder, IsEnabled = x.IsEnabled, RequiredPermission = x.WidgetDefinition.RequiredPermission,
                    SelectedAccountIds = ReadWidgetConfiguration(x.ConfigurationJson).SelectedAccountIds,
                    InnerItemSizes = ReadWidgetConfiguration(x.ConfigurationJson).InnerItemSizes,
                    InnerItemOptions = GetInnerItemOptions(x.WidgetDefinition.Key)
                }).ToList(),
                AccountOptions = await _context.Accounts.AsNoTracking().Where(a => a.TenantId == tenantId.Value && a.IsActive)
                    .OrderBy(a => a.AccountCategory.SortOrder).ThenBy(a => a.Code).ThenBy(a => a.Name)
                    .Select(a => new DashboardAccountOption { Id = a.Id, Name = a.Name, Code = a.Code }).ToListAsync()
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

            var rows = await _context.TenantDashboardWidgets.Include(x => x.WidgetDefinition)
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
                var configuration = ReadWidgetConfiguration(row.ConfigurationJson);
                if (row.WidgetDefinition.Key == "account-balances")
                {
                    var ids = (item.SelectedAccountIds ?? new List<int>()).Distinct().ToList();
                    var validIds = await _context.Accounts.Where(a => a.TenantId == tenantId.Value && a.IsActive && ids.Contains(a.Id)).Select(a => a.Id).ToListAsync();
                    if (validIds.Count != ids.Count) return BadRequest("یکی از حساب‌های انتخاب‌شده معتبر نیست.");
                    configuration.SelectedAccountIds = validIds;
                }

                var allowedInnerSizes = new[] { "3", "4", "6", "8", "9", "12", "mobile-6", "mobile-12", "compact", "normal", "tall" };
                var validInnerOptions = GetInnerItemOptions(row.WidgetDefinition.Key).Select(x => x.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);
                foreach (var size in item.InnerItemSizes ?? new Dictionary<string, string>())
                {
                    var baseKey = size.Key.EndsWith(":mobile", StringComparison.OrdinalIgnoreCase) ? size.Key[..^7] :
                        size.Key.EndsWith(":height", StringComparison.OrdinalIgnoreCase) ? size.Key[..^7] : size.Key;
                    if (!validInnerOptions.Contains(baseKey) || !allowedInnerSizes.Contains(size.Value))
                        return BadRequest("اندازه یکی از آیتم‌های داخلی ویجت معتبر نیست.");
                    configuration.InnerItemSizes[size.Key] = size.Value;
                }

                if (row.WidgetDefinition.Key == "account-balances" || validInnerOptions.Count > 0)
                    row.ConfigurationJson = JsonSerializer.Serialize(configuration);
            }
            await _context.SaveChangesAsync();
            TempData["Success"] = "چیدمان داشبورد شرکت ذخیره شد.";
            return RedirectToAction(nameof(Index));
        }

        public sealed class DashboardWidgetConfigurationData
        {
            public List<int> SelectedAccountIds { get; set; } = new();
            public Dictionary<string, string> InnerItemSizes { get; set; } = new(StringComparer.OrdinalIgnoreCase);
        }

        private static DashboardWidgetConfigurationData ReadWidgetConfiguration(string? json)
        {
            if (string.IsNullOrWhiteSpace(json)) return new DashboardWidgetConfigurationData();
            try
            {
                using var document = JsonDocument.Parse(json);
                if (document.RootElement.ValueKind == JsonValueKind.Array)
                    return new DashboardWidgetConfigurationData
                    {
                        SelectedAccountIds = JsonSerializer.Deserialize<List<int>>(json) ?? new List<int>()
                    };
                if (document.RootElement.ValueKind == JsonValueKind.Object)
                    return JsonSerializer.Deserialize<DashboardWidgetConfigurationData>(json,
                        new JsonSerializerOptions { PropertyNameCaseInsensitive = true })
                        ?? new DashboardWidgetConfigurationData();
            }
            catch (JsonException) { }
            return new DashboardWidgetConfigurationData();
        }

        private static List<DashboardWidgetInnerItemOption> GetInnerItemOptions(string widgetKey)
            => widgetKey switch
            {
                "bank-financing-summary" => new()
                {
                    new("active", "قراردادهای فعال"),
                    new("principal", "مانده اصل بدهی"),
                    new("overdue", "اقساط معوق")
                },
                "cheques-summary" => new()
                {
                    new("pending-received", "چک دریافتنی در جریان"),
                    new("pending-issued", "چک پرداختنی در جریان"),
                    new("due-received", "چک دریافتنی برای پیگیری"),
                    new("due-issued", "چک پرداختنی برای پیگیری")
                },
                "projects-summary" => new()
                {
                    new("active", "پروژه‌های در حال اجرا"),
                    new("on-hold", "پروژه‌های متوقف"),
                    new("completed", "پروژه‌های تکمیل‌شده"),
                    new("delayed", "مرحله‌های عقب‌افتاده")
                },
                "finance-summary" => new()
                {
                    new("cash-bank", "موجودی نقد و بانک"),
                    new("receivables", "مطالبات"),
                    new("payables", "بدهی‌ها"),
                    new("sales-purchases", "فروش منهای خرید")
                },
                "invoices-summary" => new()
                {
                    new("sales", "فروش سال مالی"),
                    new("purchases", "خرید سال مالی"),
                    new("open-sales", "فاکتور فروش باز"),
                    new("open-purchases", "فاکتور خرید باز")
                },
                _ => new()
            };

        private int? GetCurrentTenantId()
            => int.TryParse(User.FindFirst("TenantId")?.Value, out var tenantId) ? tenantId : null;

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> SetAccountBalanceVisibility(int accountId, bool visible)
        {
            var tenantId = GetCurrentTenantId();
            var userId = _userManager.GetUserId(User);
            if (tenantId == null || string.IsNullOrEmpty(userId) || !await HasAsync("Report.Ledger")) return Forbid();
            var configJson = await _context.TenantDashboardWidgets.AsNoTracking().Where(x => x.TenantId == tenantId.Value && x.WidgetDefinition.Key == "account-balances" && x.IsEnabled).Select(x => x.ConfigurationJson).FirstOrDefaultAsync();
            var ids = ReadWidgetConfiguration(configJson).SelectedAccountIds;
            if (!ids.Contains(accountId)) return NotFound();
            var account = await _context.Accounts.AsNoTracking().Where(a => a.TenantId == tenantId.Value && a.IsActive && a.Id == accountId).Select(a => new { a.AccountType }).FirstOrDefaultAsync();
            if (account == null) return NotFound();
            var user = await _userManager.FindByIdAsync(userId);
            if (user == null) return Challenge();
            var claimType = $"DashboardAccountBalance:{tenantId.Value}:{accountId}";
            var oldClaims = (await _userManager.GetClaimsAsync(user)).Where(c => c.Type == claimType).ToList();
            if (visible && !oldClaims.Any(c => c.Value == "visible"))
            {
                var result = await _userManager.AddClaimAsync(user, new Claim(claimType, "visible"));
                if (!result.Succeeded) return StatusCode(500, new { success = false });
            }
            else if (!visible && oldClaims.Count > 0)
            {
                var result = await _userManager.RemoveClaimsAsync(user, oldClaims);
                if (!result.Succeeded) return StatusCode(500, new { success = false });
            }
            decimal balance = 0m;
            if (visible)
            {
                var today = _timeProvider.Today();
                var fiscalStart = await _context.FiscalYears.Where(x => x.TenantId == tenantId.Value && x.StartDate <= today && x.EndDate >= today).Select(x => (DateOnly?)x.StartDate).FirstOrDefaultAsync() ?? PersianDate.StartOfYear(today);
                balance = await _context.TransactionLines.AsNoTracking().Where(l => l.TenantId == tenantId.Value && l.AccountId == accountId && l.Transaction.TenantId == tenantId.Value && l.Transaction.IsPosted && l.Transaction.Date <= today &&
                    ((account.AccountType != AccountType.Income && account.AccountType != AccountType.Expense) || l.Transaction.Date >= fiscalStart))
                    .SumAsync(l => (decimal?)(l.Debit - l.Credit)) ?? 0m;
            }
            var isDebitNature = account.AccountType is AccountType.Bank or AccountType.Cash or AccountType.Receivable or AccountType.Expense or AccountType.Contra;
            var isHealthy = balance == 0m || (isDebitNature ? balance > 0m : balance < 0m);
            return Json(new { success = true, visible, balance = visible ? Math.Abs(balance) : 0m, isHealthy });
        }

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
