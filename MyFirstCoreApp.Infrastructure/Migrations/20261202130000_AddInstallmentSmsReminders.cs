using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MyFirstCoreApp.Infrastructure.Migrations
{
    public partial class AddInstallmentSmsReminders : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "InstallmentReminderEnabled", table: "TenantSmsSettings",
                type: "bit", nullable: false, defaultValue: false);
            migrationBuilder.AddColumn<bool>(
                name: "InstallmentReminderDayBeforeEnabled", table: "TenantSmsSettings",
                type: "bit", nullable: false, defaultValue: false);
            migrationBuilder.AddColumn<bool>(
                name: "InstallmentReminderDueDayEnabled", table: "TenantSmsSettings",
                type: "bit", nullable: false, defaultValue: false);
            migrationBuilder.AddColumn<TimeOnly>(
                name: "InstallmentReminderTime", table: "TenantSmsSettings",
                type: "time", nullable: false, defaultValue: new TimeOnly(9, 0));
            migrationBuilder.AddColumn<string>(
                name: "InstallmentReminderMobile", table: "TenantSmsSettings",
                type: "nvarchar(30)", maxLength: 30, nullable: true);
            migrationBuilder.AddColumn<string>(
                name: "InstallmentReminderPatternCode", table: "TenantSmsSettings",
                type: "nvarchar(100)", maxLength: 100, nullable: true);

            migrationBuilder.CreateTable(
                name: "BankFinancingInstallmentSmsReminderDispatches",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    InstallmentId = table.Column<int>(type: "int", nullable: false),
                    DueDate = table.Column<DateOnly>(type: "date", nullable: false),
                    Kind = table.Column<int>(type: "int", nullable: false),
                    Status = table.Column<int>(type: "int", nullable: false),
                    RecipientMobile = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: true),
                    ProviderRequestId = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    ScheduledAtLocal = table.Column<DateTime>(type: "datetime2", nullable: true),
                    LastAttemptAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    NextAttemptAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    AttemptCount = table.Column<int>(type: "int", nullable: false),
                    LastError = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatedBy = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    UpdatedBy = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    IsDeleted = table.Column<bool>(type: "bit", nullable: false),
                    DeletedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    DeletedBy = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    TenantId = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table => { table.PrimaryKey("PK_BankFinancingInstallmentSmsReminderDispatches", x => x.Id); });

            migrationBuilder.CreateIndex(
                name: "IX_BankFinancingInstallmentSmsReminderDispatches_Status_NextAttemptAtUtc",
                table: "BankFinancingInstallmentSmsReminderDispatches",
                columns: new[] { "Status", "NextAttemptAtUtc" });
            migrationBuilder.CreateIndex(
                name: "IX_BankFinancingInstallmentSmsReminderDispatches_TenantId_InstallmentId_DueDate_Kind",
                table: "BankFinancingInstallmentSmsReminderDispatches",
                columns: new[] { "TenantId", "InstallmentId", "DueDate", "Kind" },
                unique: true);
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(name: "BankFinancingInstallmentSmsReminderDispatches");
            migrationBuilder.DropColumn(name: "InstallmentReminderEnabled", table: "TenantSmsSettings");
            migrationBuilder.DropColumn(name: "InstallmentReminderDayBeforeEnabled", table: "TenantSmsSettings");
            migrationBuilder.DropColumn(name: "InstallmentReminderDueDayEnabled", table: "TenantSmsSettings");
            migrationBuilder.DropColumn(name: "InstallmentReminderTime", table: "TenantSmsSettings");
            migrationBuilder.DropColumn(name: "InstallmentReminderMobile", table: "TenantSmsSettings");
            migrationBuilder.DropColumn(name: "InstallmentReminderPatternCode", table: "TenantSmsSettings");
        }
    }
}
