using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using MyFirstCoreApp.Infrastructure.Persistence;

#nullable disable

namespace MyFirstCoreApp.Infrastructure.Migrations;

[DbContext(typeof(ApplicationDbContext))]
[Migration("20261201120000_AddBankFinancing")]
public partial class AddBankFinancing : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "BankFinancings",
            columns: table => new
            {
                Id = table.Column<int>(type: "int", nullable: false)
                    .Annotation("SqlServer:Identity", "1, 1"),
                Title = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                ContractNumber = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                BankContactId = table.Column<int>(type: "int", nullable: true),
                ContractDate = table.Column<DateOnly>(type: "date", nullable: false),
                DisbursementDate = table.Column<DateOnly>(type: "date", nullable: true),
                OriginalPrincipalAmount = table.Column<decimal>(type: "decimal(18,0)", precision: 18, scale: 0, nullable: false),
                DisbursementAccountId = table.Column<int>(type: "int", nullable: false),
                LiabilityAccountId = table.Column<int>(type: "int", nullable: false),
                InterestExpenseAccountId = table.Column<int>(type: "int", nullable: true),
                LateFeeExpenseAccountId = table.Column<int>(type: "int", nullable: true),
                DisbursementTransactionId = table.Column<int>(type: "int", nullable: true),
                IsClosed = table.Column<bool>(type: "bit", nullable: false),
                Description = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: true),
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
                table.PrimaryKey("PK_BankFinancings", x => x.Id);
                table.ForeignKey("FK_BankFinancings_Accounts_DisbursementAccountId", x => x.DisbursementAccountId, "Accounts", "Id", onDelete: ReferentialAction.Restrict);
                table.ForeignKey("FK_BankFinancings_Accounts_InterestExpenseAccountId", x => x.InterestExpenseAccountId, "Accounts", "Id", onDelete: ReferentialAction.Restrict);
                table.ForeignKey("FK_BankFinancings_Accounts_LateFeeExpenseAccountId", x => x.LateFeeExpenseAccountId, "Accounts", "Id", onDelete: ReferentialAction.Restrict);
                table.ForeignKey("FK_BankFinancings_Accounts_LiabilityAccountId", x => x.LiabilityAccountId, "Accounts", "Id", onDelete: ReferentialAction.Restrict);
                table.ForeignKey("FK_BankFinancings_Contacts_BankContactId", x => x.BankContactId, "Contacts", "Id", onDelete: ReferentialAction.Restrict);
                table.ForeignKey("FK_BankFinancings_Transactions_DisbursementTransactionId", x => x.DisbursementTransactionId, "Transactions", "Id", onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "BankFinancingInstallments",
            columns: table => new
            {
                Id = table.Column<int>(type: "int", nullable: false)
                    .Annotation("SqlServer:Identity", "1, 1"),
                BankFinancingId = table.Column<int>(type: "int", nullable: false),
                InstallmentNumber = table.Column<int>(type: "int", nullable: false),
                DueDate = table.Column<DateOnly>(type: "date", nullable: false),
                Amount = table.Column<decimal>(type: "decimal(18,0)", precision: 18, scale: 0, nullable: false),
                PrincipalAmount = table.Column<decimal>(type: "decimal(18,0)", precision: 18, scale: 0, nullable: true),
                InterestAmount = table.Column<decimal>(type: "decimal(18,0)", precision: 18, scale: 0, nullable: true),
                LateFeeAmount = table.Column<decimal>(type: "decimal(18,0)", precision: 18, scale: 0, nullable: false),
                IsGenerated = table.Column<bool>(type: "bit", nullable: false),
                Notes = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: true),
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
                table.PrimaryKey("PK_BankFinancingInstallments", x => x.Id);
                table.ForeignKey("FK_BankFinancingInstallments_BankFinancings_BankFinancingId", x => x.BankFinancingId, "BankFinancings", "Id", onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "BankFinancingPayments",
            columns: table => new
            {
                Id = table.Column<int>(type: "int", nullable: false)
                    .Annotation("SqlServer:Identity", "1, 1"),
                BankFinancingId = table.Column<int>(type: "int", nullable: false),
                Date = table.Column<DateOnly>(type: "date", nullable: false),
                Amount = table.Column<decimal>(type: "decimal(18,0)", precision: 18, scale: 0, nullable: false),
                PaymentMethod = table.Column<int>(type: "int", nullable: false),
                Status = table.Column<int>(type: "int", nullable: false),
                BankAccountId = table.Column<int>(type: "int", nullable: true),
                ChequeId = table.Column<int>(type: "int", nullable: true),
                TransactionId = table.Column<int>(type: "int", nullable: true),
                Reference = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                Description = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: true),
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
                table.PrimaryKey("PK_BankFinancingPayments", x => x.Id);
                table.ForeignKey("FK_BankFinancingPayments_BankFinancings_BankFinancingId", x => x.BankFinancingId, "BankFinancings", "Id", onDelete: ReferentialAction.Restrict);
                table.ForeignKey("FK_BankFinancingPayments_Accounts_BankAccountId", x => x.BankAccountId, "Accounts", "Id", onDelete: ReferentialAction.Restrict);
                table.ForeignKey("FK_BankFinancingPayments_Cheques_ChequeId", x => x.ChequeId, "Cheques", "Id", onDelete: ReferentialAction.Restrict);
                table.ForeignKey("FK_BankFinancingPayments_Transactions_TransactionId", x => x.TransactionId, "Transactions", "Id", onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "BankFinancingPaymentAllocations",
            columns: table => new
            {
                Id = table.Column<int>(type: "int", nullable: false)
                    .Annotation("SqlServer:Identity", "1, 1"),
                BankFinancingInstallmentId = table.Column<int>(type: "int", nullable: false),
                BankFinancingPaymentId = table.Column<int>(type: "int", nullable: false),
                Amount = table.Column<decimal>(type: "decimal(18,0)", precision: 18, scale: 0, nullable: false),
                PrincipalAmount = table.Column<decimal>(type: "decimal(18,0)", precision: 18, scale: 0, nullable: false),
                InterestAmount = table.Column<decimal>(type: "decimal(18,0)", precision: 18, scale: 0, nullable: false),
                LateFeeAmount = table.Column<decimal>(type: "decimal(18,0)", precision: 18, scale: 0, nullable: false),
                Description = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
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
                table.PrimaryKey("PK_BankFinancingPaymentAllocations", x => x.Id);
                table.ForeignKey("FK_BankFinancingPaymentAllocations_BankFinancingInstallments_BankFinancingInstallmentId", x => x.BankFinancingInstallmentId, "BankFinancingInstallments", "Id", onDelete: ReferentialAction.Restrict);
                table.ForeignKey("FK_BankFinancingPaymentAllocations_BankFinancingPayments_BankFinancingPaymentId", x => x.BankFinancingPaymentId, "BankFinancingPayments", "Id", onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex(
            name: "IX_BankFinancingPayments_BankFinancingId",
            table: "BankFinancingPayments",
            column: "BankFinancingId");

        migrationBuilder.CreateIndex(
            name: "IX_BankFinancingPayments_BankAccountId",
            table: "BankFinancingPayments",
            column: "BankAccountId");

        migrationBuilder.CreateIndex(
            name: "IX_BankFinancingPayments_ChequeId",
            table: "BankFinancingPayments",
            column: "ChequeId");

        migrationBuilder.CreateIndex(
            name: "IX_BankFinancingPayments_TransactionId",
            table: "BankFinancingPayments",
            column: "TransactionId");

        migrationBuilder.CreateIndex(
            name: "IX_BankFinancingPayments_TenantId_BankFinancingId_Date",
            table: "BankFinancingPayments",
            columns: new[] { "TenantId", "BankFinancingId", "Date" });

        migrationBuilder.CreateIndex(
            name: "IX_BankFinancings_BankContactId",
            table: "BankFinancings",
            column: "BankContactId");

        migrationBuilder.CreateIndex(
            name: "IX_BankFinancings_DisbursementAccountId",
            table: "BankFinancings",
            column: "DisbursementAccountId");

        migrationBuilder.CreateIndex(
            name: "IX_BankFinancings_DisbursementTransactionId",
            table: "BankFinancings",
            column: "DisbursementTransactionId");

        migrationBuilder.CreateIndex(
            name: "IX_BankFinancings_InterestExpenseAccountId",
            table: "BankFinancings",
            column: "InterestExpenseAccountId");

        migrationBuilder.CreateIndex(
            name: "IX_BankFinancings_LateFeeExpenseAccountId",
            table: "BankFinancings",
            column: "LateFeeExpenseAccountId");

        migrationBuilder.CreateIndex(
            name: "IX_BankFinancings_LiabilityAccountId",
            table: "BankFinancings",
            column: "LiabilityAccountId");

        migrationBuilder.CreateIndex(
            name: "IX_BankFinancings_TenantId_ContractDate",
            table: "BankFinancings",
            columns: new[] { "TenantId", "ContractDate" });

        migrationBuilder.CreateIndex(
            name: "IX_BankFinancings_TenantId_ContractNumber",
            table: "BankFinancings",
            columns: new[] { "TenantId", "ContractNumber" });

        migrationBuilder.CreateIndex(
            name: "IX_BankFinancingInstallments_BankFinancingId",
            table: "BankFinancingInstallments",
            column: "BankFinancingId");

        migrationBuilder.CreateIndex(
            name: "IX_BankFinancingInstallments_TenantId_BankFinancingId_InstallmentNumber",
            table: "BankFinancingInstallments",
            columns: new[] { "TenantId", "BankFinancingId", "InstallmentNumber" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_BankFinancingInstallments_TenantId_DueDate",
            table: "BankFinancingInstallments",
            columns: new[] { "TenantId", "DueDate" });

        migrationBuilder.CreateIndex(
            name: "IX_BankFinancingPaymentAllocations_BankFinancingInstallmentId",
            table: "BankFinancingPaymentAllocations",
            column: "BankFinancingInstallmentId");

        migrationBuilder.CreateIndex(
            name: "IX_BankFinancingPaymentAllocations_BankFinancingPaymentId",
            table: "BankFinancingPaymentAllocations",
            column: "BankFinancingPaymentId");

        migrationBuilder.CreateIndex(
            name: "IX_BankFinancingPaymentAllocations_TenantId_BankFinancingInstallmentId",
            table: "BankFinancingPaymentAllocations",
            columns: new[] { "TenantId", "BankFinancingInstallmentId" });

        migrationBuilder.CreateIndex(
            name: "IX_BankFinancingPaymentAllocations_TenantId_BankFinancingPaymentId",
            table: "BankFinancingPaymentAllocations",
            columns: new[] { "TenantId", "BankFinancingPaymentId" });
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(name: "BankFinancingPaymentAllocations");
        migrationBuilder.DropTable(name: "BankFinancingPayments");
        migrationBuilder.DropTable(name: "BankFinancingInstallments");
        migrationBuilder.DropTable(name: "BankFinancings");
    }
}
