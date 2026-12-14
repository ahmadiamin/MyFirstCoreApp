using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using MyFirstCoreApp.Application.Common.Interfaces;
using MyFirstCoreApp.Areas.Accounting.ViewModels.Account;
using MyFirstCoreApp.Domain.Entities.Accounting;
using MyFirstCoreApp.Domain.Enums;
using MyFirstCoreApp.Infrastructure.Persistence;
using MyFirstCoreApp.Infrastructure.Services;

namespace MyFirstCoreApp.Areas.Accounting.Controllers;

[Area("Accounting")]
[Authorize]
public sealed class SystemAccountMappingsController : Controller
{
    private static readonly SystemAccountKey[] Keys = Enum.GetValues<SystemAccountKey>();
    private readonly ApplicationDbContext _context;
    private readonly ICurrentTenant _currentTenant;

    public SystemAccountMappingsController(ApplicationDbContext context, ICurrentTenant currentTenant)
    {
        _context = context;
        _currentTenant = currentTenant;
    }

    [HttpGet]
    [Authorize(Policy = "Account.Edit")]
    public async Task<IActionResult> Edit()
    {
        var tenantId = _currentTenant.TenantId;
        if (!tenantId.HasValue) return Forbid();

        var mappings = await _context.SystemAccountMappings
            .Where(x => x.TenantId == tenantId.Value)
            .ToDictionaryAsync(x => x.Key, x => x.AccountId);

        return View(await BuildModelAsync(tenantId.Value, mappings));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Policy = "Account.Edit")]
    public async Task<IActionResult> Edit(SystemAccountMappingsViewModel model)
    {
        var tenantId = _currentTenant.TenantId;
        if (!tenantId.HasValue) return Forbid();

        model.Rows ??= new();
        if (model.Rows.Select(x => x.Key).Distinct().Count() != Keys.Length ||
            model.Rows.Count != Keys.Length ||
            model.Rows.Any(x => !Enum.IsDefined(typeof(SystemAccountKey), x.Key)))
            ModelState.AddModelError(string.Empty, "فهرست نقش‌های حساب سیستمی معتبر نیست.");

        var selectedIds = model.Rows.Where(x => x.AccountId.HasValue).Select(x => x.AccountId!.Value).Distinct().ToList();

        var validIds = await _context.Accounts
            .Where(x => x.TenantId == tenantId.Value && x.IsActive && x.IsPostingAllowed &&
                        selectedIds.Contains(x.Id))
            .Select(x => x.Id)
            .ToListAsync();

        if (validIds.Count != selectedIds.Count)
            ModelState.AddModelError(string.Empty, "همه حساب‌های انتخاب‌شده باید متعلق به همین شرکت، فعال و قابل ثبت سند باشند.");

        if (!ModelState.IsValid)
        {
            var postedMappings = model.Rows
                .Where(x => x.AccountId.HasValue && Enum.IsDefined(typeof(SystemAccountKey), x.Key))
                .GroupBy(x => (SystemAccountKey)x.Key)
                .Where(x => x.Count() == 1)
                .ToDictionary(x => x.Key, x => x.Single().AccountId!.Value);
            return View(await BuildModelAsync(tenantId.Value, postedMappings));
        }

        var existing = await _context.SystemAccountMappings
            .Where(x => x.TenantId == tenantId.Value)
            .ToDictionaryAsync(x => x.Key);

        foreach (var row in model.Rows)
        {
            var key = (SystemAccountKey)row.Key;
            if (existing.TryGetValue(key, out var mapping))
            {
                if (row.AccountId.HasValue)
                    mapping.AccountId = row.AccountId.Value;
                else
                    _context.SystemAccountMappings.Remove(mapping);
            }
            else if (row.AccountId.HasValue)
            {
                _context.SystemAccountMappings.Add(new SystemAccountMapping
                {
                    TenantId = tenantId.Value,
                    Key = key,
                    AccountId = row.AccountId.Value
                });
            }
        }

        await _context.SaveChangesAsync();
        TempData["Success"] = "نگاشت حساب‌های سیستمی ذخیره شد.";
        return RedirectToAction(nameof(Edit));
    }

    private async Task<SystemAccountMappingsViewModel> BuildModelAsync(
        int tenantId, IReadOnlyDictionary<SystemAccountKey, int> mappings)
    {
        var mappedAccountIds = mappings.Values.ToHashSet();
        var accounts = await _context.Accounts.AsNoTracking()
            .Where(x => x.TenantId == tenantId &&
                        ((x.IsActive && x.IsPostingAllowed) || mappedAccountIds.Contains(x.Id)))
            .OrderBy(x => x.Code).ThenBy(x => x.Name)
            .Select(x => new SystemAccountOptionViewModel
            {
                Id = x.Id,
                Label = (x.Code == null ? "" : x.Code + " - ") + x.Name +
                    (!x.IsActive ? " (غیرفعال)" : !x.IsPostingAllowed ? " (غیرقابل ثبت سند)" : "")
            })
            .ToListAsync();

        return new SystemAccountMappingsViewModel
        {
            Accounts = accounts,
            Rows = Keys.Select(key => new SystemAccountMappingRowViewModel
            {
                Key = (int)key,
                Name = SystemAccountService.GetDisplayName(key),
                AccountId = mappings.TryGetValue(key, out var id) ? id : null
            }).ToList()
        };
    }
}
