using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MyFirstCoreApp.Infrastructure.Migrations;

public partial class AddDynamicDashboardWidgets : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "DashboardWidgetDefinitions",
            columns: table => new
            {
                Id = table.Column<int>(type: "int", nullable: false).Annotation("SqlServer:Identity", "1, 1"),
                Key = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                Title = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                Icon = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                OutputType = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                DefaultSize = table.Column<string>(type: "nvarchar(10)", maxLength: 10, nullable: false),
                RequiredPermission = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                SortOrder = table.Column<int>(type: "int", nullable: false),
                IsActive = table.Column<bool>(type: "bit", nullable: false),
                CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                CreatedBy = table.Column<string>(type: "nvarchar(max)", nullable: true),
                UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                UpdatedBy = table.Column<string>(type: "nvarchar(max)", nullable: true),
                IsDeleted = table.Column<bool>(type: "bit", nullable: false),
                DeletedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                DeletedBy = table.Column<string>(type: "nvarchar(max)", nullable: true)
            },
            constraints: table => table.PrimaryKey("PK_DashboardWidgetDefinitions", x => x.Id));

        migrationBuilder.CreateTable(
            name: "TenantDashboardWidgets",
            columns: table => new
            {
                Id = table.Column<int>(type: "int", nullable: false).Annotation("SqlServer:Identity", "1, 1"),
                TenantId = table.Column<int>(type: "int", nullable: false),
                WidgetDefinitionId = table.Column<int>(type: "int", nullable: false),
                TitleOverride = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                IconOverride = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                OutputTypeOverride = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: true),
                Size = table.Column<string>(type: "nvarchar(10)", maxLength: 10, nullable: false),
                SortOrder = table.Column<int>(type: "int", nullable: false),
                IsEnabled = table.Column<bool>(type: "bit", nullable: false),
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
                table.PrimaryKey("PK_TenantDashboardWidgets", x => x.Id);
                table.ForeignKey(
                    name: "FK_TenantDashboardWidgets_DashboardWidgetDefinitions_WidgetDefinitionId",
                    column: x => x.WidgetDefinitionId,
                    principalTable: "DashboardWidgetDefinitions",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex(
            name: "IX_DashboardWidgetDefinitions_Key",
            table: "DashboardWidgetDefinitions",
            column: "Key",
            unique: true);
        migrationBuilder.CreateIndex(
            name: "IX_TenantDashboardWidgets_TenantId_WidgetDefinitionId",
            table: "TenantDashboardWidgets",
            columns: new[] { "TenantId", "WidgetDefinitionId" },
            unique: true);
        migrationBuilder.CreateIndex(
            name: "IX_TenantDashboardWidgets_TenantId_SortOrder",
            table: "TenantDashboardWidgets",
            columns: new[] { "TenantId", "SortOrder" });
        migrationBuilder.CreateIndex(
            name: "IX_TenantDashboardWidgets_WidgetDefinitionId",
            table: "TenantDashboardWidgets",
            column: "WidgetDefinitionId");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(name: "TenantDashboardWidgets");
        migrationBuilder.DropTable(name: "DashboardWidgetDefinitions");
    }
}
