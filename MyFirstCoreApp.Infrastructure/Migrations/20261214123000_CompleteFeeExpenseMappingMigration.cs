using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using MyFirstCoreApp.Infrastructure.Persistence;

#nullable disable

namespace MyFirstCoreApp.Infrastructure.Migrations;

[DbContext(typeof(ApplicationDbContext))]
[Migration("20261214123000_CompleteFeeExpenseMappingMigration")]
public partial class CompleteFeeExpenseMappingMigration : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        // نسخه اول فقط حساب‌های فعال و قابل ثبت را منتقل می‌کرد؛ این مرحله سایر ارجاعات
        // همان شرکت را نیز حفظ می‌کند تا حساب غیرفعال در مهاجرت بی‌صدا گم نشود.
        migrationBuilder.Sql(@"
INSERT INTO SystemAccountMappings
    ([Key], AccountId, TenantId, CreatedAt, IsDeleted)
SELECT
    fee.[Key], account.Id, setting.TenantId, SYSUTCDATETIME(), 0
FROM TenantPaymentSettings setting
CROSS APPLY (VALUES
    (16, setting.CashFeeExpenseAccountId),
    (17, setting.BankTransferFeeExpenseAccountId),
    (18, setting.CardFeeExpenseAccountId),
    (19, setting.PosFeeExpenseAccountId),
    (20, setting.InternetFeeExpenseAccountId),
    (21, setting.OtherFeeExpenseAccountId)
) fee([Key], AccountId)
INNER JOIN Accounts account
    ON account.Id = fee.AccountId
   AND account.TenantId = setting.TenantId
WHERE setting.IsDeleted = 0
  AND fee.AccountId IS NOT NULL
  AND account.IsDeleted = 0
  AND NOT EXISTS (
      SELECT 1 FROM SystemAccountMappings existing
      WHERE existing.TenantId = setting.TenantId
        AND existing.[Key] = fee.[Key]
        AND existing.IsDeleted = 0
  );

-- بعد از ایجاد نگاشت، ستون‌های قدیمی دیگر منبع تنظیمات نیستند.
UPDATE setting SET
    CashFeeExpenseAccountId = CASE WHEN EXISTS (SELECT 1 FROM SystemAccountMappings m WHERE m.TenantId = setting.TenantId AND m.[Key] = 16 AND m.IsDeleted = 0) THEN NULL ELSE CashFeeExpenseAccountId END,
    BankTransferFeeExpenseAccountId = CASE WHEN EXISTS (SELECT 1 FROM SystemAccountMappings m WHERE m.TenantId = setting.TenantId AND m.[Key] = 17 AND m.IsDeleted = 0) THEN NULL ELSE BankTransferFeeExpenseAccountId END,
    CardFeeExpenseAccountId = CASE WHEN EXISTS (SELECT 1 FROM SystemAccountMappings m WHERE m.TenantId = setting.TenantId AND m.[Key] = 18 AND m.IsDeleted = 0) THEN NULL ELSE CardFeeExpenseAccountId END,
    PosFeeExpenseAccountId = CASE WHEN EXISTS (SELECT 1 FROM SystemAccountMappings m WHERE m.TenantId = setting.TenantId AND m.[Key] = 19 AND m.IsDeleted = 0) THEN NULL ELSE PosFeeExpenseAccountId END,
    InternetFeeExpenseAccountId = CASE WHEN EXISTS (SELECT 1 FROM SystemAccountMappings m WHERE m.TenantId = setting.TenantId AND m.[Key] = 20 AND m.IsDeleted = 0) THEN NULL ELSE InternetFeeExpenseAccountId END,
    OtherFeeExpenseAccountId = CASE WHEN EXISTS (SELECT 1 FROM SystemAccountMappings m WHERE m.TenantId = setting.TenantId AND m.[Key] = 21 AND m.IsDeleted = 0) THEN NULL ELSE OtherFeeExpenseAccountId END
FROM TenantPaymentSettings AS setting
WHERE setting.IsDeleted = 0;
");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        // اگر برای شرکتی هنوز تنظیمات پرداختی ساخته نشده باشد، برای rollback
        // یک رکورد سازگار می‌سازیم تا نگاشت‌های جدید از بین نروند.
        migrationBuilder.Sql(@"
INSERT INTO TenantPaymentSettings
    (TenantId, DefaultOutgoingPaymentMethod, CreatedAt, IsDeleted,
     CashFeeExpenseAccountId, BankTransferFeeExpenseAccountId, CardFeeExpenseAccountId,
     PosFeeExpenseAccountId, InternetFeeExpenseAccountId, OtherFeeExpenseAccountId)
SELECT
    m.TenantId, 5, SYSUTCDATETIME(), 0,
    MAX(CASE WHEN m.[Key] = 16 THEN m.AccountId END),
    MAX(CASE WHEN m.[Key] = 17 THEN m.AccountId END),
    MAX(CASE WHEN m.[Key] = 18 THEN m.AccountId END),
    MAX(CASE WHEN m.[Key] = 19 THEN m.AccountId END),
    MAX(CASE WHEN m.[Key] = 20 THEN m.AccountId END),
    MAX(CASE WHEN m.[Key] = 21 THEN m.AccountId END)
FROM SystemAccountMappings m
WHERE m.[Key] BETWEEN 16 AND 21 AND m.IsDeleted = 0
  AND NOT EXISTS (
      SELECT 1 FROM TenantPaymentSettings setting
      WHERE setting.TenantId = m.TenantId AND setting.IsDeleted = 0
  )
GROUP BY m.TenantId;

UPDATE setting SET
    CashFeeExpenseAccountId = COALESCE((SELECT TOP 1 m.AccountId FROM SystemAccountMappings m WHERE m.TenantId = setting.TenantId AND m.[Key] = 16 AND m.IsDeleted = 0), CashFeeExpenseAccountId),
    BankTransferFeeExpenseAccountId = COALESCE((SELECT TOP 1 m.AccountId FROM SystemAccountMappings m WHERE m.TenantId = setting.TenantId AND m.[Key] = 17 AND m.IsDeleted = 0), BankTransferFeeExpenseAccountId),
    CardFeeExpenseAccountId = COALESCE((SELECT TOP 1 m.AccountId FROM SystemAccountMappings m WHERE m.TenantId = setting.TenantId AND m.[Key] = 18 AND m.IsDeleted = 0), CardFeeExpenseAccountId),
    PosFeeExpenseAccountId = COALESCE((SELECT TOP 1 m.AccountId FROM SystemAccountMappings m WHERE m.TenantId = setting.TenantId AND m.[Key] = 19 AND m.IsDeleted = 0), PosFeeExpenseAccountId),
    InternetFeeExpenseAccountId = COALESCE((SELECT TOP 1 m.AccountId FROM SystemAccountMappings m WHERE m.TenantId = setting.TenantId AND m.[Key] = 20 AND m.IsDeleted = 0), InternetFeeExpenseAccountId),
    OtherFeeExpenseAccountId = COALESCE((SELECT TOP 1 m.AccountId FROM SystemAccountMappings m WHERE m.TenantId = setting.TenantId AND m.[Key] = 21 AND m.IsDeleted = 0), OtherFeeExpenseAccountId)
FROM TenantPaymentSettings AS setting
WHERE setting.IsDeleted = 0;
");
    }
}
