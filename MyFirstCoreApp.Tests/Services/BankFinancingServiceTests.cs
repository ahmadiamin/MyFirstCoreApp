using Microsoft.EntityFrameworkCore;
using MyFirstCoreApp.Application.Banking;
using MyFirstCoreApp.Domain.Entities.Accounting;
using MyFirstCoreApp.Domain.Entities.Banking;
using MyFirstCoreApp.Domain.Enums;
using MyFirstCoreApp.Infrastructure.Persistence;
using MyFirstCoreApp.Infrastructure.Services;
using MyFirstCoreApp.Tests.TestSupport;
using Xunit;

namespace MyFirstCoreApp.Tests.Services;

public sealed class BankFinancingServiceTests : IDisposable
{
    private const int TenantId = 1;
    private static readonly DateOnly ContractDate = new(2026, 4, 1);
    private static readonly DateOnly PaymentDate = new(2026, 5, 1);
    private readonly TestDatabase _db = new();
    private readonly FixedTimeProvider _time = new(new DateTimeOffset(2026, 5, 1, 0, 0, 0, TimeSpan.Zero));

    public BankFinancingServiceTests()
    {
        _db.Tenant.TenantId = TenantId;
        _db.User.UserId = "bank-financing-test";
    }

    public void Dispose() => _db.Dispose();

    [Fact]
    public async Task Create_RegistersDisbursementAndCreatesBalancedLedgerDocument()
    {
        var f = await ArrangeAsync();
        var financing = await CreateFinancingAsync(f);

        await using var verify = _db.NewContext();
        var saved = await verify.BankFinancings.SingleAsync();
        var document = await verify.Transactions.Include(x => x.Lines)
            .SingleAsync(x => x.Id == saved.DisbursementTransactionId);

        Assert.Equal(financing.Id, saved.Id);
        Assert.Equal(1_000_000, saved.OriginalPrincipalAmount);
        Assert.Equal("BankFinancing", document.ReferenceType);
        Assert.True(document.IsPosted);
        Assert.Equal(1_000_000, document.Lines.Single(x => x.AccountId == f.Bank).Debit);
        Assert.Equal(1_000_000, document.Lines.Single(x => x.AccountId == f.Liability).Credit);
        Assert.Equal(1_000_000, document.TotalAmount);
    }

    [Fact]
    public async Task RegisterPayment_AllowsMultiplePartialPayments_AndPostsActualAmounts()
    {
        var f = await ArrangeAsync();
        var financing = await CreateFinancingAsync(f);
        var installment = await AddInstallmentAsync(financing.Id, 600_000, 500_000, 100_000);

        var first = await RegisterPaymentAsync(financing.Id, f.Bank,
            Payment(250_000, installment.Id, 200_000, 50_000));
        var second = await RegisterPaymentAsync(financing.Id, f.Bank,
            Payment(350_000, installment.Id, 300_000, 50_000));

        await using var verify = _db.NewContext();
        var payments = await verify.BankFinancingPayments.OrderBy(x => x.Id).ToListAsync();
        Assert.Equal(2, payments.Count);
        Assert.All(payments, p => Assert.Equal(BankFinancingPaymentStatus.Settled, p.Status));
        Assert.All(payments, p => Assert.NotNull(p.TransactionId));

        var docs = await verify.Transactions.Include(x => x.Lines)
            .Where(x => x.ReferenceType == "BankFinancingPayment")
            .ToListAsync();
        Assert.Equal(2, docs.Count);
        Assert.Equal(600_000, docs.Sum(x => x.TotalAmount));
        Assert.Equal(400_000, await AccountBalanceAsync(f.Bank));
        Assert.Equal(-500_000, await AccountBalanceAsync(f.Liability));
        Assert.Equal(100_000, await AccountBalanceAsync(f.Interest));
        Assert.Equal(first.Id, payments[0].Id);
        Assert.Equal(second.Id, payments[1].Id);
    }

    [Fact]
    public async Task PendingCheque_ReservesInstallmentUntilCleared_AndSettlementCanBeReverted()
    {
        var f = await ArrangeAsync();
        var financing = await CreateFinancingAsync(f);
        var installment = await AddInstallmentAsync(financing.Id, 600_000, 500_000, 100_000);
        var chequeId = await AddIssuedChequeAsync(600_000);

        var pendingRequest = Payment(600_000, installment.Id, 500_000, 100_000);
        pendingRequest.PaymentMethod = PaymentMethod.Cheque;
        pendingRequest.ChequeId = chequeId;
        pendingRequest.BankAccountId = null;

        await RegisterPaymentAsync(financing.Id, null, pendingRequest);

        await using (var verify = _db.NewContext())
        {
            var saved = await verify.BankFinancingPayments.SingleAsync();
            Assert.Equal(BankFinancingPaymentStatus.Pending, saved.Status);
            Assert.Null(saved.TransactionId);
            Assert.Single(await verify.Transactions.ToListAsync()); // فقط سند دریافت وام
        }

        var overAllocation = Payment(1, installment.Id, 1, 0);
        await Assert.ThrowsAsync<InvalidOperationException>(
            () => RegisterPaymentAsync(financing.Id, f.Bank, overAllocation));

        await using (var context = _db.NewContext())
        {
            var transactions = new TransactionService(context);
            var financingService = new BankFinancingService(context, transactions, new SystemAccountService(context));
            var chequeService = new ChequeService(
                context, transactions, new SystemAccountService(context), _db.User, _time, financingService);
            await chequeService.MarkAsClearedAsync(chequeId, TenantId, PaymentDate, null);
        }

        await using (var verify = _db.NewContext())
        {
            var saved = await verify.BankFinancingPayments.SingleAsync();
            Assert.Equal(BankFinancingPaymentStatus.Settled, saved.Status);
            Assert.NotNull(saved.TransactionId);
            var settlement = await verify.Transactions.Include(x => x.Lines)
                .SingleAsync(x => x.Id == saved.TransactionId);
            Assert.Equal(600_000, settlement.TotalAmount);
            Assert.Equal(600_000, settlement.Lines.Single(x => x.AccountId == f.Bank).Credit);
            Assert.Equal(400_000, await AccountBalanceAsync(f.Bank));
            Assert.Equal(0, await AccountBalanceAsync(f.ChequeInstrument));
            Assert.Equal(1, await verify.Transactions.CountAsync(x => x.ReferenceType == "Cheque"));
            Assert.Equal(1, await verify.Transactions.CountAsync(x => x.ReferenceType == "BankFinancingChequeRegistrationReverse"));
            Assert.Equal(1, await verify.Transactions.CountAsync(x => x.ReferenceType == "BankFinancingPayment"));
            Assert.Equal(saved.TransactionId, (await verify.Cheques.SingleAsync()).TransactionId);
        }

        await using (var context = _db.NewContext())
        {
            var transactions = new TransactionService(context);
            var financingService = new BankFinancingService(context, transactions, new SystemAccountService(context));
            var chequeService = new ChequeService(
                context, transactions, new SystemAccountService(context), _db.User, _time, financingService);
            await chequeService.UnclearAsync(chequeId, TenantId, "تست برگشت از پاس");
        }

        await using (var verify = _db.NewContext())
        {
            var saved = await verify.BankFinancingPayments.SingleAsync();
            Assert.Equal(BankFinancingPaymentStatus.Pending, saved.Status);
            Assert.Null(saved.TransactionId);
            Assert.Equal(4, await verify.Transactions.CountAsync());
            Assert.Equal(2, await verify.Transactions.CountAsync(x => x.ReferenceType == "Cheque"));
            Assert.Equal(1_000_000, await AccountBalanceAsync(f.Bank));
            Assert.Equal(-600_000, await AccountBalanceAsync(f.ChequeInstrument));
        }

    }

    [Fact]
    public async Task RegisterPayment_RejectsWrongAllocationTotalAndInvalidAmounts()
    {
        var f = await ArrangeAsync();
        var financing = await CreateFinancingAsync(f);
        var installment = await AddInstallmentAsync(financing.Id, 500_000, 400_000, 100_000);

        var mismatch = Payment(100_000, installment.Id, 80_000, 20_000);
        mismatch.Allocations[0].Amount = 90_000;
        await Assert.ThrowsAsync<InvalidOperationException>(
            () => RegisterPaymentAsync(financing.Id, f.Bank, mismatch));

        var negative = Payment(100_000, installment.Id, 100_000, 0);
        negative.Allocations[0].InterestAmount = -1;
        await Assert.ThrowsAsync<InvalidOperationException>(
            () => RegisterPaymentAsync(financing.Id, f.Bank, negative));

        await using var verify = _db.NewContext();
        Assert.Empty(await verify.BankFinancingPayments.ToListAsync());
        Assert.Equal(1, await verify.Transactions.CountAsync()); // سند دریافت وام
    }

    [Fact]
    public async Task RegisterPayment_CannotReducePrincipalBelowZero()
    {
        var f = await ArrangeAsync();
        var financing = await CreateFinancingAsync(f);
        var installment = await AddInstallmentAsync(financing.Id, 1_100_000, 0, 0);

        var request = Payment(1_100_000, installment.Id, 1_100_000, 0);
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => RegisterPaymentAsync(financing.Id, f.Bank, request));

        Assert.Contains("اصل تخصیص‌یافته", ex.Message);
        await using var verify = _db.NewContext();
        Assert.Empty(await verify.BankFinancingPayments.ToListAsync());
        Assert.Equal(1, await verify.Transactions.CountAsync());
    }

    [Fact]
    public async Task TenantCannotReadOrPayAnotherTenantsFinancing()
    {
        var f = await ArrangeAsync();
        var financing = await CreateFinancingAsync(f);
        _db.Tenant.TenantId = 2;

        await using var context = _db.NewContext();
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            NewService(context).AddInstallmentAsync(financing.Id,
                new AddBankFinancingInstallmentRequest
                {
                    InstallmentNumber = 1,
                    DueDate = PaymentDate,
                    Amount = 100
                }, 2));
    }

    private sealed record Fixture(int Bank, int Liability, int Interest, int Fee, int ChequeInstrument);

    private async Task<Fixture> ArrangeAsync()
    {
        var bank = await AddAccountAsync("بانک تسهیلات", AccountType.Bank);
        var liability = await AddAccountAsync("بدهی تسهیلات", AccountType.Payable);
        var interest = await AddAccountAsync("هزینه سود تسهیلات", AccountType.Expense);
        var fee = await AddAccountAsync("هزینه جریمه تسهیلات", AccountType.Expense);
        var cheque = await AddAccountAsync("چک‌های پرداختنی", AccountType.Contra);
        return new Fixture(bank, liability, interest, fee, cheque);
    }

    private async Task<int> AddAccountAsync(string name, AccountType type)
    {
        await using var context = _db.NewContext();
        var category = new AccountCategory
        {
            Name = "دسته " + name,
            DefaultAccountType = type,
            IsActive = true
        };
        context.AccountCategories.Add(category);
        await context.SaveChangesAsync();

        var account = new Account
        {
            Name = name,
            AccountType = type,
            BankOwnershipScope = type is AccountType.Bank or AccountType.Cash ? AccountingScope.Personal : AccountingScope.Unclassified,
            AccountCategoryId = category.Id,
            IsActive = true
        };
        context.Accounts.Add(account);
        await context.SaveChangesAsync();
        return account.Id;
    }

    private async Task<BankFinancing> CreateFinancingAsync(Fixture f)
    {
        await using var context = _db.NewContext();
        return await NewService(context).CreateAsync(new CreateBankFinancingRequest
        {
            Title = "تسهیلات سرمایه در گردش",
            ContractNumber = "BF-001",
            ContractDate = ContractDate,
            DisbursementDate = ContractDate.AddDays(1),
            OriginalPrincipalAmount = 1_000_000,
            DisbursementAccountId = f.Bank,
            LiabilityAccountId = f.Liability,
            InterestExpenseAccountId = f.Interest,
            LateFeeExpenseAccountId = f.Fee
        }, TenantId);
    }

    private async Task<BankFinancingInstallment> AddInstallmentAsync(
        int financingId, decimal amount, decimal principal, decimal interest)
    {
        await using var context = _db.NewContext();
        return await NewService(context).AddInstallmentAsync(financingId,
            new AddBankFinancingInstallmentRequest
            {
                InstallmentNumber = 1,
                DueDate = PaymentDate,
                Amount = amount,
                PrincipalAmount = principal,
                InterestAmount = interest
            }, TenantId);
    }

    private async Task<BankFinancingPayment> RegisterPaymentAsync(
        int financingId, int? bankAccountId, RegisterBankFinancingPaymentRequest request)
    {
        await using var context = _db.NewContext();
        request.BankAccountId = bankAccountId;
        return await NewService(context).RegisterPaymentAsync(financingId, request, TenantId);
    }

    private async Task<int> AddIssuedChequeAsync(decimal amount)
    {
        await using var context = _db.NewContext();
        var cheque = new Cheque
        {
            TenantId = TenantId,
            ChequeNumber = "123456",
            AccountingScope = AccountingScope.Personal,
            Direction = ChequeDirection.Issued,
            Status = ChequeStatus.InProgress,
            Amount = amount,
            IssueDate = ContractDate,
            DueDate = PaymentDate
        };
        context.Cheques.Add(cheque);
        await context.SaveChangesAsync();
        return cheque.Id;
    }

    private static RegisterBankFinancingPaymentRequest Payment(
        decimal amount, int installmentId, decimal principal, decimal interest)
        => new()
        {
            Date = PaymentDate,
            Amount = amount,
            PaymentMethod = PaymentMethod.BankTransfer,
            Allocations = new List<BankFinancingPaymentAllocationRequest>
            {
                new()
                {
                    InstallmentId = installmentId,
                    Amount = amount,
                    PrincipalAmount = principal,
                    InterestAmount = interest
                }
            }
        };

    private BankFinancingService NewService(ApplicationDbContext context)
        => new(context, new TransactionService(context), new SystemAccountService(context));

    private async Task<decimal> AccountBalanceAsync(int accountId)
    {
        await using var context = _db.NewContext();
        var lines = await context.TransactionLines.Where(x => x.AccountId == accountId).ToListAsync();
        return lines.Sum(x => x.Debit - x.Credit);
    }
}
