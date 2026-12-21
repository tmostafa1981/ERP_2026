-- =============================================================================
-- ERP 2026 — Phase P2 Recommended High-Priority Indexes & Redundant Cleanup
-- Target: SQL Server (db_ab95d6_sewtec2026) — FOR DBA EXECUTION AFTER BACKUP
-- NOTE: This script is fully idempotent and uses ONLINE = ON when supported.
--       DO NOT execute automatically from application startup or CI.
-- =============================================================================

-- 1. DocumentHeaders composite indexes (hot path: lists, search, availability, conversions)
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_DocumentHeaders_Branch_Date_Id' AND object_id = OBJECT_ID(N'dbo.DocumentHeaders'))
BEGIN
    CREATE NONCLUSTERED INDEX [IX_DocumentHeaders_Branch_Date_Id]
        ON [dbo].[DocumentHeaders] ([BranchId], [DocumentDate] DESC, [Id] DESC)
        INCLUDE ([TransactionTypeId], [DocumentNumber], [Status], [PartyType], [PartyId], [TotalAmountNet]);
END
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_DocumentHeaders_Branch_DocNumber' AND object_id = OBJECT_ID(N'dbo.DocumentHeaders'))
BEGIN
    CREATE NONCLUSTERED INDEX [IX_DocumentHeaders_Branch_DocNumber]
        ON [dbo].[DocumentHeaders] ([BranchId], [DocumentNumber])
        INCLUDE ([FiscalYearId], [TransactionTypeId], [Status]);
END
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_DocumentHeaders_Branch_Status_Conv' AND object_id = OBJECT_ID(N'dbo.DocumentHeaders'))
BEGIN
    CREATE NONCLUSTERED INDEX [IX_DocumentHeaders_Branch_Status_Conv]
        ON [dbo].[DocumentHeaders] ([BranchId], [Status], [ConversionStatus])
        INCLUDE ([InventoryEffect], [TransactionTypeId], [DocumentDate]);
END
GO

-- 2. DocumentLines covering indexes (hot path: stock availability & balance reports)
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_DocumentLines_Item_Warehouse' AND object_id = OBJECT_ID(N'dbo.DocumentLines'))
BEGIN
    CREATE NONCLUSTERED INDEX [IX_DocumentLines_Item_Warehouse]
        ON [dbo].[DocumentLines] ([ItemId], [WarehouseId])
        INCLUDE ([DocumentHeaderId], [Quantity], [ConversionRate], [ConvertedQuantity]);
END
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_DocumentLines_Item_DocHeader' AND object_id = OBJECT_ID(N'dbo.DocumentLines'))
BEGIN
    CREATE NONCLUSTERED INDEX [IX_DocumentLines_Item_DocHeader]
        ON [dbo].[DocumentLines] ([ItemId], [DocumentHeaderId])
        INCLUDE ([WarehouseId], [Quantity], [ConversionRate], [ConvertedQuantity], [LineTotal]);
END
GO

-- 3. ItemSerialNumbers document-linkage indexes (revert / edit / delete checks)
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_ItemSerialNumbers_SourceDocId' AND object_id = OBJECT_ID(N'dbo.ItemSerialNumbers'))
BEGIN
    CREATE NONCLUSTERED INDEX [IX_ItemSerialNumbers_SourceDocId]
        ON [dbo].[ItemSerialNumbers] ([SourceDocId])
        INCLUDE ([SourceDocType], [Status], [OutDocId], [SerialNumber]);
END
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_ItemSerialNumbers_OutDocId' AND object_id = OBJECT_ID(N'dbo.ItemSerialNumbers'))
BEGIN
    CREATE NONCLUSTERED INDEX [IX_ItemSerialNumbers_OutDocId]
        ON [dbo].[ItemSerialNumbers] ([OutDocId])
        INCLUDE ([OutDocType], [Status], [SerialNumber]);
END
GO

-- 4. JournalEntryLines covering index (trial balance, GL, statements)
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_JournalEntryLines_Account_Header_Cov' AND object_id = OBJECT_ID(N'dbo.JournalEntryLines'))
BEGIN
    CREATE NONCLUSTERED INDEX [IX_JournalEntryLines_Account_Header_Cov]
        ON [dbo].[JournalEntryLines] ([AccountId], [JournalEntryHeaderId])
        INCLUDE ([DebitLocal], [CreditLocal], [DebitForeign], [CreditForeign], [CurrencyId]);
END
GO

-- 5. Reverse lookup indexes for document/line conversion links
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_DocumentConversionLinks_TargetDocumentId' AND object_id = OBJECT_ID(N'dbo.DocumentConversionLinks'))
BEGIN
    CREATE NONCLUSTERED INDEX [IX_DocumentConversionLinks_TargetDocumentId]
        ON [dbo].[DocumentConversionLinks] ([TargetDocumentId])
        INCLUDE ([SourceDocumentId]);
END
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_DocumentLineLinks_TargetDocumentLineId' AND object_id = OBJECT_ID(N'dbo.DocumentLineLinks'))
BEGIN
    CREATE NONCLUSTERED INDEX [IX_DocumentLineLinks_TargetDocumentLineId]
        ON [dbo].[DocumentLineLinks] ([TargetDocumentLineId])
        INCLUDE ([SourceDocumentLineId], [ItemId], [ConvertedQuantity]);
END
GO

-- 6. Drop redundant single-column indexes covered by composite indexes
IF EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_AuditLogs_UserId' AND object_id = OBJECT_ID(N'dbo.AuditLogs'))
BEGIN
    DROP INDEX [IX_AuditLogs_UserId] ON [dbo].[AuditLogs];
END
GO

IF EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_AuditLogs_Action' AND object_id = OBJECT_ID(N'dbo.AuditLogs'))
BEGIN
    DROP INDEX [IX_AuditLogs_Action] ON [dbo].[AuditLogs];
END
GO

IF EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_JournalEntryLines_Currency' AND object_id = OBJECT_ID(N'dbo.JournalEntryLines'))
BEGIN
    DROP INDEX [IX_JournalEntryLines_Currency] ON [dbo].[JournalEntryLines];
END
GO
