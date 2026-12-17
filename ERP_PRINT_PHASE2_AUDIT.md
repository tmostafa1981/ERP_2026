# ERP Print Designer — Phase 2 Technical Audit (`ERP_PRINT_PHASE2_AUDIT.md`)

**Date:** 2026-12-16  
**Phase:** Phase 1 — Technical Audit ONLY (Read-Only; zero code, migration, or schema changes applied)  
**Baseline Test Run:** `PrintTemplateServiceTests` — **3/3 Passed** (`dotnet test --configuration Release`)

---

## 1. Technical Audit of All 10 Required Areas

### 1.1 Current `PrintTemplates` Database Schema
- **Migration:** `20261215134618_AddPrintTemplates` (applied and recorded in `__EFMigrationsHistory`).
- **Columns:** `Id (PK)`, `RowVersion (timestamp/rowversion)`, `ReportKey (nvarchar(150))`, `NameAr (nvarchar(200))`, `NameEn (nvarchar(200) NULL)`, `Description (nvarchar(500) NULL)`, `CompanyId (int NULL, FK → Companies, RESTRICT)`, `BranchId (int NULL, FK → Branches, RESTRICT)`, `IsDefault (bit)`, `IsActive (bit)`, `ConfigJson (nvarchar(max))`, `CreatedAt`, `UpdatedAt`, `CreatedByUserId`, `UpdatedByUserId`.
- **Indexes:** `PK_PrintTemplates`, `IX_PrintTemplates_CompanyId`, `IX_PrintTemplates_BranchId`, `IX_PrintTemplates_Report_Company_Branch` (all non-unique except PK).
- **Live Data:** 3 rows (`Id=3` `GLOBAL_DEFAULT`, `Id=6` `Documents.Details` for Company 1, `Id=7` `CashBankVouchers.Print` for Company 1).
- **Gaps:** No `DocumentType`/`TransactionTypeId`/`ReportType`/`PrintProfileId`, no `Version` table, no `PrintJobLogs` table, no `UserPrintPreferences` table, and **no filtered unique index** preventing duplicate `IsDefault = 1` templates in the same scope.

### 1.2 Existing Company and Branch Relationships
- `Companies` (29 active rows: `COMP01`–`COMP29`) has `Code`, `Name`, `NameAr`, `NameEn`, `AddressAr`, `AddressEn`, `Phone`, `Email`, `TaxNumber`, `IsActive`.
- `Branches` (76 active rows: `B001`–`B076`) has `CompanyId` (FK → `Companies`), `Code`, `BranchCode`, `Name`, `NameAr`, `NameEn`, `AddressAr`, `AddressEn`, `Phone`, `Email`, `IsActive`.
- **Missing Branch/Company Metadata Columns:**
  - `Branch` does **NOT** have `TaxNumber`, `CommercialRegister`, or `LogoUrl`.
  - `Company` has `TaxNumber`, but does **NOT** have `CommercialRegister` or `LogoUrl`.
- `PrintTemplateService.ResolveForReportAsync` currently exposes only `BranchName` (localized) and pulls `Address`, `Phone`, and `TaxNumber` exclusively from `Company`.

### 1.3 SisterCompany Hierarchy
- **Verified in Domain & SQL Server:** There is **NO `SisterCompanies` table**, **NO `SisterCompany` entity**, and **NO `ParentCompanyId` / `CompanyType` column** on `Companies`.
- Only `AuditLog.SisterCompanyId` (`int?`, unlinked) exists as a legacy audit field.
- In ERP 2026's actual data model, the **29 rows in `Companies`** *are* the group's sister companies (e.g., `COMP01` سوي تك المركز الرئيسي, `COMP02` سوي تك فيصل, `COMP25` ماك تك, `COMP26` جيت تك, `COMP27` كيان, `COMP28` تيب ماتريس, `COMP29` الفا تك), and each company owns 2–9 `Branches` (e.g., Machines, Spare Parts, Maintenance).
- **Implication for Phase 2–4:** Do **not** invent a duplicate `SisterCompanies` table. Map `CompanyId` cleanly to the existing `Companies` entity (and optionally support `SisterCompanyId` only as an explicit alias/future hook if `ParentCompanyId` is ever introduced, keeping the real 2-tier `Global → Company (SisterCompany) → Branch` hierarchy deterministic).

### 1.4 Existing Template Resolution Logic
- Located in `ERP.Infrastructure/Services/PrintTemplateService.cs` (`ResolveForReportAsync`, L419–476).
- Current precedence:
  1. Explicit `templateId` (if in scope)
  2. `ReportKey` + `BranchId` + `IsDefault`
  3. `ReportKey` + `BranchId == null` + `IsDefault`
  4. Any active `ReportKey` match
  5. `GLOBAL_DEFAULT` + `BranchId` + `IsDefault`
  6. `GLOBAL_DEFAULT` + `IsDefault`
  7. Any active match → Built-in `PrintTemplateConfigDto.CreateDefault()`
- **Gaps:** No `TransactionTypeId` or `DocumentSubType` matching, no `ReportType` vs `DocumentType` separation, no `PrintProfileId`, no user personal preference layer, no historical version lookup for reprints, and no DB-level uniqueness guard.

### 1.5 Existing Transaction and Report Catalogs
- `PrintTemplateService.Catalog` (L29–335) hardcodes **17 entries** (1 `GLOBAL_DEFAULT`, 8 Accounting Reports, 2 Sales/Purchase Reports, 2 Inventory Reports, 1 Fixed Asset Report, 4 Documents/Vouchers) all mixed under a single flat `ReportKey` string.
- **Actual ERP Transaction Identifiers (verified from DB & Domain):**
  - **Universal Documents (`DocumentHeader.TransactionTypeId` → `TransactionTypes` table, 23 active rows):**
    - Sales (`TransactionModule.Sales = 1`): `WO_MAIN` (1), `DN_MAIN` (2), `SI_MAIN` (3), `SI_BRANCH` (7), `SO_BRANCH` (8), `SR_BRANCH` (11), `QUOTATION` (13), `SI_MACHINES` (22), `SI_PARTS` (23)
    - Purchases (`TransactionModule.Purchase = 2`): `PO_MAIN` (4), `GR_MAIN` (5), `PI_MAIN` (6), `PI_BRANCH` (9), `PO_BRANCH` (10), `PR_BRANCH` (12)
    - Inventory (`TransactionModule.Inventory = 3`): `WH-RCV` (16), `WH-ISS` (17), `WH-OPB` (18), `WH-ADJ-IN` (19), `WH-ADJ-OUT` (20)
    - Transfers (`TransactionModule.Transfer = 4`): `TR_ISSUE` (14), `TR_RECEIVE` (15), `WH-TRF` (21)
    - Plus `DocumentBaseNature` enum (`Invoice=1`, `Return=2`, `IssueVoucher=3`, `ReceiptVoucher=4`, `Quotation=5`, `Order=6`, `Transfer=7`, `Adjustment=8`) and Cash/Credit payment flags on `DocumentHeader`.
  - **Cash/Bank Vouchers (`VoucherHeader.VoucherType` enum):** `Receipt = 1`, `Payment = 2`.
  - **Journal Entries (`JournalEntryHeader`):** `SourceDocumentType.ManualJV = 1` (currently missing from `Catalog`).
  - **Reports:** 50+ Razor views contain `window.print()`, of which 33+ are not yet in `Catalog` (they fall back to URL-derived `Controller.Action` keys).

### 1.6 Existing Column Discovery Mechanism
- **Live DOM scraping (`erp-print-engine.js` L400–408, L509–515):** Reads visible `<th>` text from `table[data-print-table]` / `.table-responsive table` and stashes header strings into `sessionStorage` under `erp_print_cols_{reportKey}`.
- **Designer consumption (`Designer.cshtml` L641–672):** Prefers `sessionStorage` columns if present, else falls back to `Catalog.DefaultColumns`.
- **Weaknesses:**
  - Fragile header-text matching (breaks when language switches Arabic ↔ English or headers include icons/badges).
  - `sessionStorage` is ephemeral and browser-tab-scoped.
  - Exposes whatever columns happened to be scraped rather than a server-validated field/column catalog per `DocumentType`/`TransactionType`/`ReportType`.
  - Hiding or reordering any column drops `tfootHtml` completely (`erp-print-engine.js` L504).

### 1.7 Existing Quick Customization Behavior
- Implemented in `erp-print-engine.js` (`openModal`, L801–861; `buildModalRuntimeData`, L768–793).
- **Findings:**
  - Temporary adjustments (paper size, orientation, font size, letterhead, signatures, column chips) are ephemeral in-memory only — **there is NO user-specific saved preference storage** (no DB table, no `localStorage`).
  - `spBtnSetDefault` is hidden unless `canDesign` (`SystemSettings.PrintTemplates.Edit`), and server `SetDefault` enforces `[HasPermission("SystemSettings.PrintTemplates.Edit")]` — so `QuickCustomize` cannot currently overwrite shared defaults.
  - **Active Bug (`erp-print-engine.js` L783–790):** `buildModalRuntimeData()` omits `party: raw.party`, causing the Customer/Vendor box to disappear in Quick Customize preview and print.

### 1.8 Existing Print Engine Integration
- `_Layout.cshtml` (L122, L1066–1102) globally loads `erp-print-engine.css`, `erp-print-engine.js`, CSRF fetch/AJAX interceptor, and `window.__erpPrintPermissions`.
- `autoEnhancePrintButtons()` upgrades `button[onclick*="window.print"]` into a 1-click direct print + RBAC split dropdown.
- **Gaps:**
  - **No English LTR support:** `erp-print-engine.js` L319 hardcodes `<html lang="ar" dir="rtl">`, `ar-EG` date formatting, and Arabic labels; `erp-print-engine.css` L9–10 hardcodes `direction: rtl; text-align: right;`.
  - **`ShowPageNumbers` is a no-op** and **`Columns[].Width` / `Align` are ignored**.
  - **Standalone `Layout = null` print views** (`CashBankVouchers/Print.cshtml`, `Cheques/PrintReceipt.cshtml`, `OutgoingCheques/PrintIssue.cshtml`, `AssetDepreciation/Print.cshtml`, `CurrencyRevaluations/Print.cshtml`) bypass global `_Layout.cshtml` (missing CSRF/permissions/engine wiring; `CashBankVouchers/Print.cshtml` L93 explicitly disables `printDirect` via `data-smart-print-enhanced="true"`).
  - **External Google Fonts CDN** (`erp-print-engine.js` L323) risks offline font mismatch between preview and Print-to-PDF.

### 1.9 Existing Permission Enforcement
- 4 seeded permissions in `SeedData.cs` (L929–932): `SystemSettings.PrintTemplates.View`, `.QuickCustomize`, `.Edit`, `.Delete`.
- **Actual Financial Field Permissions in ERP (`DocumentsController.cs` L64–78):**
  - `Sales.SalesInvoice.ViewPrice` / `Sales.SalesInvoice.ViewCost`
  - `Purchases.PurchaseInvoice.ViewPrice` / `Purchases.PurchaseInvoice.ViewCost`
  - `Inventory.Documents.ViewPrice` / `Inventory.Documents.ViewCost`
- **Gaps:**
  - `PrintTemplatesController.Resolve` has `[Authorize]` only — no server-side validation of document access, transaction type permission, or financial field authorization (`ViewPrice` / `ViewCost`).
  - `PrintTemplateService` allows branch-scoped users with `Edit`/`Delete` to mutate/delete Company-wide (`BranchId=NULL`) or Global (`CompanyId=NULL`) templates and silently overwrites `CompanyId` on edit (`PrintTemplateService.cs` L501–524).
  - `PrintTemplate` has no global EF Core `HasQueryFilter` (unlike `DocumentHeader`, `VoucherHeader`, etc.).

### 1.10 Existing Audit and Concurrency Mechanisms
- **Concurrency:** `PrintTemplate` implements `IConcurrencyAware` (`RowVersion`), **but** `PrintTemplateService.SaveAsync` (L507–511) makes `RowVersionBase64` optional (silently bypassing concurrency if omitted) and does not catch `FormatException`.
- **Audit:** Only `CreatedAt/By` and `UpdatedAt/By` columns on `PrintTemplate` are populated. **`IAuditService` / `AuditLogs` is NOT called** on Save, SetDefault, Clone, Delete, Approve, or Print (even though `AuditAction.Print = 11` and `AuditAction.Approve = 20` already exist in `AuditAction.cs`).
- **Delete:** Physical hard delete (`_context.PrintTemplates.Remove(entity)`), even for active or default templates.

---

## 2. Summary of Missing Functionality, Duplicated Code & Security Issues

### Missing Functionality
1. Scope separation: `DocumentType` + `TransactionTypeId` (23 real DB types) + `DocumentSubType` (VoucherType `Receipt`/`Payment`) vs. `ReportType` (for reports) + `PrintProfileId`.
2. Deterministic resolution with DB-level uniqueness protection against ambiguous active defaults.
3. Full Branch metadata provider + separate migration for missing `Branch.TaxNumber`, `Branch.CommercialRegister`, `Branch.LogoUrl` (and `Company.CommercialRegister`, `Company.LogoUrl`) + header source toggle (Company / Branch / Both) + branch logo with company fallback.
4. Separation of Quick Customize into: (a) Temporary print adjustments, (b) Saved per-user print preferences (`UserPrintPreferences`), and (c) Approved shared template versions.
5. Full versioning (`Draft`, `Approved`, `Active`, `Archived`), rollback, `PrintJobLogs`, and historical reprint pinning with authorized "Print using Current Template" override.
6. Server-side field-level financial security (`ViewPrice`, `ViewCost`, margin/sensitive fields) enforced at both designer catalog and final render/resolve time.
7. English LTR rendering, `@page` page numbers, column `Width`/`Align`, `tfoot` preservation, and `ERP_PRINT_COVERAGE_MATRIX.md`.

### Duplicated / Dead Code
1. **Unused `IMemoryCache _cache`** injected into `PrintTemplateService.cs` (L20, L340, L344) and never used.
2. **Duplicate party visibility config** in `PrintTemplateConfigDto` (10 legacy `ShowParty*` booleans alongside `PartyFields` list).
3. **Duplicated standalone print chrome** across 5 `Layout = null` `Print*.cshtml` views.

### Security Issues (Priority Order)
1. **[Critical] Stored XSS in `UploadLogo` (`PrintTemplatesController.cs` L22, L143–156):** Allows `.svg` uploads directly into `wwwroot/uploads/print-logos/` without magic-byte verification.
2. **[High] CSS/Attribute Injection & Unsanitized HTML (`erp-print-engine.js` L90–292):** Unvalidated color/font/URL values interpolated into `style`/`src`; raw `innerHTML` copied into print iframe.
3. **[High] Cross-Scope Mutation (`PrintTemplateService.cs` L501–524, L585, L657):** Branch-restricted users with `Edit`/`Delete` can modify or delete Company/Global templates and overwrite `CompanyId`.
4. **[High] Bypassable `RowVersion` (`PrintTemplateService.cs` L507–511):** Omitting `RowVersionBase64` skips optimistic concurrency.
5. **[Medium] Missing Server-Side Field & Document Authorization (`PrintTemplatesController.cs` L84):** `Resolve` does not verify `DocumentId`, `TransactionTypeId`, or `ViewPrice`/`ViewCost` permissions.
6. **[Medium] Physical `DeleteAsync` (`PrintTemplateService.cs` L652–668):** Hard-deletes active/default/referenced templates instead of archiving.
7. **[Medium] Unbounded `ConfigJson` (`PrintTemplateService.cs` L493–494):** No payload size, collection count, or enum whitelist validation.

---

## 3. Recommended Phase 2–9 Implementation Plan (Controlled Extension)

- **Workspace & Migration Safety:**
  - Preserve all existing uncommitted user changes (verified via `git status` in `DocumentsController`, `ReportsController`, `DocumentConversionService`, `TransactionTypeService`, `SeedData`, `ErpDbContext`).
  - Note: Unrelated migration `20261213112701_HardenCascadeDeleteBehavior` is unapplied in `__EFMigrationsHistory`; apply new Print Designer migrations via scoped idempotent SQL scripts (matching `20261215134618_AddPrintTemplates`) while keeping `ErpDbContextModelSnapshot` synchronized.
- **Database Extensions (2 minimal, justified migrations):**
  1. `AddBranchPrintMetadata`: Add `TaxNumber`, `CommercialRegister`, `LogoUrl` to `Branches` and `CommercialRegister`, `LogoUrl` to `Companies`.
  2. `EnhancePrintDesignerPhase2`: Extend `PrintTemplates` (`ScopeKind` [Document/Report/Global], `TransactionTypeId?`, `DocumentSubType?`, `PrintProfileId?`, `ActiveVersionId?`, `IsArchived`, unique default guard); add `PrintProfiles`, `PrintTemplateVersions`, `UserPrintPreferences`, and `PrintJobLogs` + backfill existing 3 templates as `v1 Active`.
- **Service & Controller Extensions (Reuse existing `PrintTemplateService` & `PrintTemplatesController`):**
  - Harden security (`UploadLogo` raster + magic bytes, `SanitizeConfig` strict whitelisting, scope ownership guards, mandatory `RowVersion`, `IAuditService` logging, archive-on-delete).
  - Add server-side `PrintFieldCatalog` + `ViewPrice`/`ViewCost` field filtering and document access validation.
  - Add `Branch` metadata provider with Company/Branch/Both header mode and logo fallback.
  - Add User Print Preferences save/reset (available to `QuickCustomize` without `Edit`).
  - Add Version workflow (`Draft` → `Approve` → `Activate` / `Rollback`) + `PrintJobLogs` + Historical Reprint vs Current Template override.
- **Frontend & Engine Extensions (`erp-print-engine.js`, `erp-print-engine.css`, `Designer.cshtml`, `Index.cshtml`):**
  - Fix Quick Customize `party` bug; add Personal Preferences save button; add Arabic RTL / English LTR, `@page` page numbers, column `Width`/`Align`, `tfoot` preservation, and offline font fallback.
- **Deliverables in Phases 2–9:**
  - `ERP_PRINT_COVERAGE_MATRIX.md` (Phase 8 full audit of all 50+ printable screens)
  - `ERP_PRINT_PHASE2_IMPLEMENTATION_REPORT.md`
  - `ERP_PRINT_PHASE2_TEST_REPORT.md` (xUnit + visible-browser Playwright tests executed and verified)

---

**Status:** Phase 1 Technical Audit is complete. **Awaiting explicit approval before starting Phase 2 implementation.**
