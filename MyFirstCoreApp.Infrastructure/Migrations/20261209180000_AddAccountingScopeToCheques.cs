using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using MyFirstCoreApp.Infrastructure.Persistence;

#nullable disable

namespace MyFirstCoreApp.Infrastructure.Migrations;

[DbContext(typeof(ApplicationDbContext))]
[Migration("20261209180000_AddAccountingScopeToCheques")]
public partial class AddAccountingScopeToCheques : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<int>(
            name: "AccountingScope",
            table: "Cheques",
            type: "int",
            nullable: false,
            defaultValue: 0);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "AccountingScope",
            table: "Cheques");
    }
}
