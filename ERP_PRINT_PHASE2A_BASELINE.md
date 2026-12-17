# ERP Print Designer — Phase 2A Baseline Verification (`ERP_PRINT_PHASE2A_BASELINE.md`)

**Date:** 2026-12-16  
**Scope:** Pre-edit verification of current state before Phase 2A Security & Authorization Hardening.

---

## 1. Repository & Uncommitted Changes (`git status`)

Uncommitted changes exist across both Print Designer files and unrelated ERP modules (`DocumentConversionService`, `DocumentAdjustmentService`, `TransactionTypeService`, `DocumentsController`, `LookupController`, `ReportsController`, `ErpDbContext`, `SeedData`, `Program.cs`, and UI design system files).  
**Rule:** All unrelated user changes are preserved untouched; Phase 2A modifies only Print Designer security, authorization, audit, and test files.

## 2. Baseline Build & Test Verification

- **Build (`dotnet build ERP.sln --configuration Release --no-restore`):** **Succeeded** (0 Errors, 6.75s).
- **Unit Tests (`PrintTemplateServiceTests`):** **3/3 Passed** (0 Failed, 0 Skipped).

## 3. Verified Code vs. Audit Report (`ERP_PRINT_PHASE2_AUDIT.md`)

All findings in `ERP_PRINT_PHASE2_AUDIT.md` were re-verified against live source files:

1. **Logo Upload (`PrintTemplatesController.cs` L22, L135–164):** Confirmed `.svg` is in `AllowedLogoExtensions`; only `Path.GetExtension` is checked (no MIME verification, no magic-byte signature validation, no image dimension limits). `Designer.cshtml` L324 also advertises `.svg`.
2. **Configuration Sanitization (`PrintTemplateService.cs` L703–721 & `erp-print-engine.js` L48–296):** Confirmed `SanitizeConfig` only clamps numeric ranges; colors, fonts, enums, column widths/alignments, and `logoUrl` are unvalidated; `erp-print-engine.js` interpolates them directly into `style="..."` and inserts raw `td.innerHTML`/`tfootHtml`/`summaryHtml`/`customBodyHtml` without XSS sanitization.
3. **Scope Ownership (`PrintTemplateService.cs` L501–524, L585–589, L657–660):** Confirmed branch-restricted users with `Edit`/`Delete` pass `(t.CompanyId == null || t.CompanyId == companyId) && (t.BranchId == null || t.BranchId == branchId)`, allowing mutation/deletion of Company-wide and Global templates and silently overwriting `CompanyId` on L517.
4. **RowVersion Concurrency (`PrintTemplateService.cs` L507–511):** Confirmed `RowVersionBase64` is optional on update and `Convert.FromBase64String` lacks `FormatException` handling.
5. **Financial Field-Level Security (`DocumentsController.cs` L64–78 vs `PrintTemplateService.cs`):** Confirmed ERP uses `Sales.SalesInvoice.ViewPrice/ViewCost`, `Purchases.PurchaseInvoice.ViewPrice/ViewCost`, and `Inventory.Documents.ViewPrice/ViewCost`. `PrintTemplateService` currently ignores all of them in `GetReportCatalog()` and `ResolveForReportAsync()`.
6. **Document Authorization (`PrintTemplatesController.cs` L84):** Confirmed `Resolve` only checks `[Authorize]` and does not validate document existence, branch/company isolation, or `TransactionTypeId` permissions.
7. **Audit Logging (`IAuditService.cs` vs `PrintTemplateService.cs`):** Confirmed `IAuditService` (`LogCreateAsync`, `LogUpdateAsync`, `LogDeleteAsync`, `LogAsync`, `LogFailedAsync`) and `AuditAction.Print` / `AuditAction.Approve` exist, but `PrintTemplateService` does not inject or call `IAuditService`.
8. **Delete / Archive (`PrintTemplateService.cs` L652–668):** Confirmed `DeleteAsync` performs physical `_context.PrintTemplates.Remove(entity)` even for active/default templates. Existing `PrintTemplate.IsActive` + `IsDefault` columns support archiving cleanly **without any database migration**.
9. **Hierarchy Confirmation:** Confirmed `Global → Company → Branch` (`Companies` = 29 rows, `Branches` = 76 rows, no `SisterCompanies` table). **Zero database migrations are required for Phase 2A.**
