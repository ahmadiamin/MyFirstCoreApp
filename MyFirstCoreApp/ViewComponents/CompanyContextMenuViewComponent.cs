using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
using MyFirstCoreApp.Application.Common.Interfaces;
using MyFirstCoreApp.Application.Common.Utilities;
using MyFirstCoreApp.Application.Interfaces;
using MyFirstCoreApp.Infrastructure.Persistence;

namespace MyFirstCoreApp.ViewComponents;

public sealed class CompanyContextMenuViewComponent : ViewComponent
{
    private readonly ApplicationDbContext _context;
    private readonly ICurrentTenant _currentTenant;
    private readonly ITenantService _tenantService;
    private readonly TimeProvider _timeProvider;
    private readonly IAuthorizationService _authorizationService;

    public CompanyContextMenuViewComponent(
        ApplicationDbContext context,
        ICurrentTenant currentTenant,
        ITenantService tenantService,
        TimeProvider timeProvider,
        IAuthorizationService authorizationService)
    {
        _context = context;
        _currentTenant = currentTenant;
        _tenantService = tenantService;
        _timeProvider = timeProvider;
        _authorizationService = authorizationService;
    }

    public async Task<IViewComponentResult> InvokeAsync()
    {
        var user = ViewContext.HttpContext.User;
        if (user.Identity?.IsAuthenticated != true || !_currentTenant.TenantId.HasValue)
            return Content(string.Empty);

        var tenantId = _currentTenant.TenantId.Value;
        var userId = user.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value;
        if (string.IsNullOrWhiteSpace(userId))
            return Content(string.Empty);

        var tenant = await _tenantService.GetByIdAsync(tenantId);
        if (tenant == null)
            return Content(string.Empty);

        var today = _timeProvider.Today();
        var fiscalYear = await _context.FiscalYears.AsNoTracking()
            .Where(x => x.TenantId == tenantId && x.StartDate <= today && x.EndDate >= today)
            .Select(x => new { x.Name, x.StartDate, x.EndDate })
            .FirstOrDefaultAsync();

        var isOwner = user.IsInRole("SuperAdmin") ||
            await _tenantService.IsUserOwnerAsync(tenantId, userId);
        var canViewFiscalYears =
            (await _authorizationService.AuthorizeAsync(user, "FiscalYear.View")).Succeeded;

        var model = new CompanyContextMenuViewModel
        {
            TenantId = tenantId,
            TenantName = tenant.Name,
            UserRoleText = isOwner ? "مالک شرکت" : "عضو شرکت",
            IsOwner = isOwner,
            CanViewFiscalYears = canViewFiscalYears,
            TodayText = PersianDate.Format(today),
            FiscalYearName = fiscalYear?.Name,
            FiscalYearRange = fiscalYear == null
                ? null
                : $"{PersianDate.Format(fiscalYear.StartDate)} تا {PersianDate.Format(fiscalYear.EndDate)}"
        };

        return View(model);
    }

    public sealed class CompanyContextMenuViewModel
    {
        public int TenantId { get; init; }
        public string TenantName { get; init; } = string.Empty;
        public string UserRoleText { get; init; } = string.Empty;
        public bool IsOwner { get; init; }
        public bool CanViewFiscalYears { get; init; }
        public string TodayText { get; init; } = string.Empty;
        public string? FiscalYearName { get; init; }
        public string? FiscalYearRange { get; init; }
    }
}
