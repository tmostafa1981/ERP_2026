# ERP Print Designer — Phase 2A Implementation Report (`ERP_PRINT_PHASE2A_IMPLEMENTATION_REPORT.md`)

**Date:** 2026-12-16  
**Scope:** Phase 2A — Security & Authorization Hardening ONLY  
**Database Changes:** **None** (zero migrations created or applied; archiving uses existing `PrintTemplate.IsActive` & `IsDefault` columns; existing `Global → Company → Branch` hierarchy preserved).

---

## 1. Files Changed

| File | Changes Made |
|---|---|
| `ERP.Application/DTOs/Printing/PrintTemplateDtos.cs` | Added `IsAuthorized`, `HttpStatusCode`, `ErrorMessage`, `CanManageCompanyScope`, `CanManageGlobalScope`, `CanViewPrice`, `CanViewCost`, and `RestrictedColumnKeys` to `ResolvePrintTemplatesResponseDto`. |
| `ERP.Application/Interfaces/IPrintTemplateService.cs` | Extended `GetReportCatalog(int? transactionTypeId = null)`, `ResolveForReportAsync(..., int? documentId = null, int? transactionTypeId = null)`, and added `LogPrintAsync(...)`. |
| `ERP.Infrastructure/Services/PrintTemplateService.cs` | Replaced unused `IMemoryCache` with `IAuditService`; enforced strict `Global → Company → Branch` scope ownership on `SaveAsync`, `SetDefaultAsync`, `CloneAsync`, `DeleteAsync`; enforced mandatory `RowVersionBase64` with `FormatException` & conflict handling; added strict `ValidateAndSanitizeConfig` (colors, fonts, enums, `LogoUrl`, widths, collection & 64 KB bounds); added server-side `ViewPrice`/`ViewCost` financial field filtering; added server-side Document/Voucher/JournalEntry existence + branch/company + `TransactionTypeId` authorization; converted `DeleteAsync` to soft-archive (`IsActive = false, IsDefault = false`); integrated `IAuditService` across all operations + failed security attempts. |
| `ERP.Web/Controllers/PrintTemplatesController.cs` | Hardened `UploadLogo` (removed `.svg`, enforced extension + MIME + binary Magic Bytes + PNG/JPEG/WebP dimension checks `16..2048px`, server-generated filename using verified extension, path-traversal guard); updated `Resolve` to pass `documentId`/`transactionTypeId` and return HTTP 403/404 on unauthorized/missing documents; added `[HttpPost][ValidateAntiForgeryToken] LogPrint` endpoint. |
| `ERP.Web/wwwroot/js/erp-print-engine.js` | Added client-side `sanitizeColor`, `sanitizeFont`, `sanitizeLogoUrl`, and DOM-based `sanitizeHtmlFragment` (strips `<script>`, `<iframe>`, `<svg>`, `on*`, `javascript:`); enforced `restrictedColumnKeys` stripping; passed `documentId`/`transactionTypeId` to `Resolve` and aborted on 403/404; wired `LogPrint` audit POST. |
| `ERP.Web/Views/PrintTemplates/Designer.cshtml` | Removed `.svg` from `#inpLogoFile` `accept` attribute. |
| `ERP.Web/Views/Documents/Details.cshtml` | Added `data-print-document-id="@Model.Id"` and `data-print-transaction-type-id="@Model.TransactionTypeId"` to `[data-print-meta-container]`. |
| `ERP.Tests.Unit/PrintTemplateServiceTests.cs` | Expanded from 3 to 14 automated unit/controller security, concurrency, upload, sanitization, localization, and audit tests covering all 15 required scenarios. |
| `ERP.Tests.E2E/PrintDesignerPhase2ASecurityE2ETests.cs` | Added visible-browser (`Headless = false`) Playwright security test fixture. |

## 2. Exact Vulnerabilities Fixed

1. **Stored XSS via SVG Logo Upload (Critical):** Removed `.svg`; enforced PNG/JPEG/WebP binary Magic Bytes + header dimension parsing + server-generated random filenames + canonicalized path guard.
2. **CSS / Attribute Injection & Raw `innerHTML` XSS (High):** Strict hex color regex, font/enum allowlists, local raster `LogoUrl` validation (rejects `javascript:`, `data:`, `http(s):`, `..`, `.svg`), and DOM fragment sanitizer in `erp-print-engine.js`.
3. **Cross-Scope Template Mutation & Silent `CompanyId` Overwrite (High):** Enforced `CanManageGlobalScope` / `CanManageCompanyScope` / `CanManageBranchScope` on all mutations; blocked branch users from editing/deleting Company or Global templates; prevented silent `CompanyId`/`BranchId` overwrites.
4. **Bypassable Optimistic Concurrency (High):** Made `RowVersionBase64` mandatory (valid 8-byte Base64) on updates; handled `FormatException` and concurrency conflicts cleanly.
5. **Financial Field Exposure (Medium):** Enforced `Sales.SalesInvoice.ViewPrice/ViewCost`, `Purchases.PurchaseInvoice.ViewPrice/ViewCost`, and `Inventory.Documents.ViewPrice/ViewCost` server-side across Designer catalog, `Resolve`, and print engine.
6. **Direct Document ID Enumeration / Cross-Branch Resolve (Medium):** Validated document existence (404), company/branch isolation (403), module permission (403), and `TransactionTypeId` match (403) server-side in `Resolve`.
7. **Physical Deletion of Active/Default Templates (Medium):** Converted `DeleteAsync` to soft-archive (`IsActive = false, IsDefault = false`), excluded archived rows from `Resolve`, and blocked `SetDefault` on archived templates.
8. **Missing Audit Trail (Medium):** Wired existing `IAuditService` (`LogCreateAsync`, `LogUpdateAsync`, `LogDeleteAsync`, `LogAsync(AuditAction.Print)`, `LogFailedAsync`).

## 3. Build Result

- `dotnet build ERP.sln --configuration Release --no-restore`: **Build succeeded (0 Errors)**.

## 4. Remaining Risks & Out-of-Scope Notes

- **Authenticated Visible-Browser E2E Run:** The local SQL Server `ADMIN` user password differs from the default `SeedData` password (`Admin@123`), so authenticated Playwright scenarios could not sign in without modifying live DB credentials (which is prohibited). Unauthenticated visible-browser Playwright security checks (5/5) were executed and passed; authenticated visible-browser E2E can be executed immediately by setting `ERP_TEST_USER` and `ERP_TEST_PASS`.
- **Deferred to Later Phases (per Stop Condition):** TransactionType template mapping, ReportType separation, Branch metadata migration, Print Profiles, Versioning, Print Job Logs, and UI redesign were intentionally NOT implemented in Phase 2A.
