using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using MyFirstCoreApp.Infrastructure.Persistence;

#nullable disable

namespace MyFirstCoreApp.Infrastructure.Migrations;

[DbContext(typeof(ApplicationDbContext))]
[Migration("20261214120000_MoveFeeExpenseAccountsToSystemMappings")]
public partial class MoveFeeExpenseAccountsToSystemMappings : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "IX_SystemAccountMappings_TenantId_AccountId",
            table: "SystemAccountMappings");

        migrationBuilder.Sql(@"
INSERT INTO SystemAccountMappings
    ([Key], AccountId, TenantId, CreatedAt, IsDeleted)
SELECT
    fee.[Key], account.Id, setting.TenantId, SYSUTCDATETIME(), 0
FROM TenantPaymentSettings setting
CROSS APPLY (VALUES
    (16, setting.CashFeeExpenseAccountId),
    (17, setting.BankTransferFeeExpenseAccountId),
    (18, setting.CardFeeExpenseAccountId),
    (19, setting.PosFeeExpenseAccountId),
    (20, setting.InternetFeeExpenseAccountId),
    (21, setting.OtherFeeExpenseAccountId)
) fee([Key], AccountId)
INNER JOIN Accounts account
    ON account.Id = fee.AccountId
   AND account.TenantId = setting.TenantId
WHERE setting.IsDeleted = 0
  AND fee.AccountId IS NOT NULL
  AND account.IsDeleted = 0
  AND account.IsActive = 1
  AND account.IsPostingAllowed = 1
  AND NOT EXISTS (
      SELECT 1 FROM SystemAccountMappings existing
      WHERE existing.TenantId = setting.TenantId
        AND existing.[Key] = fee.[Key]
        AND existing.IsDeleted = 0
  );
");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(@"
DELETE FROM SystemAccountMappings WHERE [Key] BETWEEN 16 AND 21;
");
        migrationBuilder.CreateIndex(
            name: "IX_SystemAccountMappings_TenantId_AccountId",
            table: "SystemAccountMappings",
            columns: new[] { "TenantId", "AccountId" },
            unique: true,
            filter: "[IsDeleted] = 0");
    }
}
