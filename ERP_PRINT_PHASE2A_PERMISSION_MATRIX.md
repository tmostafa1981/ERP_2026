# ERP Print Designer — Phase 2A Permission Matrix (`ERP_PRINT_PHASE2A_PERMISSION_MATRIX.md`)

**Date:** 2026-12-16

---

## 1. Template Management Scope Permissions (`Global → Company → Branch`)

| Operation | Unauthenticated | Branch-Restricted User (`HasAllBranches=false`) | Company Manager (`HasAllBranches=true`, non-Global Admin) | Global Admin (`HasAllBranches=true` + `SystemSettings.Roles.Edit` or `ManageGlobal`) | Verification Status |
|---|---|---|---|---|---|
| View own-scope templates (`/PrintTemplates`) | Denied (302) | Allowed (with `.View`) | Allowed (with `.View`) | Allowed | Unit: **PASS** / Unauth PW: **PASS** / Auth PW: **BLOCKED** |
| Create/Edit/SetDefault/Archive **Branch** template (own branch) | Denied (302) | Allowed (with `.Edit`/`.Delete`) | Allowed (own company) | Allowed | Unit: **PASS** / Auth PW: **BLOCKED** |
| Edit/SetDefault/Archive **Other Branch** template | Denied (302) | **Denied** + Audit Failed | Allowed (within own company) | Allowed | Unit: **PASS** / Auth PW: **BLOCKED** |
| Create/Edit/SetDefault/Archive **Company** template | Denied (302) | **Denied** + Audit Failed | Allowed (own company only) | Allowed | Unit: **PASS** / Auth PW: **BLOCKED** |
| Edit/SetDefault/Archive **Other Company** template | Denied (302) | **Denied** + Audit Failed | **Denied** + Audit Failed | Allowed (if company accessible) | Unit: **PASS** / Auth PW: **BLOCKED** |
| Create/Edit/SetDefault/Archive **Global** template | Denied (302) | **Denied** + Audit Failed | **Denied** + Audit Failed | Allowed | Unit: **PASS** / Auth PW: **BLOCKED** |
| Clone Company/Global template | Denied (302) | Allowed → **lands in own Branch scope** | Allowed → **lands in own Company scope** | Allowed | Unit: **PASS** / Auth PW: **BLOCKED** |
| Upload Logo (`.png`/`.jpg`/`.webp` valid magic bytes) | Denied (302) | Allowed (with `.Edit`) | Allowed (with `.Edit`) | Allowed | Unit: **PASS** / Unauth PW: **PASS** / Auth PW: **BLOCKED** |
| Upload Logo (`.svg` or fake magic bytes) | Denied (302) | **Rejected** | **Rejected** | **Rejected** | Unit: **PASS** / Auth PW: **BLOCKED** |

---

## 2. Document & Branch Resolve Authorization (`/PrintTemplates/Resolve`)

| Scenario | Server Check | HTTP Status | Audit Log | Verification Status |
|---|---|---|---|---|
| Valid `documentId` in user's authorized branch & module | Existence + Company + Branch + Module View + `TransactionTypeId` match | **200 OK** | `AuditAction.Print` on print | Unit: **PASS** / Auth PW: **BLOCKED** |
| `documentId` belongs to another branch | `CanAccessBranch(doc.BranchId)` fails | **403 Forbidden** | `LogFailedAsync` (`AuditAction.Print`) | Unit: **PASS** / Auth PW: **BLOCKED** |
| `documentId` does not exist | `DocumentHeader` lookup null | **404 Not Found** | `LogFailedAsync` (`AuditAction.Print`) | Unit: **PASS** / Auth PW: **BLOCKED** |
| Forged `transactionTypeId` != `doc.TransactionTypeId` | Mismatch rejected | **403 Forbidden** | `LogFailedAsync` (`AuditAction.Print`) | Unit: **PASS** / Auth PW: **BLOCKED** |
| Missing module View permission | `CanViewModuleDocuments(doc.TransactionType.Module)` fails | **403 Forbidden** | `LogFailedAsync` (`AuditAction.Print`) | Unit: **PASS** / Auth PW: **BLOCKED** |

---

## 3. Financial Field-Level Permissions Matrix

| Permission Code | Module / Report Scope | Restricted Columns Stripped Server-Side & Client-Side | Verification Status |
|---|---|---|---|
| `Sales.SalesInvoice.ViewPrice` | Sales Documents (`TransactionModule.Sales`) & `SalesReports.*` | `سعر الوحدة`, `الخصم`, `ض.ق.م (%)`, `قيمة الضريبة`, `الإجمالي الصافي`, `الإجمالي`, `الصافي`, `الضريبة` | Unit: **PASS** / Auth PW: **BLOCKED** |
| `Sales.SalesInvoice.ViewCost` | Sales Documents & `SalesReports.*` | `التكلفة`, `متوسط التكلفة`, `تكلفة الوحدة`, `إجمالي القيمة`, `تكلفة البضاعة`, `الربح`, `هامش الربح` | Unit: **PASS** / Auth PW: **BLOCKED** |
| `Purchases.PurchaseInvoice.ViewPrice` | Purchase Documents (`TransactionModule.Purchase`) & `PurchaseReports.*` | Same price/total columns above | Unit: **PASS** / Auth PW: **BLOCKED** |
| `Purchases.PurchaseInvoice.ViewCost` | Purchase Documents & `PurchaseReports.*` | Same cost/margin columns above | Unit: **PASS** / Auth PW: **BLOCKED** |
| `Inventory.Documents.ViewPrice` | Inventory/Transfer Documents & `InventoryReports.*` / `InventoryCosting.*` | Same price/total columns above | Unit: **PASS** / Auth PW: **BLOCKED** |
| `Inventory.Documents.ViewCost` | Inventory/Transfer Documents & `InventoryReports.*` / `InventoryCosting.*` | `متوسط التكلفة`, `إجمالي القيمة`, `التكلفة`, `تكلفة الوحدة`, `الربح`, `هامش الربح` | Unit: **PASS** / Auth PW: **BLOCKED** |
