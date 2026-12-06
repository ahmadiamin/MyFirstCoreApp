using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using MyFirstCoreApp.Application.Banking;
using MyFirstCoreApp.Application.Common.Interfaces;
using MyFirstCoreApp.Application.Common.Utilities;
using MyFirstCoreApp.Application.Interfaces;
using MyFirstCoreApp.Areas.Banking.ViewModels.BankFinancing;
using MyFirstCoreApp.Domain.Enums;
using MyFirstCoreApp.Infrastructure.Persistence;

namespace MyFirstCoreApp.Areas.Banking.Controllers;

[Area("Banking")]
[Authorize]
public sealed class BankFinancingsController : Controller
{
    private readonly ApplicationDbContext _context;
    private readonly ICurrentTenant _tenant;
    private readonly IBankFinancingService _service;
    private readonly TimeProvider _time;

    public BankFinancingsController(
        ApplicationDbContext context, ICurrentTenant tenant,
        IBankFinancingService service, TimeProvider time)
    {
        _context = context;
        _tenant = tenant;
        _service = service;
        _time = time;
    }

    [Authorize(Policy = "BankFinancing.View")]
    public async Task<IActionResult> Index()
    {
        var tenantId = _tenant.TenantId;
        if (!tenantId.HasValue) return Forbid();

        var entities = await _context.BankFinancings.AsNoTracking()
            .Where(x => x.TenantId == tenantId.Value)
            .Include(x => x.Installments)
                .ThenInclude(x => x.PaymentAllocations)
                    .ThenInclude(x => x.BankFinancingPayment)
            .OrderByDescending(x => x.ContractDate)
            .ToListAsync();

        var model = new BankFinancingIndexViewModel
        {
            Items = entities.Select(x =>
            {
                var settled = x.Installments.SelectMany(i => i.PaymentAllocations)
                    .Where(a => a.BankFinancingPayment.Status == BankFinancingPaymentStatus.Settled)
                    .Sum(a => a.PrincipalAmount);
                return new BankFinancingListItem
                {
                    Id = x.Id,
                    Title = x.Title,
                    ContractNumber = x.ContractNumber,
                    ContractDate = x.ContractDate,
                    OriginalPrincipalAmount = x.OriginalPrincipalAmount,
                    SettledAmount = settled,
                    RemainingPrincipal = Math.Max(0, x.OriginalPrincipalAmount - settled),
                    InstallmentCount = x.Installments.Count,
                    IsClosed = x.IsClosed
                };
            }).ToList()
        };
        return View(model);
    }

    [Authorize(Policy = "BankFinancing.Create")]
    public async Task<IActionResult> Create()
    {
        var today = DateOnly.FromDateTime(_time.GetLocalNow().DateTime);
        var model = new BankFinancingCreateViewModel
        {
            ContractDate = PersianDate.Format(today, persianDigits: true),
            DisbursementDate = PersianDate.Format(today, persianDigits: true)
        };
        await LoadCreateOptionsAsync(model);
        return View(model);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Policy = "BankFinancing.Create")]
    public async Task<IActionResult> Create(BankFinancingCreateViewModel model)
    {
        var tenantId = _tenant.TenantId;
        if (!tenantId.HasValue) return Forbid();

        var contractDateValid = PersianDate.TryParse(model.ContractDate, out var contractDate);
        var disbursementDateValid = PersianDate.TryParse(model.DisbursementDate, out var disbursementDate);
        if (!contractDateValid)
            ModelState.AddModelError(nameof(model.ContractDate), "تاریخ قرارداد معتبر نیست.");
        if (!disbursementDateValid)
            ModelState.AddModelError(nameof(model.DisbursementDate), "تاریخ دریافت وجه معتبر نیست.");

        if (!ModelState.IsValid)
        {
            await LoadCreateOptionsAsync(model);
            return View(model);
        }

        try
        {
            var entity = await _service.CreateAsync(new CreateBankFinancingRequest
            {
                Title = model.Title,
                ContractNumber = model.ContractNumber,
                BankContactId = model.BankContactId,
                ContractDate = contractDate,
                DisbursementDate = disbursementDate,
                OriginalPrincipalAmount = model.OriginalPrincipalAmount,
                DisbursementAccountId = model.DisbursementAccountId,
                LiabilityAccountId = model.LiabilityAccountId,
                InterestExpenseAccountId = model.InterestExpenseAccountId,
                LateFeeExpenseAccountId = model.LateFeeExpenseAccountId,
                Description = model.Description
            }, tenantId.Value);
            TempData["Success"] = "تسهیلات بانکی ثبت شد.";
            return RedirectToAction(nameof(Details), new { id = entity.Id });
        }
        catch (InvalidOperationException ex)
        {
            ModelState.AddModelError("", ex.Message);
            await LoadCreateOptionsAsync(model);
            return View(model);
        }
    }

    [Authorize(Policy = "BankFinancing.View")]
    public async Task<IActionResult> Details(int id)
    {
        var tenantId = _tenant.TenantId;
        if (!tenantId.HasValue) return Forbid();

        var entity = await _context.BankFinancings
            .Include(x => x.BankContact)
            .Include(x => x.DisbursementAccount)
            .Include(x => x.LiabilityAccount)
            .Include(x => x.Installments)
                .ThenInclude(x => x.PaymentAllocations)
                    .ThenInclude(x => x.BankFinancingPayment)
            .FirstOrDefaultAsync(x => x.Id == id && x.TenantId == tenantId.Value);
        if (entity == null) return NotFound();

        var paymentSetting = await _context.TenantPaymentSettings
            .FirstOrDefaultAsync(x => x.TenantId == tenantId.Value);
        if (paymentSetting is null)
        {
            paymentSetting = new MyFirstCoreApp.Domain.Entities.Tenancy.TenantPaymentSetting { TenantId = tenantId.Value };
            _context.TenantPaymentSettings.Add(paymentSetting);
            await _context.SaveChangesAsync();
        }
        ViewBag.DefaultPaymentMethod = paymentSetting.DefaultOutgoingPaymentMethod == PaymentMethod.Cheque
            ? PaymentMethod.BankTransfer
            : paymentSetting.DefaultOutgoingPaymentMethod;

        var model = new BankFinancingDetailsViewModel
        {
            Entity = entity,
            Today = DateOnly.FromDateTime(_time.GetLocalNow().DateTime),
            Installments = entity.Installments.OrderBy(x => x.InstallmentNumber).Select(i =>
            {
                var allocations = i.PaymentAllocations;
                var settled = allocations.Where(a => a.BankFinancingPayment.Status == BankFinancingPaymentStatus.Settled).Sum(a => a.Amount);
                var pending = allocations.Where(a => a.BankFinancingPayment.Status == BankFinancingPaymentStatus.Pending).Sum(a => a.Amount);
                return new BankFinancingInstallmentRow
                {
                    Id = i.Id,
                    Number = i.InstallmentNumber,
                    DueDate = i.DueDate,
                    Amount = i.Amount,
                    PrincipalAmount = i.PrincipalAmount,
                    InterestAmount = i.InterestAmount,
                    LateFeeAmount = i.LateFeeAmount,
                    SettledAmount = settled,
                    PendingAmount = pending,
                    RemainingAmount = Math.Max(0, i.Amount + i.LateFeeAmount - settled - pending),
                    RemainingPrincipalAmount = Math.Max(0, (i.Amount - (i.InterestAmount ?? 0m)) -
                        allocations.Where(a => a.BankFinancingPayment.Status == BankFinancingPaymentStatus.Settled ||
                            a.BankFinancingPayment.Status == BankFinancingPaymentStatus.Pending).Sum(a => a.PrincipalAmount)),
                    RemainingInterestAmount = Math.Max(0, (i.InterestAmount ?? 0m) -
                        allocations.Where(a => a.BankFinancingPayment.Status == BankFinancingPaymentStatus.Settled ||
                            a.BankFinancingPayment.Status == BankFinancingPaymentStatus.Pending).Sum(a => a.InterestAmount)),
                    RemainingLateFeeAmount = Math.Max(0, i.LateFeeAmount -
                        allocations.Where(a => a.BankFinancingPayment.Status == BankFinancingPaymentStatus.Settled ||
                            a.BankFinancingPayment.Status == BankFinancingPaymentStatus.Pending).Sum(a => a.LateFeeAmount)),
                    Notes = i.Notes,
                    CanModify = !allocations.Any(a => a.BankFinancingPayment.Status != BankFinancingPaymentStatus.Cancelled) && !entity.IsClosed
                };
            }).ToList(),
            BankAccountOptions = await GetBankAccountOptionsAsync(tenantId.Value),
            ChequeOptions = await GetChequeOptionsAsync(tenantId.Value),
            ExpenseAccountOptions = await GetExpenseAccountOptionsAsync(tenantId.Value),
            Payments = (await _context.BankFinancingPayments.AsNoTracking()
                .Where(p => p.BankFinancingId == id && p.TenantId == tenantId.Value &&
                    p.Status != BankFinancingPaymentStatus.Cancelled)
                .Include(p => p.Cheque)
                .Include(p => p.Allocations).ThenInclude(a => a.Installment)
                .OrderByDescending(p => p.Date).ThenByDescending(p => p.Id)
                .ToListAsync())
                .Select(p => new BankFinancingPaymentRow
                {
                    Id = p.Id,
                    Date = p.Date,
                    Amount = p.Amount,
                    BankFee = p.BankFee,
                    Method = p.PaymentMethod switch
                    {
                        PaymentMethod.Cheque => "چک",
                        PaymentMethod.BankTransfer => "انتقال بانکی",
                        PaymentMethod.Cash => "نقد",
                        PaymentMethod.Card => "کارت",
                        PaymentMethod.Pos => "کارتخوان",
                        PaymentMethod.Internet => "اینترنتی",
                        _ => "سایر"
                    },
                    Status = p.Status == BankFinancingPaymentStatus.Pending ? "در انتظار پاس چک"
                           : p.Status == BankFinancingPaymentStatus.Settled ? "تسویه‌شده" : "لغوشده",
                    ChequeNumber = p.Cheque != null ? p.Cheque.ChequeNumber : null,
                    InstallmentNumber = string.Join("، ", p.Allocations.Select(a => a.Installment.InstallmentNumber)
                        .Distinct().OrderBy(n => n).Select(n => $"قسط {n}")),
                    CanDelete = p.Status == BankFinancingPaymentStatus.Pending ||
                        (p.Status == BankFinancingPaymentStatus.Settled && !p.ChequeId.HasValue)
                }).ToList()
        };
        return View(model);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Policy = "BankFinancing.Edit")]
    public async Task<IActionResult> UpdateExpenseAccounts(int financingId, int? interestExpenseAccountId, int? lateFeeExpenseAccountId)
    {
        var tenantId = _tenant.TenantId;
        if (!tenantId.HasValue) return Forbid();
        try
        {
            await _service.UpdateExpenseAccountsAsync(financingId, new UpdateBankFinancingExpenseAccountsRequest
            {
                InterestExpenseAccountId = interestExpenseAccountId,
                LateFeeExpenseAccountId = lateFeeExpenseAccountId
            }, tenantId.Value);
            TempData["Success"] = "حساب‌های هزینه تسهیلات ذخیره شد. اقساط ثبت‌شده تغییری نکردند.";
        }
        catch (InvalidOperationException ex) { TempData["Error"] = ex.Message; }
        return RedirectToAction(nameof(Details), new { id = financingId });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Policy = "BankFinancing.Edit")]
    public async Task<IActionResult> AddInstallment(BankFinancingInstallmentFormViewModel model)
    {
        var tenantId = _tenant.TenantId;
        if (!tenantId.HasValue) return Forbid();
        if (!PersianDate.TryParse(model.DueDate, out var dueDate))
        {
            TempData["Error"] = "تاریخ سررسید معتبر نیست. لطفاً تاریخ را به‌صورت شمسی وارد کنید.";
            return RedirectToAction(nameof(Details), new { id = model.FinancingId });
        }
        try
        {
            await _service.AddInstallmentAsync(model.FinancingId, new AddBankFinancingInstallmentRequest
            {
                InstallmentNumber = model.InstallmentNumber,
                DueDate = dueDate,
                Amount = model.Amount,
                PrincipalAmount = model.PrincipalAmount,
                InterestAmount = model.InterestAmount,
                LateFeeAmount = model.LateFeeAmount,
                Notes = model.Notes
            }, tenantId.Value);
            TempData["Success"] = "قسط ثبت شد.";
        }
        catch (InvalidOperationException ex) { TempData["Error"] = ex.Message; }
        return RedirectToAction(nameof(Details), new { id = model.FinancingId });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Policy = "BankFinancing.Edit")]
    public async Task<IActionResult> GenerateInstallments(BankFinancingGenerateInstallmentsViewModel model)
    {
        var tenantId = _tenant.TenantId;
        if (!tenantId.HasValue) return Forbid();

        if (!ModelState.IsValid)
        {
            TempData["Error"] = "تعداد اقساط یا فاصله ماهانه معتبر نیست.";
            return RedirectToAction(nameof(Details), new { id = model.FinancingId });
        }

        try
        {
            var count = await _service.GenerateInstallmentsAsync(
                model.FinancingId, model.SourceInstallmentId, model.Count, model.IntervalMonths, tenantId.Value);
            TempData["Success"] = $"{count} قسط جدید با موفقیت ایجاد شد.";
        }
        catch (InvalidOperationException ex) { TempData["Error"] = ex.Message; }
        catch (ArgumentOutOfRangeException)
        {
            TempData["Error"] = "تاریخ تولیدشده خارج از محدوده تاریخ شمسی قابل پشتیبانی است.";
        }

        return RedirectToAction(nameof(Details), new { id = model.FinancingId });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Policy = "BankFinancing.Edit")]
    public async Task<IActionResult> UpdateInstallment(BankFinancingInstallmentFormViewModel model)
    {
        var tenantId = _tenant.TenantId;
        if (!tenantId.HasValue) return Forbid();
        if (!PersianDate.TryParse(model.DueDate, out var dueDate))
        {
            TempData["Error"] = "تاریخ سررسید معتبر نیست. لطفاً تاریخ را به‌صورت شمسی وارد کنید.";
            return RedirectToAction(nameof(Details), new { id = model.FinancingId });
        }
        try
        {
            await _service.UpdateInstallmentAsync(model.FinancingId, model.InstallmentId, new AddBankFinancingInstallmentRequest
            {
                InstallmentNumber = model.InstallmentNumber,
                DueDate = dueDate,
                Amount = model.Amount,
                PrincipalAmount = model.PrincipalAmount,
                InterestAmount = model.InterestAmount,
                LateFeeAmount = model.LateFeeAmount,
                Notes = model.Notes
            }, tenantId.Value);
            TempData["Success"] = "اطلاعات قسط ویرایش شد.";
        }
        catch (InvalidOperationException ex) { TempData["Error"] = ex.Message; }
        return RedirectToAction(nameof(Details), new { id = model.FinancingId });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Policy = "BankFinancing.Edit")]
    public async Task<IActionResult> DeleteInstallment(int financingId, int installmentId)
    {
        var tenantId = _tenant.TenantId;
        if (!tenantId.HasValue) return Forbid();
        try
        {
            await _service.DeleteInstallmentAsync(financingId, installmentId, tenantId.Value);
            TempData["Success"] = "قسط حذف شد.";
        }
        catch (InvalidOperationException ex) { TempData["Error"] = ex.Message; }
        return RedirectToAction(nameof(Details), new { id = financingId });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Policy = "BankFinancing.Edit")]
    public async Task<IActionResult> DeleteAllInstallments(int financingId)
    {
        var tenantId = _tenant.TenantId;
        if (!tenantId.HasValue) return Forbid();
        try
        {
            var deletedCount = await _service.DeleteAllInstallmentsAsync(financingId, tenantId.Value);
            TempData["Success"] = deletedCount > 0
                ? $"{deletedCount} قسط با موفقیت حذف شد."
                : "قسطی برای حذف وجود نداشت.";
        }
        catch (InvalidOperationException ex) { TempData["Error"] = ex.Message; }
        return RedirectToAction(nameof(Details), new { id = financingId });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Policy = "BankFinancing.Edit")]
    public async Task<IActionResult> DeleteFinancing(int id)
    {
        var tenantId = _tenant.TenantId;
        if (!tenantId.HasValue) return Forbid();
        try
        {
            await _service.DeleteFinancingAsync(id, tenantId.Value);
            TempData["Success"] = "تسهیلات حذف شد.";
            return RedirectToAction(nameof(Index));
        }
        catch (InvalidOperationException ex)
        {
            TempData["Error"] = ex.Message;
            return RedirectToAction(nameof(Details), new { id });
        }
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Policy = "BankFinancing.Pay")]
    public async Task<IActionResult> RegisterPayment(BankFinancingPaymentFormViewModel model)
    {
        var tenantId = _tenant.TenantId;
        if (!tenantId.HasValue) return Forbid();
        if (!PersianDate.TryParse(model.Date, out var paymentDate))
        {
            TempData["Error"] = "تاریخ پرداخت معتبر نیست. لطفاً تاریخ را به‌صورت شمسی وارد کنید.";
            return RedirectToAction(nameof(Details), new { id = model.FinancingId });
        }
        try
        {
            await _service.RegisterPaymentAsync(model.FinancingId, new RegisterBankFinancingPaymentRequest
            {
                Date = paymentDate,
                Amount = model.Amount,
                BankFee = model.BankFee,
                PaymentMethod = model.PaymentMethod,
                BankAccountId = model.BankAccountId,
                ChequeId = model.ChequeId,
                Reference = model.Reference,
                Description = model.Description,
                Allocations = (model.Allocations ?? new List<BankFinancingPaymentAllocationFormViewModel>())
                    .Where(x => x.InstallmentId > 0 && x.Amount > 0)
                    .Select(x => new BankFinancingPaymentAllocationRequest
                    {
                        InstallmentId = x.InstallmentId,
                        Amount = x.Amount,
                        PrincipalAmount = x.PrincipalAmount,
                        InterestAmount = x.InterestAmount,
                        LateFeeAmount = x.LateFeeAmount
                    }).ToList()
            }, tenantId.Value);
            TempData["Success"] = model.PaymentMethod == PaymentMethod.Cheque
                ? "پرداخت چکی ثبت شد و تا زمان پاس‌شدن چک در انتظار باقی می‌ماند."
                : "پرداخت قسط ثبت و در حسابداری منظور شد.";
        }
        catch (InvalidOperationException ex) { TempData["Error"] = ex.Message; }
        return RedirectToAction(nameof(Details), new { id = model.FinancingId });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Policy = "BankFinancing.Pay")]
    public async Task<IActionResult> DeletePayment(int id, int financingId)
    {
        var tenantId = _tenant.TenantId;
        if (!tenantId.HasValue) return Forbid();
        try
        {
            await _service.DeletePaymentAsync(financingId, id, tenantId.Value);
            TempData["Success"] = "پرداخت حذف شد و اثر آن از مانده قسط و حسابداری برگشت داده شد.";
        }
        catch (InvalidOperationException ex) { TempData["Error"] = ex.Message; }
        return RedirectToAction(nameof(Details), new { id = financingId });
    }

    private async Task LoadCreateOptionsAsync(BankFinancingCreateViewModel model)
    {
        var tenantId = _tenant.TenantId;
        if (!tenantId.HasValue) return;
        model.BankOptions = await _context.Contacts.AsNoTracking()
            .Where(x => x.TenantId == tenantId.Value && x.IsActive)
            .OrderBy(x => x.Name).Select(x => new SelectListItem(x.Name, x.Id.ToString())).ToListAsync();
        model.BankAccountOptions = await _context.Accounts.AsNoTracking()
            .Where(x => x.TenantId == tenantId.Value && x.IsActive &&
                (x.AccountType == AccountType.Bank || x.AccountType == AccountType.Cash))
            .OrderBy(x => x.Name).Select(x => new SelectListItem(x.Name, x.Id.ToString())).ToListAsync();
        model.LiabilityAccountOptions = await _context.Accounts.AsNoTracking()
            .Where(x => x.TenantId == tenantId.Value && x.IsActive && x.AccountType == AccountType.Payable)
            .OrderBy(x => x.Name).Select(x => new SelectListItem(x.Name, x.Id.ToString())).ToListAsync();
        model.ExpenseAccountOptions = await _context.Accounts.AsNoTracking()
            .Where(x => x.TenantId == tenantId.Value && x.IsActive && x.AccountType == AccountType.Expense)
            .OrderBy(x => x.Name).Select(x => new SelectListItem(x.Name, x.Id.ToString())).ToListAsync();
    }

    private Task<List<SelectListItem>> GetExpenseAccountOptionsAsync(int tenantId)
        => _context.Accounts.AsNoTracking()
            .Where(x => x.TenantId == tenantId && x.IsActive && x.AccountType == AccountType.Expense)
            .OrderBy(x => x.Name).Select(x => new SelectListItem(x.Name, x.Id.ToString())).ToListAsync();

    private Task<List<SelectListItem>> GetBankAccountOptionsAsync(int tenantId)
        => _context.Accounts.AsNoTracking()
            .Where(x => x.TenantId == tenantId && x.IsActive &&
                (x.AccountType == AccountType.Bank || x.AccountType == AccountType.Cash))
            .OrderBy(x => x.Name).Select(x => new SelectListItem(x.Name, x.Id.ToString())).ToListAsync();

    private async Task<List<SelectListItem>> GetChequeOptionsAsync(int tenantId)
    {
        var cheques = await _context.Cheques.AsNoTracking()
            .Where(x => x.TenantId == tenantId && x.Direction == ChequeDirection.Issued &&
                (x.Status == ChequeStatus.InProgress || x.Status == ChequeStatus.RePresented))
            .OrderBy(x => x.DueDate)
            .Select(x => new { x.Id, x.ChequeNumber, x.Amount, x.DueDate })
            .ToListAsync();

        return cheques.Select(x => new SelectListItem(
            $"{x.ChequeNumber} - {x.Amount:N0} - {x.DueDate:yyyy-MM-dd}", x.Id.ToString())).ToList();
    }
}
