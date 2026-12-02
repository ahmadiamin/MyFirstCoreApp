using MyFirstCoreApp.Application.Banking;
using MyFirstCoreApp.Domain.Entities.Banking;

namespace MyFirstCoreApp.Application.Interfaces;

public interface IBankFinancingService
{
    Task<BankFinancing> CreateAsync(CreateBankFinancingRequest request, int tenantId);
    Task UpdateExpenseAccountsAsync(int financingId, UpdateBankFinancingExpenseAccountsRequest request, int tenantId);
    Task<BankFinancingInstallment> AddInstallmentAsync(int financingId, AddBankFinancingInstallmentRequest request, int tenantId);
    Task<int> GenerateInstallmentsAsync(int financingId, int sourceInstallmentId, int count, int intervalMonths, int tenantId);
    Task UpdateInstallmentAsync(int financingId, int installmentId, AddBankFinancingInstallmentRequest request, int tenantId);
    Task DeleteInstallmentAsync(int financingId, int installmentId, int tenantId);
    Task<int> DeleteAllInstallmentsAsync(int financingId, int tenantId);
    Task DeleteFinancingAsync(int financingId, int tenantId);
    Task<BankFinancingPayment> RegisterPaymentAsync(int financingId, RegisterBankFinancingPaymentRequest request, int tenantId);
    Task DeletePaymentAsync(int financingId, int paymentId, int tenantId);
    Task HandleChequeSettledAsync(int chequeId, DateOnly settledDate, int tenantId);
    Task HandleChequeSettlementRevertedAsync(int chequeId, int tenantId);
}
