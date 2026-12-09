/*
    گزارش خواندنی حساب‌های قدیمی برای تطبیق با کدینگ جدید
    Database: SQL Server
    Safety: فقط SELECT؛ هیچ INSERT/UPDATE/DELETE/DDL اجرا نمی‌شود.

    قبل از اجرا، مقدار @TenantId را با شناسه شرکت موردنظر جایگزین کنید.
*/

SET NOCOUNT ON;

DECLARE @TenantId int = 1; -- شناسه شرکت را تغییر دهید

IF @TenantId IS NULL OR @TenantId <= 0
    THROW 50001, N'شناسه شرکت معتبر نیست.', 1;

;WITH Ledger AS
(
    SELECT
        tl.TenantId,
        tl.AccountId,
        COUNT_BIG(*) AS LedgerLineCount,
        COUNT(DISTINCT tl.TransactionId) AS TransactionCount,
        SUM(tl.Debit) AS TotalDebit,
        SUM(tl.Credit) AS TotalCredit,
        SUM(CASE WHEN t.IsPosted = 1 THEN CONVERT(bigint, 1) ELSE CONVERT(bigint, 0) END) AS PostedLineCount,
        SUM(CASE WHEN t.IsPosted = 0 THEN CONVERT(bigint, 1) ELSE CONVERT(bigint, 0) END) AS DraftLineCount,
        MIN(t.[Date]) AS FirstTransactionDate,
        MAX(t.[Date]) AS LastTransactionDate,
        COUNT(DISTINCT CASE WHEN t.ReferenceType = N'Invoice' THEN t.ReferenceId END) AS InvoiceReferenceCount,
        COUNT(DISTINCT CASE WHEN t.ReferenceType = N'Payment' THEN t.ReferenceId END) AS PaymentReferenceCount,
        COUNT(DISTINCT CASE WHEN t.ReferenceType = N'Cheque' THEN t.ReferenceId END) AS ChequeReferenceCount
    FROM dbo.TransactionLines AS tl
    INNER JOIN dbo.Transactions AS t
        ON t.Id = tl.TransactionId
       AND t.TenantId = tl.TenantId
       AND t.IsDeleted = 0
    WHERE tl.TenantId = @TenantId
      AND tl.IsDeleted = 0
    GROUP BY tl.TenantId, tl.AccountId
)
SELECT
    a.Id AS AccountId,
    a.Code AS OldCode,
    a.Name AS AccountName,
    a.LevelNumber,
    a.Nature,
    a.AccountType,
    a.IsPostingAllowed,
    a.IsActive,
    a.IsDeleted,
    a.CurrentBalance,
    a.AccountCategoryId,
    ac.Name AS AccountCategoryName,
    a.ParentId,
    parent.Name AS ParentAccountName,

    ISNULL(l.LedgerLineCount, 0) AS LedgerLineCount,
    ISNULL(l.TransactionCount, 0) AS TransactionCount,
    ISNULL(l.TotalDebit, 0) AS TotalDebit,
    ISNULL(l.TotalCredit, 0) AS TotalCredit,
    ISNULL(l.TotalDebit, 0) - ISNULL(l.TotalCredit, 0) AS NetDebitBalance,
    ISNULL(l.PostedLineCount, 0) AS PostedLineCount,
    ISNULL(l.DraftLineCount, 0) AS DraftLineCount,
    l.FirstTransactionDate,
    l.LastTransactionDate,
    ISNULL(l.InvoiceReferenceCount, 0) AS InvoiceReferenceCount,
    ISNULL(l.PaymentReferenceCount, 0) AS PaymentReferenceCount,
    ISNULL(l.ChequeReferenceCount, 0) AS ChequeReferenceCount,

    -- ارجاعات مستقیم ماژول‌ها به حساب؛ علاوه بر گردش دفتر کل
    (SELECT COUNT_BIG(*) FROM dbo.Payments p
      WHERE p.TenantId = @TenantId AND p.IsDeleted = 0 AND p.BankAccountId = a.Id) AS PaymentBankAccountUsageCount,

    (SELECT COUNT_BIG(*) FROM dbo.Cheques c
      WHERE c.TenantId = @TenantId AND c.IsDeleted = 0 AND c.BankAccountId = a.Id) AS ChequeBankAccountUsageCount,

    (SELECT COUNT_BIG(*) FROM dbo.BankAccountTransfers bt
      WHERE bt.TenantId = @TenantId AND bt.IsDeleted = 0
        AND (bt.FromBankAccountId = a.Id OR bt.ToBankAccountId = a.Id)) AS BankTransferUsageCount,

    (SELECT COUNT_BIG(*) FROM dbo.ProjectExpenses pe
      WHERE pe.TenantId = @TenantId AND pe.IsDeleted = 0 AND pe.ExpenseAccountId = a.Id) AS ProjectExpenseAccountUsageCount,

    (SELECT COUNT_BIG(*) FROM dbo.ProjectExpensePayments pep
      WHERE pep.TenantId = @TenantId AND pep.IsDeleted = 0 AND pep.AccountId = a.Id) AS ProjectExpensePaymentUsageCount,

    (SELECT COUNT_BIG(*) FROM dbo.BankFinancingPayments bfp
      WHERE bfp.TenantId = @TenantId AND bfp.IsDeleted = 0 AND bfp.BankAccountId = a.Id) AS FinancingPaymentBankUsageCount,

    (SELECT COUNT_BIG(*) FROM dbo.BankFinancings bf
      WHERE bf.TenantId = @TenantId AND bf.IsDeleted = 0 AND bf.DisbursementAccountId = a.Id) AS FinancingDisbursementAccountUsageCount,

    (SELECT COUNT_BIG(*) FROM dbo.BankFinancings bf
      WHERE bf.TenantId = @TenantId AND bf.IsDeleted = 0 AND bf.LiabilityAccountId = a.Id) AS FinancingLiabilityAccountUsageCount,

    (SELECT COUNT_BIG(*) FROM dbo.BankFinancings bf
      WHERE bf.TenantId = @TenantId AND bf.IsDeleted = 0 AND bf.InterestExpenseAccountId = a.Id) AS FinancingInterestExpenseUsageCount,

    (SELECT COUNT_BIG(*) FROM dbo.BankFinancings bf
      WHERE bf.TenantId = @TenantId AND bf.IsDeleted = 0 AND bf.LateFeeExpenseAccountId = a.Id) AS FinancingLateFeeExpenseUsageCount

FROM dbo.Accounts AS a
LEFT JOIN dbo.AccountCategories AS ac
    ON ac.Id = a.AccountCategoryId
   AND ac.TenantId = a.TenantId
LEFT JOIN dbo.Accounts AS parent
    ON parent.Id = a.ParentId
   AND parent.TenantId = a.TenantId
LEFT JOIN Ledger AS l
    ON l.TenantId = a.TenantId
   AND l.AccountId = a.Id
WHERE a.TenantId = @TenantId
  AND a.LevelNumber = 0
ORDER BY a.IsDeleted, a.Name, a.Id;

-- جزئیات گردش حساب‌های قدیمی برای ردیابی اسناد و کنترل نمونه‌ای
SELECT
    a.Id AS AccountId,
    a.Name AS AccountName,
    tl.Id AS TransactionLineId,
    t.Id AS TransactionId,
    t.Number AS TransactionNumber,
    t.[Date] AS TransactionDate,
    t.IsPosted,
    t.TransactionType,
    t.ReferenceType,
    t.ReferenceId,
    t.Description AS TransactionDescription,
    tl.LineNumber,
    tl.Debit,
    tl.Credit,
    tl.ContactId,
    tl.Description AS LineDescription
FROM dbo.Accounts AS a
INNER JOIN dbo.TransactionLines AS tl
    ON tl.AccountId = a.Id
   AND tl.TenantId = a.TenantId
   AND tl.IsDeleted = 0
INNER JOIN dbo.Transactions AS t
    ON t.Id = tl.TransactionId
   AND t.TenantId = tl.TenantId
   AND t.IsDeleted = 0
WHERE a.TenantId = @TenantId
  AND a.LevelNumber = 0
ORDER BY a.Name, t.[Date], t.Number, tl.LineNumber;
