using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MyFirstCoreApp.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddPaymentFeesAndBankTransfers : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "BankFee",
                table: "ProjectExpensePayments",
                type: "decimal(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "BankFee",
                table: "Payments",
                type: "decimal(18,2)",
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "BankFee",
                table: "BankFinancingPayments",
                type: "decimal(18,0)",
                precision: 18,
                scale: 0,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.CreateTable(
                name: "BankAccountTransfers",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    Number = table.Column<int>(type: "int", nullable: false),
                    Date = table.Column<DateOnly>(type: "date", nullable: false),
                    FromBankAccountId = table.Column<int>(type: "int", nullable: false),
                    ToBankAccountId = table.Column<int>(type: "int", nullable: false),
                    Amount = table.Column<decimal>(type: "decimal(18,0)", precision: 18, scale: 0, nullable: false),
                    BankFee = table.Column<decimal>(type: "decimal(18,0)", precision: 18, scale: 0, nullable: false),
                    PaymentMethod = table.Column<int>(type: "int", nullable: false),
                    Status = table.Column<int>(type: "int", nullable: false),
                    Reference = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    Description = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: true),
                    TransactionId = table.Column<int>(type: "int", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatedBy = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    UpdatedBy = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    IsDeleted = table.Column<bool>(type: "bit", nullable: false),
                    DeletedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    DeletedBy = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    TenantId = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_BankAccountTransfers", x => x.Id);
                    table.ForeignKey(
                        name: "FK_BankAccountTransfers_Accounts_FromBankAccountId",
                        column: x => x.FromBankAccountId,
                        principalTable: "Accounts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_BankAccountTransfers_Accounts_ToBankAccountId",
                        column: x => x.ToBankAccountId,
                        principalTable: "Accounts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_BankAccountTransfers_Transactions_TransactionId",
                        column: x => x.TransactionId,
                        principalTable: "Transactions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "TenantPaymentSettings",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    DefaultOutgoingPaymentMethod = table.Column<int>(type: "int", nullable: false),
                    CashFeeExpenseAccountId = table.Column<int>(type: "int", nullable: true),
                    BankTransferFeeExpenseAccountId = table.Column<int>(type: "int", nullable: true),
                    CardFeeExpenseAccountId = table.Column<int>(type: "int", nullable: true),
                    PosFeeExpenseAccountId = table.Column<int>(type: "int", nullable: true),
                    InternetFeeExpenseAccountId = table.Column<int>(type: "int", nullable: true),
                    OtherFeeExpenseAccountId = table.Column<int>(type: "int", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatedBy = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    UpdatedBy = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    IsDeleted = table.Column<bool>(type: "bit", nullable: false),
                    DeletedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    DeletedBy = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    TenantId = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TenantPaymentSettings", x => x.Id);
                    table.ForeignKey(
                        name: "FK_TenantPaymentSettings_Accounts_BankTransferFeeExpenseAccountId",
                        column: x => x.BankTransferFeeExpenseAccountId,
                        principalTable: "Accounts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_TenantPaymentSettings_Accounts_CardFeeExpenseAccountId",
                        column: x => x.CardFeeExpenseAccountId,
                        principalTable: "Accounts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_TenantPaymentSettings_Accounts_CashFeeExpenseAccountId",
                        column: x => x.CashFeeExpenseAccountId,
                        principalTable: "Accounts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_TenantPaymentSettings_Accounts_InternetFeeExpenseAccountId",
                        column: x => x.InternetFeeExpenseAccountId,
                        principalTable: "Accounts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_TenantPaymentSettings_Accounts_OtherFeeExpenseAccountId",
                        column: x => x.OtherFeeExpenseAccountId,
                        principalTable: "Accounts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_TenantPaymentSettings_Accounts_PosFeeExpenseAccountId",
                        column: x => x.PosFeeExpenseAccountId,
                        principalTable: "Accounts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_TenantPaymentSettings_Tenants_TenantId",
                        column: x => x.TenantId,
                        principalTable: "Tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_BankAccountTransfers_FromBankAccountId",
                table: "BankAccountTransfers",
                column: "FromBankAccountId");

            migrationBuilder.CreateIndex(
                name: "IX_BankAccountTransfers_TenantId_Date",
                table: "BankAccountTransfers",
                columns: new[] { "TenantId", "Date" });

            migrationBuilder.CreateIndex(
                name: "IX_BankAccountTransfers_TenantId_Number",
                table: "BankAccountTransfers",
                columns: new[] { "TenantId", "Number" },
                unique: true,
                filter: "[IsDeleted] = 0");

            migrationBuilder.CreateIndex(
                name: "IX_BankAccountTransfers_ToBankAccountId",
                table: "BankAccountTransfers",
                column: "ToBankAccountId");

            migrationBuilder.CreateIndex(
                name: "IX_BankAccountTransfers_TransactionId",
                table: "BankAccountTransfers",
                column: "TransactionId");

            migrationBuilder.CreateIndex(
                name: "IX_TenantPaymentSettings_BankTransferFeeExpenseAccountId",
                table: "TenantPaymentSettings",
                column: "BankTransferFeeExpenseAccountId");

            migrationBuilder.CreateIndex(
                name: "IX_TenantPaymentSettings_CardFeeExpenseAccountId",
                table: "TenantPaymentSettings",
                column: "CardFeeExpenseAccountId");

            migrationBuilder.CreateIndex(
                name: "IX_TenantPaymentSettings_CashFeeExpenseAccountId",
                table: "TenantPaymentSettings",
                column: "CashFeeExpenseAccountId");

            migrationBuilder.CreateIndex(
                name: "IX_TenantPaymentSettings_InternetFeeExpenseAccountId",
                table: "TenantPaymentSettings",
                column: "InternetFeeExpenseAccountId");

            migrationBuilder.CreateIndex(
                name: "IX_TenantPaymentSettings_OtherFeeExpenseAccountId",
                table: "TenantPaymentSettings",
                column: "OtherFeeExpenseAccountId");

            migrationBuilder.CreateIndex(
                name: "IX_TenantPaymentSettings_PosFeeExpenseAccountId",
                table: "TenantPaymentSettings",
                column: "PosFeeExpenseAccountId");

            migrationBuilder.CreateIndex(
                name: "IX_TenantPaymentSettings_TenantId",
                table: "TenantPaymentSettings",
                column: "TenantId",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "BankAccountTransfers");

            migrationBuilder.DropTable(
                name: "TenantPaymentSettings");

            migrationBuilder.DropColumn(
                name: "BankFee",
                table: "ProjectExpensePayments");

            migrationBuilder.DropColumn(
                name: "BankFee",
                table: "Payments");

            migrationBuilder.DropColumn(
                name: "BankFee",
                table: "BankFinancingPayments");
        }
    }
}
