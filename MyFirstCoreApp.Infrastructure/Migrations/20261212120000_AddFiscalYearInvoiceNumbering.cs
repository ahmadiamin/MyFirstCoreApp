using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using MyFirstCoreApp.Infrastructure.Persistence;

#nullable disable

namespace MyFirstCoreApp.Infrastructure.Migrations;

[DbContext(typeof(ApplicationDbContext))]
[Migration("20261212120000_AddFiscalYearInvoiceNumbering")]
public partial class AddFiscalYearInvoiceNumbering : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<int>(
            name: "FiscalYearId", table: "Invoices", type: "int", nullable: true);
        migrationBuilder.AddColumn<string>(
            name: "DisplayNumber", table: "Invoices", type: "nvarchar(100)", maxLength: 100, nullable: true);

        // ابتدا از سال مالی سند حسابداری استفاده می‌کنیم؛ سپس تاریخ فاکتور.
        migrationBuilder.Sql(@"
UPDATE i
SET FiscalYearId = COALESCE(t.FiscalYearId, fy.Id, onlyYear.Id)
FROM Invoices i
LEFT JOIN Transactions t ON t.Id = i.TransactionId AND t.TenantId = i.TenantId
OUTER APPLY (
    SELECT TOP (1) f.Id
    FROM FiscalYears f
    WHERE f.TenantId = i.TenantId AND f.IsDeleted = 0
      AND f.StartDate <= i.Date AND f.EndDate >= i.Date
    ORDER BY f.StartDate DESC
) fy
OUTER APPLY (
    SELECT CASE WHEN COUNT(1) = 1 THEN MAX(f.Id) END AS Id
    FROM FiscalYears f
    WHERE f.TenantId = i.TenantId AND f.IsDeleted = 0
) onlyYear
WHERE i.FiscalYearId IS NULL;

IF EXISTS (SELECT 1 FROM Invoices WHERE FiscalYearId IS NULL)
    THROW 51000, 'Invoice fiscal-year backfill failed: define exactly one matching fiscal year for each company before applying this migration.', 1;

UPDATE Invoices
SET DisplayNumber = CONVERT(nvarchar(100), Number)
WHERE DisplayNumber IS NULL;
");
        migrationBuilder.AlterColumn<int>(
            name: "FiscalYearId", table: "Invoices", type: "int", nullable: false,
            oldClrType: typeof(int), oldType: "int", oldNullable: true);
        migrationBuilder.AlterColumn<string>(
            name: "DisplayNumber", table: "Invoices", type: "nvarchar(100)", maxLength: 100, nullable: false,
            oldClrType: typeof(string), oldType: "nvarchar(100)", oldMaxLength: 100, oldNullable: true);

        migrationBuilder.DropIndex(name: "IX_Invoices_TenantId_InvoiceType_Number", table: "Invoices");
        migrationBuilder.CreateIndex(
            name: "IX_Invoices_TenantId_FiscalYearId_InvoiceType_Number",
            table: "Invoices",
            columns: new[] { "TenantId", "FiscalYearId", "InvoiceType", "Number" },
            unique: true,
            filter: "[IsDeleted] = 0");

        migrationBuilder.CreateIndex(
            name: "IX_Invoices_FiscalYearId",
            table: "Invoices",
            column: "FiscalYearId");

        migrationBuilder.AddForeignKey(
            name: "FK_Invoices_FiscalYears_FiscalYearId",
            table: "Invoices",
            column: "FiscalYearId",
            principalTable: "FiscalYears",
            principalColumn: "Id",
            onDelete: ReferentialAction.Restrict);

        migrationBuilder.CreateTable(
            name: "InvoiceNumberingSettings",
            columns: table => new
            {
                Id = table.Column<int>(type: "int", nullable: false).Annotation("SqlServer:Identity", "1, 1"),
                FiscalYearId = table.Column<int>(type: "int", nullable: false),
                InvoiceType = table.Column<int>(type: "int", nullable: false),
                Prefix = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                Suffix = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                PaddingLength = table.Column<int>(type: "int", nullable: false, defaultValue: 5),
                StartNumber = table.Column<int>(type: "int", nullable: false, defaultValue: 1),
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
                table.PrimaryKey("PK_InvoiceNumberingSettings", x => x.Id);
                table.ForeignKey(
                    name: "FK_InvoiceNumberingSettings_FiscalYears_FiscalYearId",
                    column: x => x.FiscalYearId,
                    principalTable: "FiscalYears",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex(
            name: "IX_InvoiceNumberingSettings_FiscalYearId",
            table: "InvoiceNumberingSettings",
            column: "FiscalYearId");
        migrationBuilder.CreateIndex(
            name: "IX_InvoiceNumberingSettings_TenantId_FiscalYearId_InvoiceType",
            table: "InvoiceNumberingSettings",
            columns: new[] { "TenantId", "FiscalYearId", "InvoiceType" },
            unique: true,
            filter: "[IsDeleted] = 0");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(name: "InvoiceNumberingSettings");
        migrationBuilder.DropForeignKey(name: "FK_Invoices_FiscalYears_FiscalYearId", table: "Invoices");
        migrationBuilder.DropIndex(name: "IX_Invoices_FiscalYearId", table: "Invoices");
        migrationBuilder.DropIndex(name: "IX_Invoices_TenantId_FiscalYearId_InvoiceType_Number", table: "Invoices");
        migrationBuilder.CreateIndex(
            name: "IX_Invoices_TenantId_InvoiceType_Number",
            table: "Invoices",
            columns: new[] { "TenantId", "InvoiceType", "Number" },
            unique: true,
            filter: "[IsDeleted] = 0");
        migrationBuilder.DropColumn(name: "FiscalYearId", table: "Invoices");
        migrationBuilder.DropColumn(name: "DisplayNumber", table: "Invoices");
    }
}