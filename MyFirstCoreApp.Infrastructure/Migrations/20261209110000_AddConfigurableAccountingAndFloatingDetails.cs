using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Infrastructure;
using MyFirstCoreApp.Infrastructure.Persistence;

#nullable disable

namespace MyFirstCoreApp.Infrastructure.Migrations;

[DbContext(typeof(ApplicationDbContext))]
[Migration("20261209110000_AddConfigurableAccountingAndFloatingDetails")]
public partial class AddConfigurableAccountingAndFloatingDetails : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<int>(
            name: "LevelNumber", table: "Accounts", type: "int", nullable: false, defaultValue: 0);
        migrationBuilder.AddColumn<int>(
            name: "Nature", table: "Accounts", type: "int", nullable: false, defaultValue: 3);
        migrationBuilder.AddColumn<bool>(
            name: "IsPostingAllowed", table: "Accounts", type: "bit", nullable: false, defaultValue: true);

        migrationBuilder.CreateIndex(
            name: "IX_Accounts_TenantId_Code_Chart",
            table: "Accounts",
            columns: new[] { "TenantId", "Code" },
            unique: true,
            filter: "[LevelNumber] > 0 AND [IsDeleted] = 0 AND [Code] IS NOT NULL");

        migrationBuilder.CreateTable(
            name: "AccountCodingSettings",
            columns: table => new
            {
                Id = table.Column<int>(type: "int", nullable: false).Annotation("SqlServer:Identity", "1, 1"),
                AutoGenerateCodes = table.Column<bool>(type: "bit", nullable: false),
                AllowManualCodeEdit = table.Column<bool>(type: "bit", nullable: false),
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
                table.PrimaryKey("PK_AccountCodingSettings", x => x.Id);
                table.ForeignKey("FK_AccountCodingSettings_Tenants_TenantId", x => x.TenantId, "Tenants", "Id", onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "AuxiliaryDimensions",
            columns: table => new
            {
                Id = table.Column<int>(type: "int", nullable: false).Annotation("SqlServer:Identity", "1, 1"),
                Code = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                Name = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: false),
                IsRequired = table.Column<bool>(type: "bit", nullable: false),
                IsActive = table.Column<bool>(type: "bit", nullable: false),
                SortOrder = table.Column<int>(type: "int", nullable: false),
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
                table.PrimaryKey("PK_AuxiliaryDimensions", x => x.Id);
                table.ForeignKey("FK_AuxiliaryDimensions_Tenants_TenantId", x => x.TenantId, "Tenants", "Id", onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "AccountCodingLevels",
            columns: table => new
            {
                Id = table.Column<int>(type: "int", nullable: false).Annotation("SqlServer:Identity", "1, 1"),
                AccountCodingSettingId = table.Column<int>(type: "int", nullable: false),
                LevelNumber = table.Column<int>(type: "int", nullable: false),
                Title = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                CodeLength = table.Column<int>(type: "int", nullable: false),
                IsPostingAllowedByDefault = table.Column<bool>(type: "bit", nullable: false),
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
                table.PrimaryKey("PK_AccountCodingLevels", x => x.Id);
                table.ForeignKey("FK_AccountCodingLevels_AccountCodingSettings_AccountCodingSettingId", x => x.AccountCodingSettingId, "AccountCodingSettings", "Id", onDelete: ReferentialAction.Cascade);
                table.ForeignKey("FK_AccountCodingLevels_Tenants_TenantId", x => x.TenantId, "Tenants", "Id", onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "AuxiliaryDimensionValues",
            columns: table => new
            {
                Id = table.Column<int>(type: "int", nullable: false).Annotation("SqlServer:Identity", "1, 1"),
                AuxiliaryDimensionId = table.Column<int>(type: "int", nullable: false),
                Code = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                Name = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                ReferenceType = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: true),
                ReferenceId = table.Column<int>(type: "int", nullable: true),
                IsActive = table.Column<bool>(type: "bit", nullable: false),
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
                table.PrimaryKey("PK_AuxiliaryDimensionValues", x => x.Id);
                table.ForeignKey("FK_AuxiliaryDimensionValues_AuxiliaryDimensions_AuxiliaryDimensionId", x => x.AuxiliaryDimensionId, "AuxiliaryDimensions", "Id", onDelete: ReferentialAction.Restrict);
                table.ForeignKey("FK_AuxiliaryDimensionValues_Tenants_TenantId", x => x.TenantId, "Tenants", "Id", onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "TransactionLineAuxiliaries",
            columns: table => new
            {
                Id = table.Column<int>(type: "int", nullable: false).Annotation("SqlServer:Identity", "1, 1"),
                TransactionLineId = table.Column<int>(type: "int", nullable: false),
                AuxiliaryDimensionId = table.Column<int>(type: "int", nullable: false),
                AuxiliaryDimensionValueId = table.Column<int>(type: "int", nullable: false),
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
                table.PrimaryKey("PK_TransactionLineAuxiliaries", x => x.Id);
                table.ForeignKey("FK_TransactionLineAuxiliaries_TransactionLines_TransactionLineId", x => x.TransactionLineId, "TransactionLines", "Id", onDelete: ReferentialAction.Cascade);
                table.ForeignKey("FK_TransactionLineAuxiliaries_AuxiliaryDimensions_AuxiliaryDimensionId", x => x.AuxiliaryDimensionId, "AuxiliaryDimensions", "Id", onDelete: ReferentialAction.Restrict);
                table.ForeignKey("FK_TransactionLineAuxiliaries_AuxiliaryDimensionValues_AuxiliaryDimensionValueId", x => x.AuxiliaryDimensionValueId, "AuxiliaryDimensionValues", "Id", onDelete: ReferentialAction.Restrict);
                table.ForeignKey("FK_TransactionLineAuxiliaries_Tenants_TenantId", x => x.TenantId, "Tenants", "Id", onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex("IX_AccountCodingSettings_TenantId", "AccountCodingSettings", "TenantId", unique: true);
        migrationBuilder.CreateIndex("IX_AccountCodingLevels_AccountCodingSettingId", "AccountCodingLevels", "AccountCodingSettingId");
        migrationBuilder.CreateIndex("IX_AccountCodingLevels_TenantId_LevelNumber", "AccountCodingLevels", new[] { "TenantId", "LevelNumber" }, unique: true, filter: "[IsDeleted] = 0");
        migrationBuilder.CreateIndex("IX_AuxiliaryDimensions_TenantId_Code", "AuxiliaryDimensions", new[] { "TenantId", "Code" }, unique: true, filter: "[IsDeleted] = 0");
        migrationBuilder.CreateIndex("IX_AuxiliaryDimensionValues_AuxiliaryDimensionId", "AuxiliaryDimensionValues", "AuxiliaryDimensionId");
        migrationBuilder.CreateIndex("IX_AuxiliaryDimensionValues_TenantId", "AuxiliaryDimensionValues", "TenantId");
        migrationBuilder.CreateIndex("IX_AuxiliaryDimensionValues_TenantId_AuxiliaryDimensionId_Code", "AuxiliaryDimensionValues", new[] { "TenantId", "AuxiliaryDimensionId", "Code" }, unique: true, filter: "[IsDeleted] = 0");
        migrationBuilder.CreateIndex("IX_TransactionLineAuxiliaries_TransactionLineId", "TransactionLineAuxiliaries", "TransactionLineId");
        migrationBuilder.CreateIndex("IX_TransactionLineAuxiliaries_AuxiliaryDimensionId", "TransactionLineAuxiliaries", "AuxiliaryDimensionId");
        migrationBuilder.CreateIndex("IX_TransactionLineAuxiliaries_AuxiliaryDimensionValueId", "TransactionLineAuxiliaries", "AuxiliaryDimensionValueId");
        migrationBuilder.CreateIndex("IX_TransactionLineAuxiliaries_TenantId", "TransactionLineAuxiliaries", "TenantId");
        migrationBuilder.CreateIndex("IX_TransactionLineAuxiliaries_TenantId_TransactionLineId_AuxiliaryDimensionId", "TransactionLineAuxiliaries", new[] { "TenantId", "TransactionLineId", "AuxiliaryDimensionId" }, unique: true);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(name: "AccountCodingLevels");
        migrationBuilder.DropTable(name: "TransactionLineAuxiliaries");
        migrationBuilder.DropTable(name: "AuxiliaryDimensionValues");
        migrationBuilder.DropTable(name: "AccountCodingSettings");
        migrationBuilder.DropTable(name: "AuxiliaryDimensions");

        migrationBuilder.DropIndex(name: "IX_Accounts_TenantId_Code_Chart", table: "Accounts");
        migrationBuilder.DropColumn(name: "LevelNumber", table: "Accounts");
        migrationBuilder.DropColumn(name: "Nature", table: "Accounts");
        migrationBuilder.DropColumn(name: "IsPostingAllowed", table: "Accounts");
    }
}
