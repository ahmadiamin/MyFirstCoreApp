/*
 Dynamic dashboard schema and seed data. SQL Server.
 Run once after taking a database backup. Idempotent; no business data is modified.
*/
SET XACT_ABORT ON;
BEGIN TRANSACTION;

IF OBJECT_ID(N'dbo.DashboardWidgetDefinitions', N'U') IS NULL
BEGIN
 CREATE TABLE dbo.DashboardWidgetDefinitions(
  Id int IDENTITY(1,1) NOT NULL CONSTRAINT PK_DashboardWidgetDefinitions PRIMARY KEY,
  [Key] nvarchar(100) NOT NULL, Title nvarchar(200) NOT NULL, Icon nvarchar(100) NOT NULL,
  OutputType nvarchar(30) NOT NULL, DefaultSize nvarchar(10) NOT NULL,
  RequiredPermission nvarchar(100) NULL, SortOrder int NOT NULL,
  IsActive bit NOT NULL CONSTRAINT DF_DashboardWidgetDefinitions_IsActive DEFAULT(1),
  CreatedAt datetime2 NOT NULL CONSTRAINT DF_DashboardWidgetDefinitions_CreatedAt DEFAULT(SYSUTCDATETIME()),
  CreatedBy nvarchar(max) NULL, UpdatedAt datetime2 NULL, UpdatedBy nvarchar(max) NULL,
  IsDeleted bit NOT NULL CONSTRAINT DF_DashboardWidgetDefinitions_IsDeleted DEFAULT(0),
  DeletedAt datetime2 NULL, DeletedBy nvarchar(max) NULL
 );
 CREATE UNIQUE INDEX IX_DashboardWidgetDefinitions_Key ON dbo.DashboardWidgetDefinitions([Key]);
END;

IF OBJECT_ID(N'dbo.TenantDashboardWidgets', N'U') IS NULL
BEGIN
 CREATE TABLE dbo.TenantDashboardWidgets(
  Id int IDENTITY(1,1) NOT NULL CONSTRAINT PK_TenantDashboardWidgets PRIMARY KEY,
  TenantId int NOT NULL, WidgetDefinitionId int NOT NULL,
  TitleOverride nvarchar(200) NULL, IconOverride nvarchar(100) NULL, OutputTypeOverride nvarchar(30) NULL,
  Size nvarchar(10) NOT NULL, SortOrder int NOT NULL,
  IsEnabled bit NOT NULL CONSTRAINT DF_TenantDashboardWidgets_IsEnabled DEFAULT(1),
  CreatedAt datetime2 NOT NULL CONSTRAINT DF_TenantDashboardWidgets_CreatedAt DEFAULT(SYSUTCDATETIME()),
  CreatedBy nvarchar(max) NULL, UpdatedAt datetime2 NULL, UpdatedBy nvarchar(max) NULL,
  IsDeleted bit NOT NULL CONSTRAINT DF_TenantDashboardWidgets_IsDeleted DEFAULT(0),
  DeletedAt datetime2 NULL, DeletedBy nvarchar(max) NULL,
  CONSTRAINT FK_TenantDashboardWidgets_DashboardWidgetDefinitions_WidgetDefinitionId
   FOREIGN KEY(WidgetDefinitionId) REFERENCES dbo.DashboardWidgetDefinitions(Id)
 );
 CREATE UNIQUE INDEX IX_TenantDashboardWidgets_TenantId_WidgetDefinitionId
  ON dbo.TenantDashboardWidgets(TenantId,WidgetDefinitionId);
 CREATE INDEX IX_TenantDashboardWidgets_TenantId_SortOrder
  ON dbo.TenantDashboardWidgets(TenantId,SortOrder);
 CREATE INDEX IX_TenantDashboardWidgets_WidgetDefinitionId
  ON dbo.TenantDashboardWidgets(WidgetDefinitionId);
END;

DECLARE @W TABLE([Key] nvarchar(100),Title nvarchar(200),Icon nvarchar(100),OutputType nvarchar(30),DefaultSize nvarchar(10),RequiredPermission nvarchar(100),SortOrder int);
INSERT INTO @W VALUES
(N'bank-financing-summary',N'خلاصه تسهیلات بانکی',N'fa-solid fa-landmark',N'Kpi',N'md',N'BankFinancing.Report.View',10),
(N'cheques-summary',N'خلاصه چک',N'fa-solid fa-money-check-dollar',N'Kpi',N'md',N'Cheque.View',20),
(N'projects-summary',N'خلاصه پروژه‌ها',N'fa-solid fa-diagram-project',N'Mixed',N'md',N'Project.Report.View',30),
(N'finance-summary',N'خلاصه مالی',N'fa-solid fa-wallet',N'Kpi',N'full',N'Report.Ledger',40),
(N'invoices-summary',N'خلاصه فاکتورها',N'fa-solid fa-file-invoice',N'Kpi',N'full',N'Invoice.View',50),
(N'cheques-due',N'چک‌های سررسید',N'fa-solid fa-calendar-check',N'Table',N'full',N'Cheque.View',60),
(N'balances-summary',N'بدهکاران و بستانکاران',N'fa-solid fa-scale-balanced',N'Table',N'md',N'Report.Ledger',70),
(N'monthly-flow',N'جریان ماهانه',N'fa-solid fa-chart-line',N'Chart',N'full',N'Report.Ledger',80),
(N'monthly-obligations',N'تعهدات ماهانه',N'fa-solid fa-calendar-days',N'Table',N'full',NULL,90),
(N'accounting-counters',N'شمارنده‌های حسابداری',N'fa-solid fa-chart-column',N'Kpi',N'full',NULL,100),
(N'system-stats',N'آمار سیستم',N'fa-solid fa-users-gear',N'Kpi',N'full',N'User.View',110);

MERGE dbo.DashboardWidgetDefinitions AS T USING @W AS S ON T.[Key]=S.[Key]
WHEN MATCHED THEN UPDATE SET Title=S.Title,Icon=S.Icon,OutputType=S.OutputType,DefaultSize=S.DefaultSize,
 RequiredPermission=S.RequiredPermission,SortOrder=S.SortOrder,IsActive=1,IsDeleted=0
WHEN NOT MATCHED THEN INSERT([Key],Title,Icon,OutputType,DefaultSize,RequiredPermission,SortOrder,IsActive,CreatedAt,IsDeleted)
 VALUES(S.[Key],S.Title,S.Icon,S.OutputType,S.DefaultSize,S.RequiredPermission,S.SortOrder,1,SYSUTCDATETIME(),0);

INSERT dbo.TenantDashboardWidgets(TenantId,WidgetDefinitionId,Size,SortOrder,IsEnabled,CreatedAt,IsDeleted)
SELECT t.Id,d.Id,d.DefaultSize,d.SortOrder,1,SYSUTCDATETIME(),0
FROM dbo.Tenants t CROSS JOIN dbo.DashboardWidgetDefinitions d
WHERE t.IsActive=1 AND d.IsActive=1
AND NOT EXISTS(SELECT 1 FROM dbo.TenantDashboardWidgets x WHERE x.TenantId=t.Id AND x.WidgetDefinitionId=d.Id);

IF OBJECT_ID(N'dbo.__EFMigrationsHistory', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.__EFMigrationsHistory
    (
        MigrationId nvarchar(150) NOT NULL CONSTRAINT PK___EFMigrationsHistory PRIMARY KEY,
        ProductVersion nvarchar(32) NOT NULL
    );
END;

IF NOT EXISTS (SELECT 1 FROM dbo.__EFMigrationsHistory WHERE MigrationId = N'20261202150000_AddDynamicDashboardWidgets')
    INSERT INTO dbo.__EFMigrationsHistory(MigrationId, ProductVersion)
    VALUES (N'20261202150000_AddDynamicDashboardWidgets', N'9.0.0');

COMMIT TRANSACTION;

SELECT d.[Key],d.Title,d.OutputType,d.DefaultSize,COUNT(tw.Id) AS TenantConfigurations
FROM dbo.DashboardWidgetDefinitions d LEFT JOIN dbo.TenantDashboardWidgets tw ON tw.WidgetDefinitionId=d.Id
GROUP BY d.[Key],d.Title,d.OutputType,d.DefaultSize,d.SortOrder ORDER BY d.SortOrder;
