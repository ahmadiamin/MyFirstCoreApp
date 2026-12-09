using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using MyFirstCoreApp.Application.Common.Interfaces;
using MyFirstCoreApp.Areas.Accounting.ViewModels.Account;
using MyFirstCoreApp.Domain.Entities.Accounting;
using MyFirstCoreApp.Infrastructure.Persistence;

namespace MyFirstCoreApp.Areas.Accounting.Controllers;

[Area("Accounting")]
[Authorize]
public class AuxiliaryDimensionsController : Controller
{
    private readonly ApplicationDbContext _context;
    private readonly ICurrentTenant _currentTenant;

    public AuxiliaryDimensionsController(ApplicationDbContext context, ICurrentTenant currentTenant)
    {
        _context = context;
        _currentTenant = currentTenant;
    }

    [HttpGet]
    [Authorize(Policy = "Account.View")]
    public async Task<IActionResult> Index()
    {
        var tenantId = _currentTenant.TenantId;
        if (!tenantId.HasValue) return Forbid();

        var items = await _context.AuxiliaryDimensions
            .Where(x => x.TenantId == tenantId.Value)
            .OrderBy(x => x.SortOrder).ThenBy(x => x.Name)
            .Select(x => new AuxiliaryDimensionListItemViewModel
            {
                Id = x.Id,
                Code = x.Code,
                Name = x.Name,
                ValuesCount = x.Values.Count(v => v.IsActive),
                IsRequired = x.IsRequired,
                IsActive = x.IsActive
            })
            .ToListAsync();

        return View(items);
    }

    [HttpGet]
    [Authorize(Policy = "Account.Edit")]
    public IActionResult Create()
    {
        return View("Edit", new AuxiliaryDimensionFormViewModel());
    }

    [HttpGet]
    [Authorize(Policy = "Account.Edit")]
    public async Task<IActionResult> Edit(int id)
    {
        var tenantId = _currentTenant.TenantId;
        if (!tenantId.HasValue) return Forbid();

        var entity = await _context.AuxiliaryDimensions
            .Include(x => x.Values)
            .SingleOrDefaultAsync(x => x.Id == id && x.TenantId == tenantId.Value);

        if (entity == null) return NotFound();

        return View(new AuxiliaryDimensionFormViewModel
        {
            Id = entity.Id,
            Code = entity.Code,
            Name = entity.Name,
            IsRequired = entity.IsRequired,
            IsActive = entity.IsActive,
            SortOrder = entity.SortOrder,
            Values = entity.Values.OrderBy(x => x.Code).Select(x => new AuxiliaryDimensionValueInputModel
            {
                Id = x.Id,
                Code = x.Code,
                Name = x.Name,
                IsActive = x.IsActive
            }).ToList()
        });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Policy = "Account.Edit")]
    public async Task<IActionResult> Edit(AuxiliaryDimensionFormViewModel model)
    {
        var tenantId = _currentTenant.TenantId;
        if (!tenantId.HasValue) return Forbid();

        model.Values ??= new List<AuxiliaryDimensionValueInputModel>();

        var normalizedCodes = model.Values
            .Where(x => !string.IsNullOrWhiteSpace(x.Code))
            .Select(x => x.Code.Trim())
            .ToList();

        if (normalizedCodes.Distinct(StringComparer.OrdinalIgnoreCase).Count() != normalizedCodes.Count)
            ModelState.AddModelError(nameof(model.Values), "کد مقادیر یک بُعد نباید تکراری باشد.");

        var duplicateDimensionCode = await _context.AuxiliaryDimensions.AnyAsync(
            x => x.TenantId == tenantId.Value && x.Id != model.Id && x.Code == model.Code.Trim());
        if (duplicateDimensionCode)
            ModelState.AddModelError(nameof(model.Code), "این کد بُعد قبلاً ثبت شده است.");

        AuxiliaryDimension? entity = null;
        if (model.Id > 0)
        {
            entity = await _context.AuxiliaryDimensions
                .Include(x => x.Values)
                .SingleOrDefaultAsync(x => x.Id == model.Id && x.TenantId == tenantId.Value);

            if (entity == null) return NotFound();

            var incomingIds = model.Values.Where(x => x.Id > 0).Select(x => x.Id).ToHashSet();
            foreach (var removed in entity.Values.Where(x => !incomingIds.Contains(x.Id)).ToList())
            {
                var isUsed = await _context.TransactionLineAuxiliaries
                    .AnyAsync(x => x.AuxiliaryDimensionValueId == removed.Id);
                if (isUsed)
                    ModelState.AddModelError(nameof(model.Values),
                        $"مقدار «{removed.Name}» در اسناد استفاده شده و قابل حذف نیست.");
            }

            var existingIds = entity.Values.Select(x => x.Id).ToHashSet();
            if (model.Values.Any(x => x.Id > 0 && !existingIds.Contains(x.Id)))
                ModelState.AddModelError(nameof(model.Values), "یکی از مقادیر ارسالی متعلق به این بُعد نیست.");
        }

        if (!ModelState.IsValid)
        {
            if (entity != null)
            {
                var currentIds = model.Values.Where(x => x.Id > 0).Select(x => x.Id).ToHashSet();
                foreach (var current in entity.Values.Where(x => !currentIds.Contains(x.Id)))
                {
                    if (await _context.TransactionLineAuxiliaries.AnyAsync(x => x.AuxiliaryDimensionValueId == current.Id))
                    {
                        model.Values.Add(new AuxiliaryDimensionValueInputModel
                        {
                            Id = current.Id,
                            Code = current.Code,
                            Name = current.Name,
                            IsActive = current.IsActive
                        });
                    }
                }
            }
            return View(model);
        }

        if (entity == null)
        {
            entity = new AuxiliaryDimension { TenantId = tenantId.Value };
            _context.AuxiliaryDimensions.Add(entity);
        }

        entity.Code = model.Code.Trim();
        entity.Name = model.Name.Trim();
        entity.IsRequired = model.IsRequired;
        entity.IsActive = model.IsActive;
        entity.SortOrder = model.SortOrder;
        entity.UpdatedAt = model.Id > 0 ? DateTime.UtcNow : null;

        var existingValues = entity.Values.ToDictionary(x => x.Id);
        var retainedIds = model.Values.Where(x => x.Id > 0).Select(x => x.Id).ToHashSet();

        foreach (var removed in entity.Values.Where(x => !retainedIds.Contains(x.Id)).ToList())
        {
            removed.IsDeleted = true;
            removed.DeletedAt = DateTime.UtcNow;
        }

        foreach (var input in model.Values)
        {
            if (input.Id > 0 && existingValues.TryGetValue(input.Id, out var value))
            {
                value.Code = input.Code.Trim();
                value.Name = input.Name.Trim();
                value.IsActive = input.IsActive;
                value.UpdatedAt = DateTime.UtcNow;
            }
            else
            {
                entity.Values.Add(new AuxiliaryDimensionValue
                {
                    TenantId = tenantId.Value,
                    Code = input.Code.Trim(),
                    Name = input.Name.Trim(),
                    IsActive = input.IsActive
                });
            }
        }

        await _context.SaveChangesAsync();

        TempData["Success"] = "بُعد تفصیلی با موفقیت ذخیره شد.";
        return RedirectToAction(nameof(Index));
    }
}
