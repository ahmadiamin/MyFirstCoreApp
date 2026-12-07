using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using MyFirstCoreApp.Infrastructure.Persistence;

#nullable disable

namespace MyFirstCoreApp.Infrastructure.Migrations;

[DbContext(typeof(ApplicationDbContext))]
[Migration("20261207110000_AddDashboardWidgetConfiguration")]
public partial class AddDashboardWidgetConfiguration : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "ConfigurationJson",
            table: "TenantDashboardWidgets",
            type: "nvarchar(max)",
            nullable: true);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "ConfigurationJson",
            table: "TenantDashboardWidgets");
    }
}
