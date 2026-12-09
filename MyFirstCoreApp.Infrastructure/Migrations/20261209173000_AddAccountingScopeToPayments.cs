using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using MyFirstCoreApp.Infrastructure.Persistence;

#nullable disable

namespace MyFirstCoreApp.Infrastructure.Migrations;

[DbContext(typeof(ApplicationDbContext))]
[Migration("20261209173000_AddAccountingScopeToPayments")]
public partial class AddAccountingScopeToPayments : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<int>(
            name: "AccountingScope",
            table: "Payments",
            type: "int",
            nullable: false,
            defaultValue: 0);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "AccountingScope",
            table: "Payments");
    }
}
