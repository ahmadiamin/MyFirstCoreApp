using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using MyFirstCoreApp.Infrastructure.Persistence;

#nullable disable

namespace MyFirstCoreApp.Infrastructure.Migrations;

[DbContext(typeof(ApplicationDbContext))]
[Migration("20261213100000_AddTenantSystemAccountMappings")]
public partial class AddTenantSystemAccountMappings : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "SystemAccountMappings",
            columns: table => new
            {
                Id = table.Column<int>(type: "int", nullable: false)
                    .Annotation("SqlServer:Identity", "1, 1"),
                Key = table.Column<int>(type: "int", nullable: false),
                AccountId = table.Column<int>(type: "int", nullable: false),
                TenantId = table.Column<int>(type: "int", nullable: false),
                CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                CreatedBy = table.Column<string>(type: "nvarchar(max)", nullable: true),
                UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                UpdatedBy = table.Column<string>(type: "nvarchar(max)", nullable: true),
                IsDeleted = table.Column<bool>(type: "bit", nullable: false),
                DeletedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                DeletedBy = table.Column<string>(type: "nvarchar(max)", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_SystemAccountMappings", x => x.Id);
                table.ForeignKey(
                    name: "FK_SystemAccountMappings_Accounts_AccountId",
                    column: x => x.AccountId,
                    principalTable: "Accounts",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_SystemAccountMappings_Tenants_TenantId",
                    column: x => x.TenantId,
                    principalTable: "Tenants",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex(
            name: "IX_SystemAccountMappings_AccountId",
            table: "SystemAccountMappings",
            column: "AccountId");

        migrationBuilder.CreateIndex(
            name: "IX_SystemAccountMappings_TenantId_AccountId",
            table: "SystemAccountMappings",
            columns: new[] { "TenantId", "AccountId" },
            unique: true,
            filter: "[IsDeleted] = 0");

        migrationBuilder.CreateIndex(
            name: "IX_SystemAccountMappings_TenantId_Key",
            table: "SystemAccountMappings",
            columns: new[] { "TenantId", "Key" },
            unique: true,
            filter: "[IsDeleted] = 0");

        // Backfill یک‌باره‌ی نقش‌ها برای حفظ رفتار کدینگ پیشین.
        // این کدها فقط برای مهاجرت داده‌های موجود استفاده می‌شوند؛ سرویس زمان اجرا از کد استفاده نمی‌کند.
        migrationBuilder.Sql(@"
INSERT INTO SystemAccountMappings
    ([Key], AccountId, TenantId, CreatedAt, IsDeleted)
SELECT
    legacy.[Key],
    a.Id,
    a.TenantId,
    SYSUTCDATETIME(),
    0
FROM Accounts a
INNER JOIN (VALUES
    (1, N'1010101'),
    (2, N'1010201'),
    (3, N'10302'),
    (4, N'3010301'),
    (5, N'506'),
    (6, N'60101'),
    (7, N'80203'),
    (8, N'80204'),
    (9, N'80201'),
    (10, N'80212'),
    (11, N'60102'),
    (12, N'60103'),
    (13, N'10301'),
    (14, N'30101'),
    (15, N'903')
) legacy([Key], [Code]) ON legacy.Code = a.Code
WHERE a.IsDeleted = 0
  AND a.IsActive = 1
  AND a.IsPostingAllowed = 1
  AND a.LevelNumber > 0
  AND NOT EXISTS (
      SELECT 1
      FROM SystemAccountMappings m
      WHERE m.TenantId = a.TenantId AND m.[Key] = legacy.[Key] AND m.IsDeleted = 0
  );
");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(name: "SystemAccountMappings");
    }
}
