-- ==============================================================================================
-- ERP 2026 Platform - Purge All Transactional Data (اسكريبت مسح جميع الحركات)
-- Target Environment: Microsoft SQL Server 2022+ / Azure SQL Database
-- Description:
--   يقوم هذا الاسكريبت بمسح وتصفير كافة الحركات والعمليات المالية والمستندية والمخزنية
--   (المبيعات، المشتريات، المخازن، الشحنات وتوزيع التكاليف، السندات، الشيكات، القيود، فروق العملة،
--    حركات الإهلاك، وتكاليف المخزون) دون المساس بالبيانات الأساسية (Master Data).
--
-- Preserved Master Data (البيانات الأساسية المحفوظة بالكامل ولا يتم المساس بها):
--   - دليل الحسابات (GLAccounts, AccountPermissions)
--   - الشركات والفروع (Companies, Branches, UserBranches)
--   - السنوات والفترات المالية (FiscalYears, FiscalPeriods)
--   - العملاء والموردين وتصنيفاتهم (Customers, CustomerCategories, Vendors, VendorCategories, PartyGroups)
--   - الأصناف والمجموعات والوحدات والضرائب (Items, ItemGroups, Units, ItemUnits, TaxRates)
--   - المستودعات والمخازن (Warehouses)
--   - البنوك والعملات وأسعار الصرف ومراكز التكلفة (Banks, Currencies, CurrencyDailyRates, CostCenters)
--   - أنواع الحركات والمستندات وإعداداتها (TransactionTypes, TransactionTypeConversions, DocumentAdjustments, etc.)
--   - المستخدمين والأدوار والصلاحيات (AspNetUsers, AspNetRoles, Permissions, etc.)
--   - سلاسل الترقيم للبيانات الأساسية (CodeSequences للعملاء والموردين والأصناف والفروع...)
-- ==============================================================================================

SET NOCOUNT ON;
SET XACT_ABORT ON;

PRINT N'==============================================================================';
PRINT N'              ERP 2026 - PURGE ALL TRANSACTIONS (مسح كل الحركات)             ';
PRINT N'==============================================================================';
PRINT N'Database Target : ' + DB_NAME();
PRINT N'Server Name     : ' + @@SERVERNAME;
PRINT N'Execution Date  : ' + CONVERT(NVARCHAR(30), GETDATE(), 120);
PRINT N'------------------------------------------------------------------------------';

BEGIN TRY
    BEGIN TRANSACTION;

    DECLARE @Tables TABLE (
        Seq INT IDENTITY(1,1),
        TableName SYSNAME NOT NULL,
        HasIdentity BIT NOT NULL DEFAULT 1
    );

    -- Ordered child-first for clean deletion
    INSERT INTO @Tables (TableName, HasIdentity) VALUES
        -- 1. Import Shipments & Landed Cost Allocations
        (N'LandedCostAllocationDetails', 1),
        (N'LandedCostAllocationLines',   1),
        (N'LandedCostAllocations',       1),
        (N'ImportShipmentExpenses',      1),
        (N'ImportShipmentReceipts',      1),
        (N'ImportShipmentPurchaseOrders',1),
        (N'ImportShipments',             1),

        -- 2. Documents, Invoices, Inventory & Serials
        (N'DocumentAdjustmentLines',     1),
        (N'DocumentLineSerials',         1),
        (N'DocumentLineLinks',           1),
        (N'DocumentConversionLinks',     1),
        (N'DocumentLines',               1),
        (N'DocumentHeaders',             1),
        (N'ItemSerialMovements',         1),
        (N'ItemSerialNumbers',           1),

        -- 3. Inventory Costing & COGS
        (N'CostAdjustmentRecords',       1),
        (N'ItemCostHistories',           1),
        (N'ItemWarehouseCosts',          1),

        -- 4. Cheque Lifecycle
        (N'ChequeHistories',             1),
        (N'ChequeReturns',               1),
        (N'ChequeCollections',           1),
        (N'ChequeDepositLines',          1),
        (N'ChequeDeposits',              1),
        (N'Cheques',                     1),

        -- 5. Cash & Bank Vouchers
        (N'VoucherLines',                1),
        (N'VoucherHeaders',              1),

        -- 6. Foreign Currency Revaluations (فروق العملة)
        (N'RevaluationLines',            1),
        (N'RevaluationHeaders',          1),

        -- 7. Fixed Assets Transactions & Depreciation
        (N'AssetDepreciationHistories',  1),
        (N'AssetDepreciationRuns',       1),
        (N'AssetTransactions',           1),

        -- 8. General Ledger Journal Entries
        (N'JournalEntryLines',           1),
        (N'JournalEntryHeaders',         1),

        -- 9. Audit Trail
        (N'AuditLogs',                   1);

    DECLARE @tbl SYSNAME;
    DECLARE @sql NVARCHAR(MAX);
    DECLARE @cnt INT;
    DECLARE @PreCounts TABLE (TableName SYSNAME, PreCount INT);

    PRINT N'[1/5] Checking Pre-Cleanup Counts & Disabling Constraints...';

    DECLARE cur_pre CURSOR LOCAL FAST_FORWARD FOR
        SELECT TableName FROM @Tables ORDER BY Seq;
    OPEN cur_pre;
    FETCH NEXT FROM cur_pre INTO @tbl;
    WHILE @@FETCH_STATUS = 0
    BEGIN
        IF OBJECT_ID(QUOTENAME(@tbl), N'U') IS NOT NULL
        BEGIN
            SET @sql = N'SELECT @c = COUNT(*) FROM ' + QUOTENAME(@tbl) + N';';
            EXEC sp_executesql @sql, N'@c INT OUTPUT', @c = @cnt OUTPUT;
            INSERT INTO @PreCounts (TableName, PreCount) VALUES (@tbl, @cnt);
            IF @cnt > 0
                PRINT N'  -> ' + @tbl + N' : ' + CAST(@cnt AS NVARCHAR(20));

            SET @sql = N'ALTER TABLE ' + QUOTENAME(@tbl) + N' NOCHECK CONSTRAINT ALL;';
            EXEC sp_executesql @sql;
        END
        FETCH NEXT FROM cur_pre INTO @tbl;
    END
    CLOSE cur_pre;
    DEALLOCATE cur_pre;

    PRINT N'------------------------------------------------------------------------------';
    PRINT N'[2/5] Breaking Circular JournalEntry / Revaluation References...';

    IF OBJECT_ID(N'[DocumentHeaders]', N'U') IS NOT NULL AND COL_LENGTH(N'DocumentHeaders', N'JournalEntryHeaderId') IS NOT NULL
        EXEC(N'UPDATE [DocumentHeaders] SET [JournalEntryHeaderId] = NULL WHERE [JournalEntryHeaderId] IS NOT NULL;');
    IF OBJECT_ID(N'[VoucherHeaders]', N'U') IS NOT NULL AND COL_LENGTH(N'VoucherHeaders', N'JournalEntryHeaderId') IS NOT NULL
        EXEC(N'UPDATE [VoucherHeaders] SET [JournalEntryHeaderId] = NULL WHERE [JournalEntryHeaderId] IS NOT NULL;');
    IF OBJECT_ID(N'[RevaluationHeaders]', N'U') IS NOT NULL
    BEGIN
        IF COL_LENGTH(N'RevaluationHeaders', N'JournalEntryHeaderId') IS NOT NULL
            EXEC(N'UPDATE [RevaluationHeaders] SET [JournalEntryHeaderId] = NULL WHERE [JournalEntryHeaderId] IS NOT NULL;');
        IF COL_LENGTH(N'RevaluationHeaders', N'JournalEntryId') IS NOT NULL
            EXEC(N'UPDATE [RevaluationHeaders] SET [JournalEntryId] = NULL WHERE [JournalEntryId] IS NOT NULL;');
        IF COL_LENGTH(N'RevaluationHeaders', N'ReversalJournalEntryHeaderId') IS NOT NULL
            EXEC(N'UPDATE [RevaluationHeaders] SET [ReversalJournalEntryHeaderId] = NULL WHERE [ReversalJournalEntryHeaderId] IS NOT NULL;');
        IF COL_LENGTH(N'RevaluationHeaders', N'ReversalJournalEntryId') IS NOT NULL
            EXEC(N'UPDATE [RevaluationHeaders] SET [ReversalJournalEntryId] = NULL WHERE [ReversalJournalEntryId] IS NOT NULL;');
    END
    IF OBJECT_ID(N'[RevaluationLines]', N'U') IS NOT NULL
    BEGIN
        IF COL_LENGTH(N'RevaluationLines', N'JournalEntryHeaderId') IS NOT NULL
            EXEC(N'UPDATE [RevaluationLines] SET [JournalEntryHeaderId] = NULL WHERE [JournalEntryHeaderId] IS NOT NULL;');
        IF COL_LENGTH(N'RevaluationLines', N'JournalEntryId') IS NOT NULL
            EXEC(N'UPDATE [RevaluationLines] SET [JournalEntryId] = NULL WHERE [JournalEntryId] IS NOT NULL;');
    END
    IF OBJECT_ID(N'[FixedAssets]', N'U') IS NOT NULL AND COL_LENGTH(N'FixedAssets', N'AcquisitionJournalEntryId') IS NOT NULL
        EXEC(N'UPDATE [FixedAssets] SET [AcquisitionJournalEntryId] = NULL WHERE [AcquisitionJournalEntryId] IS NOT NULL;');

    PRINT N'------------------------------------------------------------------------------';
    PRINT N'[3/5] Deleting All Transactional Records & Resetting Identity Seeds...';

    DECLARE cur_del CURSOR LOCAL FAST_FORWARD FOR
        SELECT TableName FROM @Tables ORDER BY Seq;
    OPEN cur_del;
    FETCH NEXT FROM cur_del INTO @tbl;
    WHILE @@FETCH_STATUS = 0
    BEGIN
        IF OBJECT_ID(QUOTENAME(@tbl), N'U') IS NOT NULL
        BEGIN
            SET @sql = N'DELETE FROM ' + QUOTENAME(@tbl) + N';';
            EXEC sp_executesql @sql;

            IF EXISTS (
                SELECT 1 FROM sys.identity_columns
                WHERE object_id = OBJECT_ID(QUOTENAME(@tbl), N'U')
            )
            BEGIN
                SET @sql = N'DBCC CHECKIDENT (''' + @tbl + N''', RESEED, 0) WITH NO_INFOMSGS;';
                EXEC sp_executesql @sql;
            END
        END
        FETCH NEXT FROM cur_del INTO @tbl;
    END
    CLOSE cur_del;
    DEALLOCATE cur_del;

    -- Reset transactional voucher/cheque CodeSequences (keep Master Data sequences untouched!)
    IF OBJECT_ID(N'[CodeSequences]', N'U') IS NOT NULL
    BEGIN
        UPDATE [CodeSequences]
        SET [LastNumber] = 0, [UpdatedAt] = GETUTCDATE()
        WHERE [EntityName] IN (
            N'ReceiptVoucher',
            N'PaymentVoucher',
            N'ChequeDeposit',
            N'ChequeCollection',
            N'ChequeReturn'
        );
        PRINT N'  [OK] Reset transactional voucher/cheque CodeSequences to 0.';
    END

    PRINT N'------------------------------------------------------------------------------';
    PRINT N'[4/5] Re-enabling and Validating Foreign Key Constraints...';

    DECLARE cur_en CURSOR LOCAL FAST_FORWARD FOR
        SELECT TableName FROM @Tables ORDER BY Seq DESC;
    OPEN cur_en;
    FETCH NEXT FROM cur_en INTO @tbl;
    WHILE @@FETCH_STATUS = 0
    BEGIN
        IF OBJECT_ID(QUOTENAME(@tbl), N'U') IS NOT NULL
        BEGIN
            SET @sql = N'ALTER TABLE ' + QUOTENAME(@tbl) + N' WITH CHECK CHECK CONSTRAINT ALL;';
            EXEC sp_executesql @sql;
        END
        FETCH NEXT FROM cur_en INTO @tbl;
    END
    CLOSE cur_en;
    DEALLOCATE cur_en;

    COMMIT TRANSACTION;

    PRINT N'==============================================================================';
    PRINT N'[5/5] SUCCESS: All transactional data has been completely and safely wiped!';
    PRINT N'==============================================================================';

    SELECT TableName, PreCount AS DeletedRows
    FROM @PreCounts
    WHERE PreCount > 0
    ORDER BY PreCount DESC, TableName;

END TRY
BEGIN CATCH
    IF @@TRANCOUNT > 0
        ROLLBACK TRANSACTION;

    PRINT N'******************************************************************************';
    PRINT N' ERROR OCCURRED! All changes were completely rolled back.';
    PRINT N' Error Number  : ' + CAST(ERROR_NUMBER() AS NVARCHAR(20));
    PRINT N' Error Message : ' + ERROR_MESSAGE();
    PRINT N' Error Line    : ' + CAST(ERROR_LINE() AS NVARCHAR(20));
    PRINT N'******************************************************************************';
    THROW;
END CATCH;
GO
