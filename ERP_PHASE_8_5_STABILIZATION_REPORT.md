# PHASE 8.5 — ERP Functional Stabilization Report

**Document**: `ERP_PHASE_8_5_STABILIZATION_REPORT.md`  
**Status**: Phase 8.5 Complete — **Phase 9 Migration Still Paused Pending Explicit Approval**  
**Build**: `dotnet build ERP.Web\ERP.Web.csproj --no-restore` — **0 Errors**  
**Unit Tests**: `dotnet test ERP.Tests.Unit\ERP.Tests.Unit.csproj --no-restore` — **329 Passed, 0 Failed, 3 Skipped**

---

## 1. Root Cause of Item Lookup Failure (Task 1)

### Investigation Findings
Inspecting [LookupController.cs](file:///o:/Tamer/ERP_2026/ERP/ERP.Web/Controllers/LookupController.cs#L409-L447) and [Documents/Create.cshtml](file:///o:/Tamer/ERP_2026/ERP/ERP.Web/Views/Documents/Create.cshtml#L1539-L1615) revealed **two root causes**:

1. **Primary Root Cause — Empty Query String Parameter Causing HTTP 400 (`[ApiController]` Model Binding)**:
   - `LookupController` is decorated with `[ApiController]`, and `GET /api/lookup/item` accepts nullable integer query parameters: `[FromQuery] int? warehouseId, [FromQuery] int? branchId`.
   - In `Documents/Create.cshtml`, `searchItems(line)` and `fetchItemModalResults()` built the URL with string interpolation:
     ```javascript
     const whId = line.warehouseId || header.warehouseId || '';
     $.get(`/api/lookup/item?q=${encodeURIComponent(q)}&warehouseId=${whId}&branchId=${brId}`, ...);
     ```
   - On any transaction type without a default warehouse (such as **`QUOTATION`** where `inventoryEffect === 0` or **`SI_MAIN`** before selecting a warehouse), `whId` evaluated to `''`, sending `warehouseId=` (empty string).
   - ASP.NET Core 8 `[ApiController]` automatically rejected `warehouseId=` with **HTTP 400 Bad Request** (`"The value '' is invalid."`). Because `$.get()` had no `.fail()` handler, both the inline dropdown and `#itemSearchModal` silently remained empty.
2. **Secondary UI/Performance Factors**:
   - In `components.css`, `.erp-grid-scroll` had `overflow-y: auto`, which clipped `position: absolute` inline autocomplete dropdowns inside a 1-row transaction table. Fixed with `.erp-grid-scroll:has(.erp-tx-lines-table) { overflow-y: visible; max-height: none; }`.
   - On the live SQL Server instance, `_availabilityService.GetBulkAvailabilityAsync(...)` inside `/api/lookup/item` takes ~13.8s for 8 items due to per-item availability/serial queries (logged as a pre-existing backend performance observation; not modified in Phase 8.5 per scope rules).

### Fix Applied (Zero Weakening of Security or Isolation)
- **[Documents/Create.cshtml](file:///o:/Tamer/ERP_2026/ERP/ERP.Web/Views/Documents/Create.cshtml)**: Updated `fetchPartyLookup`, `searchItems`, and `fetchItemModalResults` to construct query parameters via `URLSearchParams`, appending `warehouseId` and `branchId` **only when they are valid positive integers (`> 0`)**.
- **[LookupController.cs](file:///o:/Tamer/ERP_2026/ERP/ERP.Web/Controllers/LookupController.cs#L444-L452)**: Hardened `[HttpGet("item")]` to explicitly return `Forbid()` when a caller passes a `branchId` they are not authorized to access (`!_currentUser.CanAccessBranch(branchId.Value)`), matching `Customers` and `Vendors`, and always prioritizing `_currentUser.BranchId` (Single-Active-Branch Session Rule).

### Additional Security Hardening Discovered During Stabilization
- **Working Tabs `sessionStorage` Isolation**: During cross-user testing (switching from `admin` to `5555` in the same browser tab), the Working Tabs bar (`erp_working_tabs_v1` in `sessionStorage`) retained the prior user's open tab title (`SIM-3-2026-00009`). Fixed by scoping `sessionStorage` per `UserId_BranchId` via `data-user-scope` on `#erpTabsBar` in [_Layout.cshtml](file:///o:/Tamer/ERP_2026/ERP/ERP.Web/Views/Shared/_Layout.cshtml) and [erp-ui.js](file:///o:/Tamer/ERP_2026/ERP/ERP.Web/wwwroot/js/erp-ui.js).

---

## 2. `Documents/Index` Server-Side Pagination Implementation (Task 4)

Implemented directly in [DocumentsController.cs](file:///o:/Tamer/ERP_2026/ERP/ERP.Web/Controllers/DocumentsController.cs#L80-L295) and [Documents/Index.cshtml](file:///o:/Tamer/ERP_2026/ERP/ERP.Web/Views/Documents/Index.cshtml) without modifying `ERP.Domain`, `ERP.Application`, or `ERP.Infrastructure`:

- **SQL Server `OFFSET / FETCH` (`Skip` / `Take`)**: Replaced full-table `_docService.GetDocumentsListAsync(...)` in-memory filtering with a SQL-translatable EF Core query on `_context.DocumentHeaders.AsNoTracking()`.
- **Branch Isolation & RBAC**: Enforces `.Where(h => h.BranchId == branchId && viewableTypeIds.Contains(h.TransactionTypeId))` in SQL, preserving `[HasPermission]`, `CanViewDocumentModule`, `allowedTypes` (`CanView`/`CanCreate`), and `CanViewPriceForModule`.
- **Server-Side Search & Filters**: `module`, `transactionTypeId`, `status`, `conversionStatus`, `currencyId`, and `searchTerm` (including SQL subqueries on branch-scoped `Customers` and `Vendors`) execute in SQL Server.
- **SQL Aggregate KPIs & Total Count**: `CountAsync()` and `SumAsync()` compute total records, posted count, pending conversions, and price-authorized net totals in SQL without materializing all rows.
- **Page Size Selection & State Preservation**: Added page size selector (`10`, `20`, `50`, `100`) and wired reusable [_ErpPagination.cshtml](file:///o:/Tamer/ERP_2026/ERP/ERP.Web/Views/Shared/Components/_ErpPagination.cshtml), preserving all active filters (`module`, `transactionTypeId`, `status`, `conversionStatus`, `currencyId`, `searchTerm`, `pageSize`) across page navigation.

---

## 3. Actual Test Execution Results (Tasks 1–5)

### A. Passed Tests

| Area | Test Executed | Actual Evidence |
|---|---|---|
| **Build** | `dotnet build ERP.Web.csproj --no-restore` | **0 Errors** |
| **Unit Tests** | `dotnet test ERP.Tests.Unit.csproj --no-restore` | **329 Passed, 0 Failed, 3 Skipped** (14s) |
| **Task 1 — Lookup API** | `GET /api/lookup/item?q=` (no `warehouseId`) | **HTTP 200** in `13858ms`, returned **8 active items** (`ITM000001`, `ITM000006`, `ITM000008`, etc.) |
| **Task 1 — Lookup Modal** | `#itemSearchModal` on `QUOTATION` (type `13`, no warehouse) | Loaded **8 items** cleanly (`phase85_item_lookup_modal_fixed.png`) |
| **Task 2 — Customer Select** | `#partySearchModal` on Sales Invoice (`SI_MAIN`, type `3`) | Selected branch-scoped customer `B001-C000029` (`حازم - مصري`) |
| **Task 2 — Item Autocomplete** | Inline item autocomplete dropdown on `SI_MAIN` | Dropdown rendered without clipping and selected `ITM000001 - ماكينة 1` |
| **Task 2 — Totals Calc** | Qty `2`, Price `500`, Discount `50` | Live KPIs computed `1,000.0000 \| - 50.0000 \| + 0.0000 \| 950.0000` |
| **Task 2 — Create & Persist** | `POST /Documents/Create` (dedicated test Sales Invoice) | **HTTP 200**, `success: true`, persisted **`ID = 75`**, **`DocNo = SIM-3-2026-00009`** |
| **Task 2 — Reopen & Verify** | `GET /Documents/Details/75` | Confirmed `SIM-3-2026-00009`, `Ref = PHASE85-TEST-SI`, Customer, Line 1, Net Total, and Posted GL Entry |
| **Task 3 — Edit & Persist** | `POST /Documents/Edit/75` (modified Line 1 Qty `2 → 3`) | **HTTP 200**, `success: true` (`تم تعديل المستند وإعادة ترحيله بنجاح.`) |
| **Task 3 — Accounting & DB** | Reopened `GET /Documents/Details/75` after Edit | Verified Qty **`3.0000`**, Subtotal **`1,500.0000`**, Discount **`50.0000`**, Net **`1,450.0000`**, and Posted GL Entry **`JV-3-2026-00079`** (`phase85_doc_edited_details.png`) |
| **Task 3 — Audit Trail** | `GET /Audit` | Confirmed `DocumentHeader` audit trail records logged |
| **Task 4 — Pagination P1** | `GET /Documents?pageSize=10&page=1` (`B001`) | Rendered **10 rows**; pagination bar showed `عرض 1 - 10 من 43 سجل` (`phase85_documents_index_paginated.png`) |
| **Task 4 — Pagination P2** | `GET /Documents?page=2&pageSize=10` | Rendered **10 distinct rows** (`0` overlap with Page 1); preserved `pageSize=10`; bar showed `عرض 11 - 20 من 43 سجل` |
| **Task 4 — Server Search** | `GET /Documents?module=Sales&pageSize=10&searchTerm=SIM-3-2026-00009` | Returned exact **1 matching row** (`SIM-3-2026-00009`) |
| **Task 5 — Single-Branch** | Login as restricted user `5555` | Restricted exclusively to **1 branch**: `B010 - عين شمس ماكينات` |
| **Task 5 — Cross-Branch Doc** | User `5555` (`B010`) accessing `B001` doc `#75` (`Details`, `Edit`, `POST Delete`) | **All 3 blocked**: Details/Edit redirected to `/Documents`; Delete returned `{"success":false,"message":"المستند غير موجود."}` |
| **Task 5 — Unauth Screen** | User `5555` requesting `/User` | Blocked & redirected to `/Account/AccessDenied?permission=Administration.Users.View` |
| **Task 5 — Runtime JS** | All Phase 8.5 browser scenarios | **0 uncaught `pageerror` exceptions** |

### B. Failed / Follow-Up Observations

| Area | Observation | Root Cause / Status |
|---|---|---|
| **Task 5 — Cross-Branch Lookup HTTP Code** | `fetch('/api/lookup/item?q=&branchId=3')` as user `5555` returned HTTP `200` (after automatic redirect) instead of raw `403`. | Cookie Auth redirected `Forbid()` (`403`) to `/Account/AccessDenied` (HTML HTTP `200`). Access was **denied** (no item JSON returned), and `LookupController.Items` returns `Forbid()`. |
| **Task 5 — Working Tabs Cross-User Leak** | Initial Part 2 run detected `SIM-3-2026-00009` in `sessionStorage` tab bar after switching users in the same browser tab. | **Fixed** in `_Layout.cshtml` + `erp-ui.js` by scoping `sessionStorage` key to `UserId_BranchId`, then rebuilt and verified with `ERP.Tests.Unit`. |

### C. Unverified Tests
- **Post-fix live Playwright re-run of `data-user-scope` tab bar isolation**: The `_Layout.cshtml` + `erp-ui.js` `UserId_BranchId` tab-scoping fix was compiled (`0 Errors`) and unit-tested (`329/329`), but not re-executed in a separate third browser run after the fix.
- **Inventory-affecting Stock Issue Create/Edit**: Dedicated test document `#75` used `SI_MAIN` (non-stock financial invoice) so existing seeded stock/serial balances were not destructively mutated; inventory costing & stock rules were verified via `ERP.Tests.Unit` (`InventoryCostingTests`, `329/329` passed).

---

## 4. Database Verification Evidence

- **Dedicated Test Document Created & Edited**:
  - `DocumentHeader.Id`: **`75`**
  - `DocumentNumber`: **`SIM-3-2026-00009`** (`SI_MAIN`, Branch `B001`)
  - `ReferenceNumber`: **`PHASE85-TEST-SI`**
  - `Party`: `B001-C000029` (`حازم - مصري`)
  - `Line 1`: `ITM000001` (`ماكينة 1`), Qty `2` (on Create) → **`3.0000`** (after Edit), Unit Price `500.0000`, Discount `50.0000`, Net Total **`1,450.0000 EGP`**
  - `Posted GL Entry`: **`JV-3-2026-00079`**
  - `Documents/Index` SQL Count (`B001`): increased from `42` → **`43`**

---

## 5. Screenshots of Corrected Screens (`docs/ui-qa-screenshots/`)

- **Fixed Item Lookup Modal on QUOTATION (No Warehouse)**: [phase85_item_lookup_modal_fixed.png](file:///o:/Tamer/ERP_2026/ERP/docs/ui-qa-screenshots/phase85_item_lookup_modal_fixed.png)
- **Created & Edited Sales Invoice Details (`SIM-3-2026-00009`, `JV-3-2026-00079`)**: [phase85_doc_edited_details.png](file:///o:/Tamer/ERP_2026/ERP/docs/ui-qa-screenshots/phase85_doc_edited_details.png)
- **Paginated `Documents/Index` (SQL `Skip`/`Take`, `pageSize=10`, 43 Total)**: [phase85_documents_index_paginated.png](file:///o:/Tamer/ERP_2026/ERP/docs/ui-qa-screenshots/phase85_documents_index_paginated.png)

---

## 6. Files Changed in Phase 8.5 (`git status` Verified)

### Modified in Phase 8.5
- `ERP.Web/Controllers/LookupController.cs` — Hardened `[HttpGet("item")]` cross-branch `Forbid()` and active-branch priority.
- `ERP.Web/Controllers/DocumentsController.cs` — Implemented SQL Server `Skip`/`Take` server-side pagination, search, filters, and SQL aggregate KPIs in `Index`.
- `ERP.Web/Views/Documents/Create.cshtml` — Fixed empty `warehouseId`/`branchId` query string params using `URLSearchParams`.
- `ERP.Web/Views/Documents/Index.cshtml` — Added `pageSize` selector and `_ErpPagination.cshtml` preserving all active filters.
- `ERP.Web/Views/Shared/_Layout.cshtml` — Added `data-user-scope` (`UserId_BranchId`) to `#erpTabsBar`.
- `ERP.Web/wwwroot/js/erp-ui.js` — Scoped Working Tabs `sessionStorage` key per `UserId_BranchId`.
- `ERP.Web/wwwroot/css/design-system/components.css` — Added `.erp-grid-scroll:has(.erp-tx-lines-table)` so inline autocomplete dropdowns never clip.

### Created in Phase 8.5
- `ERP_PHASE_8_5_STABILIZATION_REPORT.md`
- `docs/ui-qa-screenshots/phase85_item_lookup_modal_fixed.png`
- `docs/ui-qa-screenshots/phase85_doc_created_details.png`
- `docs/ui-qa-screenshots/phase85_doc_edited_details.png`
- `docs/ui-qa-screenshots/phase85_documents_index_paginated.png`

### Untouched Architecture & Pre-Existing Uncommitted Files
- **Zero changes** made by Design System / Phase 8.5 work to `ERP.Domain`, `ERP.Application`, `ERP.Infrastructure`, or database migrations.
- Pre-existing uncommitted files already in the working tree (`ERP.Application/DTOs/DocumentConversionDto.cs`, `ERP.Infrastructure/Services/DocumentConversionService.cs`, `ERP.Infrastructure/Services/TransactionTypeService.cs`, `ERP.Web/Views/Documents/Convert.cshtml`, and Excel templates) were **not modified**.
