# ERP 2026 — Print Designer Architecture Review & Controlled Extension Plan

**Date:** 2026-12-16  
**Scope:** Phase A Complete Code & Database Audit + Controlled Extension Blueprint (Phases B–G)  
**Audit Mode:** Read-only (no schema, migration, or production code changes executed)  
**Baseline Verification:** `PrintTemplateServiceTests` — **3/3 Passed** (`dotnet test --configuration Release`)

---

## 1. Existing Architecture

The current Print Designer follows ERP 2026's Clean Architecture layers without introducing external reporting engines:

| Layer | Component | Role |
|---|---|---|
| **Domain** | `ERP.Domain/Entities/PrintTemplate.cs` | Single entity (`IAuditableEntity`, `IConcurrencyAware`) storing `ReportKey`, `CompanyId?`, `BranchId?`, `IsDefault`, `IsActive`, `ConfigJson`, and `RowVersion`. |
| **Application** | `ERP.Application/Interfaces/IPrintTemplateService.cs`<br>`ERP.Application/DTOs/Printing/PrintTemplateDtos.cs` | Service contract and strongly typed JSON config DTO (`PrintTemplateConfigDto`), party metadata DTO (`PrintPartyInfoDto`), column/signature/party-field configs, and resolution response DTO. |
| **Infrastructure** | `ERP.Infrastructure/Services/PrintTemplateService.cs`<br>`ERP.Infrastructure/Data/ErpDbContext.cs` (L99, L2098–2112)<br>`ERP.Infrastructure/Data/SeedData.cs` (L929–932, L2573) | Hardcoded 17-item `Catalog`, company/branch-scoped template CRUD, fallback resolution, `SanitizeConfig`, and 4 seeded RBAC permissions + 1 seeded `GLOBAL_DEFAULT` template. |
| **Web (Server)** | `ERP.Web/Controllers/PrintTemplatesController.cs` | MVC + JSON endpoints: `Index`, `Designer`, `Resolve`, `Save`, `SetDefault`, `Clone`, `Delete`, `UploadLogo`. |
| **Web (UI & Engine)** | `ERP.Web/Views/PrintTemplates/Index.cshtml`<br>`ERP.Web/Views/PrintTemplates/Designer.cshtml`<br>`ERP.Web/Views/Shared/_PrintPartyMetadata.cshtml`<br>`ERP.Web/Views/Shared/_Layout.cshtml` (L122, L262–264, L1066–1102)<br>`ERP.Web/wwwroot/js/erp-print-engine.js`<br>`ERP.Web/wwwroot/css/erp-print-engine.css` | Global `_Layout.cshtml` injects CSRF token on AJAX/`fetch`, publishes `window.__erpPrintPermissions`, and loads `erp-print-engine.js`. On `DOMContentLoaded`, `autoEnhancePrintButtons()` upgrades `button[onclick*="window.print"]` into a 1-click direct default-template print button + RBAC-gated split dropdown (Quick Customize modal / Visual Designer / Raw browser print). |
| **Tests** | `ERP.Tests.Unit/PrintTemplateServiceTests.cs` | 3 xUnit tests using EF Core InMemory (`SaveAndResolve`, `BranchIsolation`, `SetDefault_Clone_And_Delete`). |

### How Printing Currently Works
1. **No server-side PDF generator** exists in the solution (`ClosedXML` is only for Excel; `Playwright` is only in `ERP.Tests.E2E`). Printing and "Save as PDF" both rely on `erp-print-engine.js` rendering HTML into a hidden `<iframe>` and calling `iframe.contentWindow.print()`.
2. `extractPageReportData()` scrapes the active page DOM (`[data-print-title]`, `[data-print-meta-container]`, `#filterForm`, `table[data-print-table]` / `.table-responsive table`, `[data-print-summary]`, and `[data-print-party]`).
3. `PrintTemplates/Resolve?reportKey=...` fetches the active `EffectiveConfig`, `AvailableTemplates`, and company/branch header strings.
4. `buildDocumentHtml()` constructs the printable paper HTML and opens the browser print dialog.

---

## 2. Existing Database Structure

Verified directly against SQL Server (`INFORMATION_SCHEMA.COLUMNS`, `sys.indexes`, `PrintTemplates`, `Companies`, `Branches`, `TransactionTypes`, `__EFMigrationsHistory`).

### 2.1 `PrintTemplates` Table (Migration `20261215134618_AddPrintTemplates`)

| Column | SQL Type | Nullable | Notes |
|---|---|---|---|
| `Id` | `int` IDENTITY PK | NO | Primary Key |
| `RowVersion` | `rowversion` (`timestamp`) | NO | Optimistic concurrency token |
| `ReportKey` | `nvarchar(150)` | NO | Default `"GLOBAL_DEFAULT"` |
| `NameAr` | `nvarchar(200)` | NO | Arabic template name |
| `NameEn` | `nvarchar(200)` | YES | English template name |
| `Description` | `nvarchar(500)` | YES | Optional description |
| `CompanyId` | `int` FK → `Companies(Id)` | YES | `ON DELETE RESTRICT` |
| `BranchId` | `int` FK → `Branches(Id)` | YES | `ON DELETE RESTRICT` |
| `IsDefault` | `bit` | NO | **No unique filtered index** |
| `IsActive` | `bit` | NO | Active flag |
| `ConfigJson` | `nvarchar(max)` | NO | Serialized `PrintTemplateConfigDto` |
| `CreatedAt` / `UpdatedAt` | `datetime2` | NO / YES | Audit timestamps |
| `CreatedByUserId` / `UpdatedByUserId` | `nvarchar(450)` | YES | Audit user IDs |

**Existing Indexes:**
- `PK_PrintTemplates` (UNIQUE: `Id`)
- `IX_PrintTemplates_BranchId` (Non-unique: `BranchId`)
- `IX_PrintTemplates_CompanyId` (Non-unique: `CompanyId`)
- `IX_PrintTemplates_Report_Company_Branch` (Non-unique: `ReportKey, CompanyId, BranchId`)

**Live Data Snapshot (3 rows):**
- `Id=3`: `GLOBAL_DEFAULT` (`CompanyId=NULL, BranchId=NULL, IsDefault=1`)
- `Id=6`: `Documents.Details` (`xxxx`, `CompanyId=1, BranchId=NULL, IsDefault=1`)
- `Id=7`: `CashBankVouchers.Print` (`سند قبض`, `CompanyId=1, BranchId=NULL, IsDefault=1`)

### 2.2 Actual Organization & Transaction Hierarchy in Database
- **`Companies` (29 active rows, `COMP01`–`COMP29`)**: Represents the group's **Companies / Sister Companies** (e.g., `COMP01` سوي تك المركز الرئيسي, `COMP02` سوي تك فيصل, `COMP25` ماك تك, `COMP26` جيت تك, `COMP27` كيان, `COMP28` تيب ماتريس, `COMP29` الفا تك). **There is NO separate `SisterCompanies` table and NO `ParentCompanyId` column on `Companies`.** (Only `AuditLog.SisterCompanyId` exists as an unlinked legacy nullable `int`.)
- **`Branches` (76 active rows, `B001`–`B076`)**: Belong to `Companies` via `Branch.CompanyId` (e.g., `COMP01` has `B001` المركز الرئيسي ماكينات, `B002` قطع غيار, `B003` صيانة).
- **`TransactionTypes` (23 active rows)**:
  - **Sales (Module 1):** `WO_MAIN` (1), `DN_MAIN` (2), `SI_MAIN` (3), `SI_BRANCH` (7), `SO_BRANCH` (8), `SR_BRANCH` (11), `QUOTATION` (13), `SI_MACHINES` (22), `SI_PARTS` (23)
  - **Purchases (Module 2):** `PO_MAIN` (4), `GR_MAIN` (5), `PI_MAIN` (6), `PI_BRANCH` (9), `PO_BRANCH` (10), `PR_BRANCH` (12)
  - **Inventory (Module 3):** `WH-RCV` (16), `WH-ISS` (17), `WH-OPB` (18), `WH-ADJ-IN` (19), `WH-ADJ-OUT` (20)
  - **Transfers (Module 4):** `TR_ISSUE` (14), `TR_RECEIVE` (15), `WH-TRF` (21)
- **EF Core Query Filters:** `PrintTemplate` does **NOT** implement `IBranchScoped` and has **no global `HasQueryFilter`** in `ErpDbContext.cs` (isolation is enforced manually inside `PrintTemplateService` queries).

---

## 3. Missing Capabilities & Functional Gaps (Verified Against Source)

> **Audit Principle:** Several features appear in DTOs or UI controls but are incomplete or non-functional in runtime execution.

| Area | Current State | Gap / Defect |
|---|---|---|
| **TransactionType Support** | Not implemented | All `Documents.Details` documents share one `ReportKey`; cannot assign distinct templates to `SI_MAIN` vs `PI_MAIN` vs `SR_BRANCH` vs `WH-ISS` vs `TR_ISSUE` or `CashBankVouchers` (`Receipt` vs `Payment`). |
| **Print Profiles** | Not implemented | No concept of `Customer Copy`, `Accounting Copy`, `Warehouse Copy`, `Management Copy`, `Detailed A4`, `Compact Thermal`, or per-profile RBAC. |
| **Versioning & Print Job Audit** | Not implemented | In-place overwrite on `SaveAsync`; no `Draft`/`Approved`/`Active`/`Archived` lifecycle, no rollback, no `PrintJobs` history, no historical reprint pinning. |
| **Branch Metadata** | Partial (Name only) | `ResolveForReportAsync` returns only `BranchName` (localized) and pulls Address/Phone/Tax from `Company` only. `Branch` lacks `TaxNumber`, `CommercialRegister`, and `LogoUrl` columns in DB. |
| **English LTR Support** | **Claimed but missing** | `erp-print-engine.js` L319 hardcodes `<html lang="ar" dir="rtl">`, `nowStr` hardcodes `'ar-EG'`, labels (`هاتف:`, `ر.ض:`, `ملاحظات:`, `طُبع بواسطة:`) are hardcoded Arabic, and `erp-print-engine.css` L9–10 hardcodes `direction: rtl; text-align: right;`. |
| **Page Numbers (`ShowPageNumbers`)** | **DTO exists, NO-OP** | `PrintTemplateConfigDto.ShowPageNumbers` is never read by `erp-print-engine.js` or rendered via `@page` CSS counters. |
| **Column Width & Alignment** | **DTO exists, IGNORED** | `PrintColumnConfigDto.Width` and `Align` are never applied in `erp-print-engine.js` L230–236 (all `<th>` hardcoded to `text-align:right;`). |
| **Quick Customize Modal Party Bug** | **Active Bug** | `erp-print-engine.js` L783–790 (`buildModalRuntimeData`) omits `party: raw.party`, causing the Customer/Vendor box to disappear in Quick Customize preview & print. |
| **Table `tfoot` Loss on Column Hide** | **Active Limitation** | `erp-print-engine.js` L504 drops `tfootHtml` completely (`isExactOriginalOrder ? extracted.tfootHtml : ''`) whenever any column is hidden or reordered. |
| **Standalone Print Views** | **Inconsistent Integration** | `CashBankVouchers/Print.cshtml` L93 sets `data-smart-print-enhanced="true"` (bypassing `printDirect`) and has `Layout = null` (missing `__RequestVerificationToken` and `window.__erpPrintPermissions`). `Cheques/PrintReceipt.cshtml`, `OutgoingCheques/PrintIssue.cshtml`, `AssetDepreciation/Print.cshtml`, and `CurrencyRevaluations/Print.cshtml` do not load `erp-print-engine.js` at all. |
| **Catalog Coverage** | **17 of 50+ printable views** | `JournalEntries/Details.cshtml` and 30+ other reports with `window.print()` are not in `Catalog` (they fall back to `GLOBAL_DEFAULT` or dynamic URL key `Controller.Action`). |
| **Offline Font & PDF Consistency** | **External CDN dependency** | `erp-print-engine.js` L323 loads Google Fonts CDN (`https://fonts.googleapis.com/...`), which fails in offline/intranet deployments and can shift line wrapping between screen preview and browser Print-to-PDF. |
| **Unique Default Enforcement** | **Race condition possible** | No filtered unique index in SQL Server prevents two `IsDefault = 1` templates in the same scope under concurrent saves. |

---

## 4. Duplicate or Unnecessary Components

1. **Unused `IMemoryCache _cache` in `PrintTemplateService.cs` (L20, L340, L344):** Injected into the constructor and never referenced. Either wire it cleanly with scoped cache keys + invalidation on write, or remove the dead dependency.
2. **Duplicate Party Visibility Configuration (`PrintTemplateConfigDto` L103–113):** Both 10 legacy boolean flags (`ShowPartyName`, `ShowPartyCode`, ..., `ShowPartyNotes`) and `List<PrintPartyFieldConfigDto> PartyFields` coexist. Keep backward-compatible fallback on read, but make `PartyFields` the single canonical source on save.
3. **Standalone Print Chrome Duplication:** `CashBankVouchers/Print.cshtml`, `Cheques/PrintReceipt.cshtml`, `OutgoingCheques/PrintIssue.cshtml`, `AssetDepreciation/Print.cshtml`, and `CurrencyRevaluations/Print.cshtml` each duplicate custom `@media print` layouts and toolbars (`Layout = null`) instead of sharing a lightweight `_PrintStandaloneHost.cshtml` partial that wires CSRF + permissions + `erp-print-engine.js`.

---

## 5. Security Findings (Evidence-Backed)

| # | Severity | Finding | Evidence (File & Line) | Remediation |
|---|---|---|---|---|
| **S1** | **Critical** | **Stored XSS via SVG Logo Upload** | `PrintTemplatesController.cs` L22, L143–156 (`AllowedLogoExtensions` includes `.svg`, saved directly to `wwwroot/uploads/print-logos/`). | Remove `.svg` from allowed extensions; allow raster formats only (`.png`, `.jpg`, `.jpeg`, `.webp`) and validate file **magic bytes** (image headers) + re-encode or verify dimensions server-side. |
| **S2** | **High** | **CSS / Attribute Injection & Raw HTML Rendering in Print Engine** | `erp-print-engine.js` L90, L138–148, L231, L292 (unvalidated `primaryColor`, `accentColor`, `headerBgColor`, `fontFamily` injected into `style="..."`); L127 (`logoUrl` not scheme-checked); L220, L235, L238, L250 (`customBodyHtml`, `td.innerHTML`, `tfootHtml`, `summaryHtml` inserted raw). | Whitelist hex colors (`^#[0-9a-fA-F]{6}$`), font families, paper sizes, orientations, alignments, and `logoUrl` (must start with `/uploads/print-logos/` or `/images/`) both server-side in `SanitizeConfig()` and client-side in `erp-print-engine.js`. Strip `<script>`, `<iframe>`, `on*` attributes from scraped DOM HTML before writing into print iframe. |
| **S3** | **High** | **Cross-Scope Mutation / Hijacking of Global & Company Templates** | `PrintTemplateService.cs` L501–524, L585–589, L657–660: Filter `(t.CompanyId == null \|\| t.CompanyId == companyId) && (t.BranchId == null \|\| t.BranchId == branchId)` allows a branch-restricted user with `Edit`/`Delete` to modify, set-default, or delete **Company-wide (`BranchId=null`)** or **Global (`CompanyId=null`)** templates; L517 silently overwrites `CompanyId = null` to `currentUser.CompanyId`. | Enforce scope authorization: editing/deleting/setting-default on `CompanyId == null` requires Admin/SystemAdmin; editing `BranchId == null` requires `HasAllBranches` (or explicit company-level permission). Never silently mutate `CompanyId` on edit. |
| **S4** | **High** | **Optimistic Concurrency (`RowVersion`) Can Be Bypassed** | `PrintTemplateService.cs` L507–511: `RowVersionBase64` check only runs if non-empty, and `Convert.FromBase64String` throws unhandled `FormatException` on malformed input. | Require `RowVersionBase64` for all updates (`request.Id > 0`), catch `FormatException`, and return a structured error. |
| **S5** | **Medium** | **Missing Server-Side Document / Report Authorization on `Resolve`** | `PrintTemplatesController.cs` L84: `Resolve` only has `[Authorize]`; accepts arbitrary `reportKey` and `templateId` without verifying report/transaction permission or document access, and does not enforce `CanViewPrice`/`CanViewCost` server-side. | Validate `reportKey` / `transactionTypeId` / `documentId` access server-side on `Resolve` and print-job logging endpoints; strip unauthorized financial columns (`سعر الوحدة`, `التكلفة`, `متوسط التكلفة`, `الربح`) server-side when user lacks `CanViewPrice` / `CanViewCost`. |
| **S6** | **Medium** | **Physical Delete Without Reference / Active Protection** | `PrintTemplateService.cs` L652–668: Hard-deletes any template, even if `IsDefault = true`, active, or referenced by historical print jobs. | Replace physical deletion with **Archive/Deactivate** (`Status = Archived`, `IsActive = false`, `IsDefault = false`) whenever a template is active, default, approved, or referenced by `PrintJobs`. |
| **S7** | **Medium** | **No JSON Payload Size or Schema Bounds on `Save`** | `PrintTemplateService.cs` L493–494: `ConfigJson` is `nvarchar(max)` with no max size, max column/signature count, or string length limits. | Cap serialized JSON (e.g., 64 KB), cap `Columns <= 50`, `Signatures <= 10`, `PartyFields <= 20`, and sanitize all strings/enums in `SanitizeConfig`. |
| **S8** | **Low** | **`QuickCustomize` vs `SetDefault` Separation** | Currently `SetDefault` requires `SystemSettings.PrintTemplates.Edit` (good), and `erp-print-engine.js` L845 hides `spBtnSetDefault` unless `canDesign` is true. However, `QuickCustomize` users can temporarily print with any template in `AvailableTemplates` without profile filtering. | Keep `QuickCustomize` strictly **session-only / ephemeral** (never writes to DB or changes shared defaults). Filter `AvailableTemplates` by authorized `PrintProfile`s. |

---

## 6. TransactionType Integration Plan (Phase B)

### 6.1 Mapping to Actual ERP 2026 Entities (No Invented Codes)
- **Universal Documents (`Documents.Details`):** Bind directly to `DocumentHeader.TransactionTypeId` → `TransactionTypes.Id` (the 23 actual DB records: `SI_MAIN`, `SI_BRANCH`, `SI_MACHINES`, `SI_PARTS`, `SR_BRANCH`, `PI_MAIN`, `PI_BRANCH`, `PR_BRANCH`, `WH-RCV`, `WH-ISS`, `WH-TRF`, `TR_ISSUE`, `TR_RECEIVE`, `QUOTATION`, `DN_MAIN`, `WO_MAIN`, `PO_MAIN`, `GR_MAIN`, etc.).
- **Cash/Bank Vouchers (`CashBankVouchers.Print`):** Use `VoucherType` (`Receipt` / `Payment`) via a nullable `DocumentSubType` string (e.g. `"Receipt"`, `"Payment"`) or distinct `ReportKey` sub-qualification without inventing fake `TransactionTypes` rows.
- **Journal Entries (`JournalEntries.Details`):** Add `JournalEntries.Details` to the `Catalog` so it has dedicated default columns and template support.
- **Backward Compatibility:** `TransactionTypeId` is **nullable (`int?`)**. All existing templates (`TransactionTypeId = NULL`) continue working seamlessly as report-level fallbacks.

### 6.2 Deterministic Resolution Precedence (Adapted to Actual 2-Tier DB Hierarchy)
Because ERP 2026 models Sister Companies as rows in `Companies` (29 entities) and Branches under `Companies` (76 entities), **Company = SisterCompany** in the actual schema. The deterministic precedence for `(CompanyId, BranchId, ReportKey, TransactionTypeId?, PrintProfileId?)` is:

1. `Branch` + `ReportKey` + `TransactionType` + `PrintProfile` (Active & Default)
2. `Branch` + `ReportKey` + `TransactionType` (Active & Default, Profile = NULL/Default)
3. `Branch` + `ReportKey` + `PrintProfile` (TransactionType = NULL)
4. `Branch` + `ReportKey` (TransactionType = NULL, Profile = NULL)
5. `Company (SisterCompany)` + `ReportKey` + `TransactionType` + `PrintProfile`
6. `Company (SisterCompany)` + `ReportKey` + `TransactionType`
7. `Company (SisterCompany)` + `ReportKey` + `PrintProfile`
8. `Company (SisterCompany)` + `ReportKey`
9. `System Global` (`CompanyId=NULL, BranchId=NULL`) + `ReportKey` + `TransactionType`
10. `System Global` + `ReportKey`
11. `System Global` + `GLOBAL_DEFAULT` (Branch → Company → Global)
12. Built-in `PrintTemplateConfigDto.CreateDefault()`

### 6.3 Ambiguity Prevention
- Enforce a **filtered unique index** on SQL Server:
  `WHERE IsDefault = 1 AND Status = 2 (Active)` over `(ReportKey, COALESCE/filtered CompanyId, BranchId, TransactionTypeId, PrintProfileId)` (implemented via a deterministic computed scope key or filtered unique index + transactional unset in `SaveAsync`/`ActivateAsync`).
- In `Documents/Details.cshtml`, emit `data-print-transaction-type-id="@Model.TransactionTypeId"` and `data-print-document-id="@Model.Id"`, which `erp-print-engine.js` automatically passes to `/PrintTemplates/Resolve`.

---

## 7. Branch Metadata Integration Plan (Phase C)

### 7.1 Actual `Branch` Properties vs. Missing Database Columns

| Required Metadata Field | Exists on `Branch.cs`? | Exists on `Company.cs`? | Action |
|---|---|---|---|
| Branch Name Arabic | **Yes** (`Branch.NameAr`) | Yes (`NameAr`) | Wire directly into metadata provider |
| Branch Name English | **Yes** (`Branch.NameEn`) | Yes (`NameEn`) | Wire directly into metadata provider |
| Branch Address | **Yes** (`Branch.AddressAr`, `AddressEn`) | Yes (`AddressAr`, `AddressEn`) | Wire directly (fallback to Company if null) |
| Branch Phone | **Yes** (`Branch.Phone`) | Yes (`Phone`) | Wire directly (fallback to Company if null) |
| Branch Email | **Yes** (`Branch.Email`) | Yes (`Email`) | Wire directly (fallback to Company if null) |
| Branch Tax Registration Number | **NO (Missing)** | Yes (`Company.TaxNumber`) | **Propose separate migration** to add `Branch.TaxNumber` (`nvarchar(100)`, nullable) |
| Branch Commercial Registration Number | **NO (Missing)** | **NO (Missing)** | **Propose separate migration** to add `CommercialRegister` (`nvarchar(100)`, nullable) to `Branches` (and optionally `Companies`) |
| Branch Logo | **NO (Missing)** | **NO (Missing)** | **Propose separate migration** to add `LogoUrl` (`nvarchar(500)`, nullable) to `Branches` (and `Companies`) |

### 7.2 Designer & Engine Extensions
- Extend `ResolvePrintTemplatesResponseDto` with a `PrintBranchMetadataDto` (populated strictly from the user's authorized `Branch` and `Company`, respecting `CurrentUserContext.CanAccessBranch`).
- Add `HeaderMetadataFields` (`List<PrintHeaderFieldConfigDto>`) and `LogoSource` (`"template"` | `"branch"` | `"company"`) to `PrintTemplateConfigDto` so the designer can:
  - Toggle visibility of each Branch/Company field individually.
  - Select position (`header-right`, `header-center`, `header-left`, `sub-header`), custom label, alignment (`right`, `center`, `left`), font family, and font size.
  - Switch between Company Logo, Branch Logo, or Template-specific Logo.

---

## 8. Print Profiles Plan (Phase D)

- Introduce a `PrintProfile` entity (or seeded lookup table `PrintProfiles`):
  - Built-in seeded profiles:
    1. `DEFAULT` — Default / Standard Copy (1-click print default)
    2. `CUSTOMER_COPY` — نسخة العميل (Customer Copy)
    3. `ACCOUNTING_COPY` — نسخة الحسابات (Accounting Copy)
    4. `WAREHOUSE_COPY` — نسخة المخزن (Warehouse Copy — hides prices/totals by default)
    5. `MANAGEMENT_COPY` — نسخة الإدارة (Management Copy — includes cost/margin if authorized)
    6. `DETAILED_A4` — تفصيلي A4 (Detailed A4)
    7. `COMPACT_THERMAL` — حراري 80mm (Compact Thermal)
- Each `PrintProfile` has an optional `RequiredPermissionCode` (e.g., `Documents.ViewCost`, `SystemSettings.PrintTemplates.Profile.Management`) and `HidePricesByDefault` / `HideCostByDefault` flags.
- **UX Preservation:**
  - Clicking the main **Print** button still performs **1-click direct printing** using the user's default authorized profile.
  - The split dropdown lists only **authorized profiles** that have a template (or built-in profile preset) for one-click printing under that profile.

---

## 9. Versioning Assessment & Plan (Phase E)

Currently **no versioning exists** (`PrintTemplate` is overwritten in place).

### Proposed Lifecycle & Schema Extension
1. **Extend `PrintTemplate`** (the template header/identity: `ReportKey`, `TransactionTypeId?`, `PrintProfileId?`, `CompanyId?`, `BranchId?`, `NameAr`, `NameEn`, `IsDefault`, `IsActive`, `ActiveVersionId?`).
2. **Add `PrintTemplateVersion` entity**:
   - `Id`, `PrintTemplateId` (FK), `VersionNumber` (`int`, sequential per template), `Status` (`PrintTemplateVersionStatus` enum: `Draft = 0`, `Approved = 1`, `Active = 2`, `Archived = 3`), `ConfigJson`, `ChangeNotes`, `CreatedAt`, `CreatedByUserId`, `ApprovedAt?`, `ApprovedByUserId?`, `ActivatedAt?`, `ActivatedByUserId?`, `RowVersion`.
3. **Add `PrintJobLog` entity**:
   - `Id`, `ReportKey`, `DocumentId?`, `DocumentNumber?`, `TransactionTypeId?`, `PrintProfileId?`, `PrintTemplateId?`, `PrintTemplateVersionId?`, `CompanyId`, `BranchId`, `PrintedByUserId`, `PrintedAt`, `IsReprint`, `UsedCurrentTemplateOverride`.
4. **Rules:**
   - Editing a `Draft` updates that draft in place (with mandatory `RowVersion`).
   - Editing an `Approved` or `Active` template automatically creates a new `Draft` version (`VersionNumber + 1`), preserving all prior approved/active versions immutably.
   - **Approve / Activate** transitions status, records `ApprovedByUserId`/`ApprovedAt`, and demotes the prior `Active` version to `Archived`.
   - **Rollback** clones or reactivates a previously approved version as a new `Active` version with full audit trail.
   - **Historical Reprints:** When reprinting a document (`DocumentId` present) that has a prior `PrintJobLog`, the engine resolves the **exact `PrintTemplateVersionId` originally printed**, while offering an explicit **"طباعة بالقالب الحالي" (Print using Current Template)** toggle for users with `SystemSettings.PrintTemplates.ReprintWithCurrent` (or `Edit`) permission.

---

## 10. Exact Files Requiring Changes (Post-Approval)

### Domain
- `ERP.Domain/Entities/PrintTemplate.cs` — add `TransactionTypeId?`, `PrintProfileId?`, `DocumentSubType?`, `ActiveVersionId?`, `IsArchived`, navigation properties.
- `ERP.Domain/Entities/Branch.cs` — *(separate migration)* add `TaxNumber?`, `CommercialRegister?`, `LogoUrl?`.
- `ERP.Domain/Entities/Company.cs` — *(optional in Branch metadata migration)* add `CommercialRegister?`, `LogoUrl?`.
- **New Entities (extending existing Print domain, no duplicate services):**
  - `ERP.Domain/Entities/PrintProfile.cs`
  - `ERP.Domain/Entities/PrintTemplateVersion.cs`
  - `ERP.Domain/Entities/PrintJobLog.cs`
  - `ERP.Domain/Enums/PrintTemplateVersionStatus.cs`

### Application
- `ERP.Application/DTOs/Printing/PrintTemplateDtos.cs` — add TransactionType, Profile, Version, BranchMetadata, Language/Direction (`rtl`/`ltr`), Column `Width`/`Align`, and PrintJob DTOs.
- `ERP.Application/Interfaces/IPrintTemplateService.cs` — extend existing interface with TransactionType/Profile resolution, version workflow (`ApproveVersionAsync`, `ActivateVersionAsync`, `RollbackVersionAsync`, `ArchiveAsync`), and `LogPrintJobAsync` / historical reprint lookup.

### Infrastructure
- `ERP.Infrastructure/Data/ErpDbContext.cs` — configure new columns, relationships, filtered unique indexes, and query filters.
- `ERP.Infrastructure/Data/SeedData.cs` — seed default `PrintProfiles`, new granular permissions (`Approve`, `ReprintWithCurrent`), and initial v1 `PrintTemplateVersion` backfill for existing `PrintTemplates` rows.
- `ERP.Infrastructure/Services/PrintTemplateService.cs` — extend resolution engine, strict scope/permission checks, `RowVersion` enforcement, strict `SanitizeConfig`, versioning workflow, Branch metadata resolution, and archive-on-delete.
- **New Migrations (2 separate, cleanly scoped migrations):**
  1. `AddBranchPrintMetadata` (`Branches`: `TaxNumber`, `CommercialRegister`, `LogoUrl`; `Companies`: `CommercialRegister`, `LogoUrl`).
  2. `EnhancePrintDesignerEnterprise` (`PrintProfiles`, `PrintTemplateVersions`, `PrintJobLogs`, `PrintTemplates` extensions + data backfill for existing 3 templates).

### Web
- `ERP.Web/Controllers/PrintTemplatesController.cs` — harden `UploadLogo` (remove `.svg`, check magic bytes), add TransactionType/Profile/DocumentId parameters to `Resolve` with server-side auth, add version/approve/rollback/archive/log-job actions.
- `ERP.Web/Views/PrintTemplates/Index.cshtml` — display TransactionType, PrintProfile, Version status, Archive action, and filters.
- `ERP.Web/Views/PrintTemplates/Designer.cshtml` — add TransactionType selector, PrintProfile selector, Branch metadata & logo source controls, LTR/RTL toggle, Page Numbers toggle, Version history / Approve / Rollback panel.
- `ERP.Web/wwwroot/js/erp-print-engine.js` — fix Quick Customize `party` bug, sanitize CSS/HTML, implement RTL/LTR + `@page` page numbers + column width/align + `tfoot` preservation + TransactionType/Profile/Reprint support + offline font fallback.
- `ERP.Web/wwwroot/css/erp-print-engine.css` — add `.dir-ltr` support, theme classes (`.theme-classic/modern/compact/minimal`), multi-page `thead`/`tfoot` rules, and 80mm thermal refinements.
- `ERP.Web/Views/Documents/Details.cshtml` — add `data-print-transaction-type-id`, `data-print-document-id`, and `data-print-document-number`.
- `ERP.Web/Views/CashBankVouchers/Print.cshtml` (+ `Cheques/PrintReceipt.cshtml`, `OutgoingCheques/PrintIssue.cshtml`, `AssetDepreciation/Print.cshtml`, `CurrencyRevaluations/Print.cshtml`) — unify standalone print host with CSRF, permissions, and `erp-print-engine.js`.

### Tests
- `ERP.Tests.Unit/PrintTemplateServiceTests.cs` — expand with comprehensive unit/integration tests covering all 17 scenarios.
- `ERP.Tests.E2E/PrintDesignerE2ETests.cs` — Playwright E2E tests for multi-page print, repeated table headers, RTL/LTR, A4/A5/80mm, and PDF/print consistency.

---

## 11. Proposed Database Changes (NOT Executed Yet)

### Migration 1 (Separate — Branch Metadata): `AddBranchPrintMetadata`
- `Branches`: Add `TaxNumber nvarchar(100) NULL`, `CommercialRegister nvarchar(100) NULL`, `LogoUrl nvarchar(500) NULL`.
- `Companies`: Add `CommercialRegister nvarchar(100) NULL`, `LogoUrl nvarchar(500) NULL`.

### Migration 2 (Print Designer Extension): `EnhancePrintDesignerEnterprise`
- **Create `PrintProfiles`**: `Id (PK)`, `Code nvarchar(50) UNIQUE`, `NameAr nvarchar(150)`, `NameEn nvarchar(150)`, `RequiredPermissionCode nvarchar(150) NULL`, `HidePricesByDefault bit`, `HideCostByDefault bit`, `IsSystem bit`, `IsActive bit`, `SortOrder int`.
- **Alter `PrintTemplates`**:
  - Add `TransactionTypeId int NULL` FK → `TransactionTypes(Id)` (`ON DELETE RESTRICT`).
  - Add `DocumentSubType nvarchar(50) NULL` (for VoucherType `Receipt`/`Payment` etc.).
  - Add `PrintProfileId int NULL` FK → `PrintProfiles(Id)` (`ON DELETE RESTRICT`).
  - Add `ActiveVersionId int NULL` (no cascade cycle).
  - Add `IsArchived bit NOT NULL DEFAULT 0`.
  - Add composite index `IX_PrintTemplates_Resolution` on `(ReportKey, TransactionTypeId, PrintProfileId, CompanyId, BranchId, IsActive, IsDefault)`.
  - Add unique default enforcement via filtered unique index / scope key so two active defaults cannot coexist in the same scope.
- **Create `PrintTemplateVersions`**: `Id (PK)`, `PrintTemplateId (FK, RESTRICT)`, `VersionNumber int`, `Status int`, `ConfigJson nvarchar(max)`, `ChangeNotes nvarchar(500) NULL`, `CreatedAt`, `CreatedByUserId`, `ApprovedAt?`, `ApprovedByUserId?`, `ActivatedAt?`, `ActivatedByUserId?`, `RowVersion`. Unique index on `(PrintTemplateId, VersionNumber)`.
- **Create `PrintJobLogs`**: `Id (PK)`, `ReportKey nvarchar(150)`, `DocumentId int NULL`, `DocumentNumber nvarchar(100) NULL`, `TransactionTypeId int NULL`, `PrintProfileId int NULL`, `PrintTemplateId int NULL`, `PrintTemplateVersionId int NULL` (FK `RESTRICT`), `CompanyId int`, `BranchId int`, `PrintedByUserId nvarchar(450)`, `PrintedAt datetime2`, `IsReprint bit`, `UsedCurrentTemplateOverride bit`. Index on `(ReportKey, DocumentId, BranchId, PrintedAt DESC)`.
- **Data Backfill SQL**: For existing rows in `PrintTemplates` (`Id=3, 6, 7`), automatically insert `VersionNumber = 1, Status = Active (2)` into `PrintTemplateVersions` and set `PrintTemplates.ActiveVersionId`.

---

## 12. Test Plan (Phase G — 17 Regression Scenarios)

All tests will run with **strict branch filtering intact** (`IsSuperAdmin = false` for non-admin branch-isolation tests).

| # | Scenario | Verification Method |
|---|---|---|
| 1 | Existing default printing | Unit + E2E: 1-click print resolves active default without modal |
| 2 | Company (SisterCompany) default template | Unit: `CompanyId=1, BranchId=NULL` resolves for all Company 1 branches, hidden from Company 2 |
| 3 | Branch-specific template | Unit: `BranchId=3` overrides Company 1 default; hidden from `BranchId=4` |
| 4 | Global default fallback | Unit: unconfigured report falls back to `GLOBAL_DEFAULT` then built-in default |
| 5 | Different transaction types | Unit: `SI_MAIN` (3), `PI_MAIN` (6), `SR_BRANCH` (11), `WH-ISS` (17), `TR_ISSUE` (14) resolve distinct templates |
| 6 | Different print profiles | Unit: Customer / Accounting / Warehouse / Management / A4 / Thermal80 resolve & filter by RBAC |
| 7 | Branch logo & metadata | Unit + E2E: Branch NameAr/En, Address, Phone, Email, Tax, CR, Logo toggle/position/alignment |
| 8 | Arabic RTL & English LTR | E2E: `dir="rtl"` vs `dir="ltr"`, localized labels, mirrored alignment |
| 9 | A4, A5, and 80mm Thermal | E2E: `@page size` and layout rendering across all 3 sizes |
| 10 | Multiple pages | E2E: 80+ line document paginates cleanly with page numbers |
| 11 | Repeated table headers | E2E: `thead { display: table-header-group }` verified across page breaks |
| 12 | Unauthorized template editing | Unit + Controller: `QuickCustomize` cannot call `Save`/`SetDefault`/`Approve`; branch user cannot edit company/global template |
| 13 | Unauthorized branch access | Unit (non-SuperAdmin): cross-branch `GetById`, `Resolve`, `Save`, `Archive`, and `DocumentId` access denied |
| 14 | Historical reprinting | Unit: document printed under v1 reprints v1 after v2 is activated; authorized override prints v2 |
| 15 | Template version rollback | Unit: v1 → v2 → rollback restores v1 config as active v3 while preserving v1 & v2 audit trail |
| 16 | PDF vs browser print consistency | E2E (Playwright `Page.PdfAsync` + print media emulation): consistent margins, fonts, and table wrapping |
| 17 | All 17 existing reports/documents | Automated smoke suite verifying `ResolveForReportAsync` + column catalog + render across all 17 catalog keys + `JournalEntries.Details` |

---

## 13. Risks & Backward Compatibility

1. **Pre-Existing Unapplied Migration (`20261213112701_HardenCascadeDeleteBehavior`):**
   - Verified in `__EFMigrationsHistory`: this older unrelated migration is **not** recorded as applied because it previously failed on `FK_FiscalPeriods_FiscalYears_FiscalYearId`. Running a blanket `dotnet ef database update` will attempt to execute it and fail.
   - **Mitigation:** Do not touch `20261213112701_HardenCascadeDeleteBehavior` without separate approval; apply our new Print Designer migrations via scoped, idempotent SQL scripts (matching how `20261215134618_AddPrintTemplates` was safely applied) and keep EF `ModelSnapshot` synchronized.
2. **Existing Uncommitted Workspace Changes:**
   - `git status` shows active modifications in `DocumentsController`, `ReportsController`, `DocumentConversionService`, `TransactionTypeService`, `SeedData`, and `ErpDbContext`. All Phase B–G edits will be strictly additive and will never revert or overwrite existing changes.
3. **Existing 3 Templates in SQL Server (`Id = 3, 6, 7`):**
   - All 3 rows have `TransactionTypeId = NULL`, `PrintProfileId = NULL`, and legacy `ConfigJson`. Backfill migration will preserve them as `v1 Active` without breaking current 1-click printing.
4. **Zero Impact on Core ERP Business Logic:**
   - No changes to GL posting, inventory costing/COGS, document numbering (`CodeSequence`), or document conversion logic.

---

## Next Step — Awaiting Explicit Approval

Phase A audit is complete. **No database schema, migrations, or production files have been modified.**

Please review this report and confirm:
1. Approval to proceed with **Phase F Security Hardening + Phase B (TransactionType) + Phase C (Branch Metadata) + Phase D (Print Profiles) + Phase E (Versioning) + Phase G (Regression Tests)**.
2. Confirmation on whether **Migration 1 (`AddBranchPrintMetadata`)** should also add `CommercialRegister` and `LogoUrl` to `Companies` in addition to `Branches`.
