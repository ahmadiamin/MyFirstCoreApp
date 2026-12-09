using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using MyFirstCoreApp.Domain.Enums;
using MyFirstCoreApp.Infrastructure.Persistence;
using MyFirstCoreApp.Infrastructure.Persistence.Interceptors;
using MyFirstCoreApp.Infrastructure.Persistence.Sql;
using Xunit;

namespace MyFirstCoreApp.Tests.TestSupport;

/// <summary>
/// دیتابیس موقتِ واقعی SQL Server برای تست Stored Procedureها (T-SQL روی SQLite اجرا نمی‌شود).
///
/// اتصال از متغیر محیطی MYFIRSTCOREAPP_TEST_SQLSERVER خوانده می‌شود؛ اگر تنظیم نشده باشد،
/// مقدار ConnectionStrings:TestConnection از appsettings.json کنار خروجی تست خوانده می‌شود.
/// اگر هیچ‌کدام موجود نباشد، تست‌های [SqlServerFact] «Skip» می‌شوند.
///
/// هر نمونه یک دیتابیس تازه می‌سازد (EnsureCreated + نصب پروسیجرها از همان فایل‌های .sql) و در پایان حذفش می‌کند.
/// </summary>
public sealed class SqlServerTestDatabase : IDisposable
{
    public const string EnvironmentVariable = "MYFIRSTCOREAPP_TEST_SQLSERVER";

    private readonly string _serverConnectionString;
    private readonly string _databaseName;
    private readonly string _connectionString;

    public TestDatabase.FakeTenant Tenant { get; } = new();
    public TestDatabase.FakeUser User { get; } = new();

    public SqlServerTestDatabase()
    {
        _serverConnectionString = SqlServerTestConnection.GetServerConnectionString()
            ?? throw new InvalidOperationException(
                $"اتصال SQL Server تنظیم نشده است. متغیر {EnvironmentVariable} یا ConnectionStrings:TestConnection را در appsettings.json تنظیم کنید.");

        _databaseName = "MFCA_ReportTests_" + Guid.NewGuid().ToString("N");
        _connectionString = new SqlConnectionStringBuilder(_serverConnectionString)
        {
            InitialCatalog = _databaseName
        }.ConnectionString;

        using (var context = NewContext())
        {
            context.Database.EnsureCreated();
        }

        InstallProcedures();
    }

    public ApplicationDbContext NewContext()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseSqlServer(_connectionString)
            .AddInterceptors(new AuditSaveChangesInterceptor(User, Tenant))
            .Options;

        return new ApplicationDbContext(options, Tenant);
    }

    public async Task<int> AddAccountAsync(int tenantId, string name, AccountType type)
    {
        var previous = Tenant.TenantId;
        Tenant.TenantId = tenantId;

        try
        {
            await using var context = NewContext();

            var category = new MyFirstCoreApp.Domain.Entities.Accounting.AccountCategory
            {
                Name = "دسته " + name,
                DefaultAccountType = type,
                IsActive = true
            };
            context.AccountCategories.Add(category);
            await context.SaveChangesAsync();

            var account = new MyFirstCoreApp.Domain.Entities.Accounting.Account
            {
                Name = name,
                AccountType = type,
                BankOwnershipScope = type is MyFirstCoreApp.Domain.Enums.AccountType.Bank or MyFirstCoreApp.Domain.Enums.AccountType.Cash ? MyFirstCoreApp.Domain.Enums.AccountingScope.Business : MyFirstCoreApp.Domain.Enums.AccountingScope.Unclassified,
                AccountCategoryId = category.Id,
                IsActive = true
            };
            context.Accounts.Add(account);
            await context.SaveChangesAsync();

            return account.Id;
        }
        finally
        {
            Tenant.TenantId = previous;
        }
    }

    private void InstallProcedures()
    {
        using var context = NewContext();
        var connection = context.Database.GetDbConnection();
        connection.Open();

        foreach (var name in ReportSqlScripts.ProcedureNames)
        {
            using var command = connection.CreateCommand();
            command.CommandText = ReportSqlScripts.Read(name);
            command.ExecuteNonQuery();
        }
    }

    public void Dispose()
    {
        SqlConnection.ClearAllPools();

        using var connection = new SqlConnection(_serverConnectionString);
        connection.Open();

        using var command = connection.CreateCommand();
        command.CommandText =
            $"ALTER DATABASE [{_databaseName}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; " +
            $"DROP DATABASE [{_databaseName}];";
        command.ExecuteNonQuery();
    }

    public async Task<(int ProductId, int WarehouseId)>
    CreateInventoryDataAsync(int tenantId)
    {
        var previousTenant = Tenant.TenantId;
        Tenant.TenantId = tenantId;

        try
        {
            await using var context = NewContext();

            var unit = new MyFirstCoreApp.Domain.Entities.Inventory.Unit
            {
                TenantId = tenantId,
                Name = "عدد",
                Symbol = "عدد",
                IsActive = true
            };

            context.Units.Add(unit);
            await context.SaveChangesAsync();

            var product = new MyFirstCoreApp.Domain.Entities.Inventory.Product
            {
                TenantId = tenantId,
                Name = "کالای تست",
                Code = $"TEST-{Guid.NewGuid():N}"[..12],
                UnitId = unit.Id,
                IsActive = true
            };

            var warehouse = new MyFirstCoreApp.Domain.Entities.Inventory.Warehouse
            {
                TenantId = tenantId,
                Code = $"WH-{Guid.NewGuid():N}"[..10],
                Name = "انبار تست",
                IsActive = true,
                IsDefault = true
            };

            context.Products.Add(product);
            context.Warehouses.Add(warehouse);

            await context.SaveChangesAsync();

            return (product.Id, warehouse.Id);
        }
        finally
        {
            Tenant.TenantId = previousTenant;
        }
    }
}

/// <summary>
/// اتصال تست را با اولویت متغیر محیطی و سپس appsettings.json پیدا می‌کند.
/// InitialCatalog در زمان ساخت دیتابیس موقت توسط SqlServerTestDatabase جایگزین می‌شود.
/// </summary>
internal static class SqlServerTestConnection
{
    public static string? GetServerConnectionString()
    {
    var environmentConnection = Environment.GetEnvironmentVariable(SqlServerTestDatabase.EnvironmentVariable);
    if (!string.IsNullOrWhiteSpace(environmentConnection))
        return environmentConnection;

    var configuration = new ConfigurationBuilder()
        .SetBasePath(AppContext.BaseDirectory)
        .AddJsonFile("appsettings.json", optional: true)
        .AddEnvironmentVariables()
        .Build();

    var configuredConnection = configuration.GetConnectionString("TestConnection");
        return string.IsNullOrWhiteSpace(configuredConnection) ? null : configuredConnection;
    }
}

/// <summary>[Fact] که در صورت نبود تنظیم اتصال SQL Server، Skip می‌شود.</summary>
public sealed class SqlServerFactAttribute : FactAttribute
{
    public SqlServerFactAttribute()
    {
        if (string.IsNullOrWhiteSpace(SqlServerTestConnection.GetServerConnectionString()))
        {
            Skip = $"برای اجرای این تست، {SqlServerTestDatabase.EnvironmentVariable} یا " +
                   "ConnectionStrings:TestConnection در appsettings.json را تنظیم کنید.";
        }
    }
}


/// <summary>
/// تست SQL Server مربوط به بازیابی رمز عبور.
/// </summary>
public sealed class PasswordResetSqlServerFactAttribute : FactAttribute
{
    public PasswordResetSqlServerFactAttribute()
    {
        var configuration = new ConfigurationBuilder()
            .SetBasePath(AppContext.BaseDirectory)
            .AddJsonFile("appsettings.json", optional: true)
            .AddEnvironmentVariables()
            .Build();

        if (string.IsNullOrWhiteSpace(
            configuration.GetConnectionString("TestConnection")))
        {
            Skip = "ConnectionStrings:TestConnection is not configured.";
        }
    }
}