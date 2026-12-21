-- =============================================================================
-- ERP 2026 — Phase P2 Optimistic Concurrency (RowVersion) for 6 Remaining Tables
-- Target: SQL Server (db_ab95d6_sewtec2026) — FOR DBA EXECUTION AFTER BACKUP
-- NOTE: After running this script, add `public byte[] RowVersion { get; set; } = Array.Empty<byte>();`
--       + `IConcurrencyAware` + `.IsRowVersion()` in ErpDbContext for these 6 entities
--       and create a matching EF Core migration.
-- =============================================================================

IF COL_LENGTH(N'dbo.Banks', N'RowVersion') IS NULL
    ALTER TABLE [dbo].[Banks] ADD [RowVersion] ROWVERSION NOT NULL;
GO

IF COL_LENGTH(N'dbo.TaxRates', N'RowVersion') IS NULL
    ALTER TABLE [dbo].[TaxRates] ADD [RowVersion] ROWVERSION NOT NULL;
GO

IF COL_LENGTH(N'dbo.SystemSettings', N'RowVersion') IS NULL
    ALTER TABLE [dbo].[SystemSettings] ADD [RowVersion] ROWVERSION NOT NULL;
GO

IF COL_LENGTH(N'dbo.PrintProfiles', N'RowVersion') IS NULL
    ALTER TABLE [dbo].[PrintProfiles] ADD [RowVersion] ROWVERSION NOT NULL;
GO

IF COL_LENGTH(N'dbo.PartyGroups', N'RowVersion') IS NULL
    ALTER TABLE [dbo].[PartyGroups] ADD [RowVersion] ROWVERSION NOT NULL;
GO

IF COL_LENGTH(N'dbo.SystemFeedbacks', N'RowVersion') IS NULL
    ALTER TABLE [dbo].[SystemFeedbacks] ADD [RowVersion] ROWVERSION NOT NULL;
GO
