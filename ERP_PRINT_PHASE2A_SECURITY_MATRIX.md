# ERP Print Designer — Phase 2A Security Matrix (`ERP_PRINT_PHASE2A_SECURITY_MATRIX.md`)

**Date:** 2026-12-16

---

## 1. Endpoint Authorization & Controls Matrix

| Endpoint | HTTP | Auth & RBAC | Anti-Forgery | Server-Side Guards Enforced | Audit Logged |
|---|---|---|---|---|---|
| `/PrintTemplates/Index` | GET | `[Authorize]` + `SystemSettings.PrintTemplates.View` | N/A | Company/Branch scoped list (`GetAllAsync`) | Read |
| `/PrintTemplates/Designer` | GET | `[Authorize]` + `SystemSettings.PrintTemplates.Edit` | N/A | Financial field catalog filtered by `ViewPrice`/`ViewCost`; branch/company scope check on `GetByIdAsync` | Read |
| `/PrintTemplates/Resolve` | GET | `[Authorize]` | N/A | Validates `documentId` existence (**404**), company/branch isolation (**403**), module view permission (**403**), `transactionTypeId` integrity (**403**); filters `ViewPrice`/`ViewCost` columns & returns `RestrictedColumnKeys` | `LogFailedAsync` on 403/404 |
| `/PrintTemplates/LogPrint` | POST | `[Authorize]` | `[ValidateAntiForgeryToken]` | Re-validates document authorization if `documentId` supplied | `AuditAction.Print` |
| `/PrintTemplates/Save` | POST | `[Authorize]` + `SystemSettings.PrintTemplates.Edit` | `[ValidateAntiForgeryToken]` | Scope ownership (`Global`/`Company`/`Branch`), mandatory 8-byte `RowVersionBase64` on edit, no silent `CompanyId`/`BranchId` overwrite, strict config & URL validation, 64 KB cap | `LogCreateAsync` / `LogUpdateAsync` / `LogFailedAsync` |
| `/PrintTemplates/SetDefault` | POST | `[Authorize]` + `SystemSettings.PrintTemplates.Edit` | `[ValidateAntiForgeryToken]` | Scope ownership check; rejects archived (`!IsActive`) templates | `LogUpdateAsync` / `LogFailedAsync` |
| `/PrintTemplates/Clone` | POST | `[Authorize]` + `SystemSettings.PrintTemplates.Edit` | `[ValidateAntiForgeryToken]` | Source visibility check; cloned copy always created in user's own authorized scope | `LogCreateAsync` |
| `/PrintTemplates/Delete` | POST | `[Authorize]` + `SystemSettings.PrintTemplates.Delete` | `[ValidateAntiForgeryToken]` | Scope ownership check; **soft-archives** (`IsActive=false, IsDefault=false`) instead of physical delete | `LogDeleteAsync` / `LogFailedAsync` |
| `/PrintTemplates/UploadLogo` | POST | `[Authorize]` + `SystemSettings.PrintTemplates.Edit` | `[ValidateAntiForgeryToken]` | Rejects `.svg`; validates extension + MIME + PNG/JPEG/WebP Magic Bytes + dimensions (`16..2048px`) + 2 MB cap + random filename + path-traversal guard | N/A (validated before write) |

---

## 2. Scope Ownership Matrix (`Global → Company → Branch`)

| User Role / Scope | Global Template (`CompanyId=NULL`) | Company Template (`BranchId=NULL`) | Own Branch Template | Other Branch / Company Template |
|---|---|---|---|---|
| **Global Admin** (`HasAllBranches` + `Roles.Edit`/`ManageGlobal`) | Read, Edit, SetDefault, Archive, Clone | Read, Edit, SetDefault, Archive, Clone | Read, Edit, SetDefault, Archive, Clone | Read/Manage if company accessible |
| **Company / Multi-Branch Manager** (`HasAllBranches`, non-Global Admin) | Read, Clone (to own scope) — **Cannot Edit/Delete** | Read, Edit, SetDefault, Archive, Clone | Read, Edit, SetDefault, Archive, Clone | Denied |
| **Branch-Restricted User** (`HasAllBranches = false`) | Read, Clone (to own branch) — **Cannot Edit/Delete** | Read, Clone (to own branch) — **Cannot Edit/Delete** | Read, Edit, SetDefault, Archive, Clone (if permitted) | **Denied (403/Hidden)** |

---

## 3. Financial Field-Level Permissions Matrix

| Document / Report Scope | Price Permission | Cost Permission | Server-Side Enforcement |
|---|---|---|---|
| Sales Documents (`TransactionModule.Sales`) & `SalesReports.*` | `Sales.SalesInvoice.ViewPrice` | `Sales.SalesInvoice.ViewCost` | Stripped from Designer catalog, `Resolve` configs, and `RestrictedColumnKeys` |
| Purchase Documents (`TransactionModule.Purchase`) & `PurchaseReports.*` | `Purchases.PurchaseInvoice.ViewPrice` | `Purchases.PurchaseInvoice.ViewCost` | Stripped from Designer catalog, `Resolve` configs, and `RestrictedColumnKeys` |
| Inventory & Transfer Documents (`TransactionModule.Inventory`/`Transfer`) & `InventoryReports.*`/`InventoryCosting.*` | `Inventory.Documents.ViewPrice` | `Inventory.Documents.ViewCost` | Stripped from Designer catalog, `Resolve` configs, and `RestrictedColumnKeys` |
