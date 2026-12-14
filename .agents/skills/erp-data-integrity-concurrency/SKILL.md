---
name: erp-data-integrity-concurrency
description: Entity relationship integrity, optimistic concurrency (RowVersion), thread-safe sequential numbering (CodeSequence), and EF Core/SQL Server migration safety for ERP 2026. Use when reviewing or modifying entities, ErpDbContext, migrations, or concurrent save paths.
---

# ERP 2026 Data Integrity & Concurrency

Use this skill when designing or auditing `ERP.Domain` entities, `ErpDbContext` mappings, EF Core migrations, and concurrent database operations.

## 1. Optimistic Concurrency (`IConcurrencyAware`)
- Master and transactional entities must implement `IConcurrencyAware` (`byte[] RowVersion`) mapped with `.IsRowVersion()` in `ErpDbContext`.
- Controllers and services updating concurrent entities must catch `DbUpdateConcurrencyException` and return a clear conflict message (`"تم تعديل السجل بواسطة مستخدم آخر. يرجى إعادة التحميل."`) instead of silently overwriting data.

## 2. Thread-Safe Sequential Numbering (`CodeSequence`)
- All auto-numbered documents and master records must use `ICodeSequenceService` (`CodeSequenceService`).
- In SQL Server, sequence generation must acquire atomic row locks (`WITH (UPDLOCK, ROWLOCK)`) scoped by `EntityName` and `BranchId` (using `SemaphoreSlim` fallback only for In-Memory unit tests).
- Never generate document numbers via `MAX(Id) + 1` or `Count() + 1`.

## 3. Entity Relationships & Foreign Key Safety
- Configure explicit `DeleteBehavior.Restrict` on financial, master-data, and lookup foreign keys so posted history cannot be orphaned or cascade-deleted accidentally.
- Use `DeleteBehavior.Cascade` only for owned detail lines (`DocumentLine`, `DocumentAdjustmentLine`, `JournalEntryLine`, `VoucherLine`) when deleting an unposted draft header.
- Filtered unique indexes (e.g., `IX_Cheques_VoucherLineId WHERE [VoucherLineId] IS NOT NULL`) must be used for optional one-to-one or conditional uniqueness.

## 4. Audit Trail & EF Core Migration Hygiene
- Financial and master entities should implement `IAuditableEntity`; audit logging in `AuditLogs` must capture old/new/changed JSON diffs without crashing the primary transaction on audit failure.
- Always verify `ErpDbContextModelSnapshot.cs` stays in sync with SQL Server schema, and build/run EF commands with `--configuration Release` when Debug binaries are locked by a running IDE session.
