using MyFirstCoreApp.Domain.Entities.Banking;

namespace MyFirstCoreApp.Application.Banking;

public interface IBankAccountTransferService
{
    Task<int> GetNextNumberAsync(int tenantId);
    Task<BankAccountTransfer> CreateAsync(BankAccountTransfer transfer);
    Task UpdateAsync(BankAccountTransfer transfer);
    Task PostAsync(int id, int tenantId);
    Task UnpostAsync(int id, int tenantId);
    Task DeleteAsync(int id, int tenantId);
}
