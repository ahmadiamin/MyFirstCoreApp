using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using MyFirstCoreApp.Application.Common.Interfaces;
using MyFirstCoreApp.Application.Common.Utilities;
using MyFirstCoreApp.Areas.Banking.ViewModels.BankFinancing;
using MyFirstCoreApp.Domain.Enums;
using MyFirstCoreApp.Infrastructure.Persistence;

namespace MyFirstCoreApp.Areas.Banking.Controllers;

[Area("Banking")]
[Authorize(Policy = "BankFinancing.Report.View")]
public sealed class BankFinancingReportsController : Controller
{
    private readonly ApplicationDbContext _context;
    private readonly ICurrentTenant _tenant;
    private readonly TimeProvider _time;

    public BankFinancingReportsController(ApplicationDbContext context, ICurrentTenant tenant, TimeProvider time)
    {
        _context = context;
        _tenant = tenant;
        _time = time;
    }

    public async Task<IActionResult> Index(string? fromDate = null, string? toDate = null)
    {
        if (!_tenant.TenantId.HasValue) return Forbid();
        var tenantId = _tenant.TenantId.Value;
        var today = _time.Today();
        var model = new BankFinancingReportViewModel
        {
            FromDate = fromDate,
            ToDate = toDate,
            AsOfDate = today
        };

        DateOnly? from = null, to = null;
        if (!string.IsNullOrWhiteSpace(fromDate))
        {
            if (!PersianDate.TryParse(fromDate, out var parsed))
            {
                TempData["Error"] = "تاریخ شروع معتبر نیست.";
                return View(model);
            }
            from = parsed;
        }
        if (!string.IsNullOrWhiteSpace(toDate))
        {
            if (!PersianDate.TryParse(toDate, out var parsed))
            {
                TempData["Error"] = "تاریخ پایان معتبر نیست.";
                return View(model);
            }
            to = parsed;
        }
        if (from.HasValue && to.HasValue && from.Value > to.Value)
        {
            TempData["Error"] = "تاریخ شروع نباید بعد از تاریخ پایان باشد.";
            return View(model);
        }

        var financingQuery = _context.BankFinancings.AsNoTracking()
            .Where(x => x.TenantId == tenantId);
        if (from.HasValue) financingQuery = financingQuery.Where(x => x.ContractDate >= from.Value);
        if (to.HasValue) financingQuery = financingQuery.Where(x => x.ContractDate <= to.Value);

        var financings = await financingQuery
            .Include(x => x.BankContact)
            .Include(x => x.Installments)
                .ThenInclude(x => x.PaymentAllocations)
                    .ThenInclude(x => x.BankFinancingPayment)
            .OrderByDescending(x => x.ContractDate)
            .ThenBy(x => x.Title)
            .ToListAsync();

        var financingIds = financings.Select(x => x.Id).ToList();
        var payments = await _context.BankFinancingPayments.AsNoTracking()
            .Where(x => x.TenantId == tenantId && financingIds.Contains(x.BankFinancingId))
            .Select(x => new { x.BankFinancingId, x.Amount, x.Status })
            .ToListAsync();

        foreach (var financing in financings)
        {
            var financingPayments = payments.Where(x => x.BankFinancingId == financing.Id).ToList();
            var settledAllocations = financing.Installments.SelectMany(x => x.PaymentAllocations)
                .Where(x => x.BankFinancingPayment.Status == BankFinancingPaymentStatus.Settled)
                .ToList();
            var principalRepaid = settledAllocations.Sum(x => x.PrincipalAmount);
            var settledPayments = financingPayments
                .Where(x => x.Status == BankFinancingPaymentStatus.Settled).Sum(x => x.Amount);
            var pendingPayments = financingPayments
                .Where(x => x.Status == BankFinancingPaymentStatus.Pending).Sum(x => x.Amount);

            var overdue = financing.Installments
                .Where(x => x.DueDate < today)
                .Select(x =>
                {
                    var allocations = x.PaymentAllocations;
                    var settled = allocations.Where(a => a.BankFinancingPayment.Status == BankFinancingPaymentStatus.Settled).Sum(a => a.Amount);
                    var pending = allocations.Where(a => a.BankFinancingPayment.Status == BankFinancingPaymentStatus.Pending).Sum(a => a.Amount);
                    var remaining = Math.Max(0, x.Amount + x.LateFeeAmount - settled);
                    return new
                    {
                        Installment = x,
                        Settled = settled,
                        Pending = pending,
                        Remaining = remaining
                    };
                })
                .Where(x => x.Remaining > 0)
                .ToList();

            model.Financings.Add(new BankFinancingReportRow
            {
                Id = financing.Id,
                Title = financing.Title,
                ContractNumber = financing.ContractNumber,
                BankName = financing.BankContact?.Name ?? "—",
                ContractDate = financing.ContractDate,
                OriginalPrincipal = financing.OriginalPrincipalAmount,
                PrincipalRepaid = principalRepaid,
                OutstandingPrincipal = Math.Max(0, financing.OriginalPrincipalAmount - principalRepaid),
                SettledPayments = settledPayments,
                PendingPayments = pendingPayments,
                InstallmentCount = financing.Installments.Count,
                OverdueInstallmentCount = overdue.Count,
                OverdueAmount = overdue.Sum(x => x.Remaining),
                IsClosed = financing.IsClosed
            });

            foreach (var item in overdue)
            {
                model.OverdueInstallments.Add(new BankFinancingOverdueInstallmentRow
                {
                    FinancingId = financing.Id,
                    FinancingTitle = financing.Title,
                    InstallmentId = item.Installment.Id,
                    InstallmentNumber = item.Installment.InstallmentNumber,
                    DueDate = item.Installment.DueDate,
                    Amount = item.Installment.Amount + item.Installment.LateFeeAmount,
                    SettledAmount = item.Settled,
                    PendingAmount = item.Pending,
                    RemainingAmount = item.Remaining,
                    DelayDays = today.DayNumber - item.Installment.DueDate.DayNumber
                });
            }
        }

        model.TotalOriginalPrincipal = model.Financings.Sum(x => x.OriginalPrincipal);
        model.TotalPrincipalRepaid = model.Financings.Sum(x => x.PrincipalRepaid);
        model.TotalOutstandingPrincipal = model.Financings.Sum(x => x.OutstandingPrincipal);
        model.TotalSettledPayments = model.Financings.Sum(x => x.SettledPayments);
        model.TotalPendingPayments = model.Financings.Sum(x => x.PendingPayments);
        model.ActiveFinancingCount = model.Financings.Count(x => !x.IsClosed);
        model.OverdueInstallmentCount = model.OverdueInstallments.Count;
        model.TotalOverdueAmount = model.OverdueInstallments.Sum(x => x.RemainingAmount);
        model.OverdueInstallments = model.OverdueInstallments
            .OrderByDescending(x => x.DelayDays).ThenBy(x => x.DueDate).ToList();

        return View(model);
    }
}
