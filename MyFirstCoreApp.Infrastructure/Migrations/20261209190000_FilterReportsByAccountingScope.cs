using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using MyFirstCoreApp.Infrastructure.Persistence;
using MyFirstCoreApp.Infrastructure.Persistence.Sql;

#nullable disable

namespace MyFirstCoreApp.Infrastructure.Migrations;

[DbContext(typeof(ApplicationDbContext))]
[Migration("20261209190000_FilterReportsByAccountingScope")]
public partial class FilterReportsByAccountingScope : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(ReportSqlScripts.Read("usp_Report_Ledger"));
        migrationBuilder.Sql(ReportSqlScripts.Read("usp_Report_Detailed"));
        migrationBuilder.Sql(ReportSqlScripts.Read("usp_Report_Contact"));
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        // Stored procedures are application infrastructure; retaining the latest compatible
        // definitions is safer than dropping procedures owned by the earlier report migration.
    }
}
