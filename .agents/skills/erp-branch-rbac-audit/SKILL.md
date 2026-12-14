---
name: erp-branch-rbac-audit
description: Multi-branch data isolation, RBAC permission enforcement, and server-side lookup security audit for ERP 2026. Use when reviewing or implementing controllers, services, EF Core filters, Razor views, reports, or lookup endpoints.
---

# ERP 2026 Branch Isolation & RBAC Security Audit

Use this skill to verify that every endpoint, service, report, and lookup strictly enforces **ERP 2026** branch isolation and RBAC rules.

## 1. Strict Single-Active-Branch Isolation
- **Entity Contract**: Branch-owned entities must implement `IMustHaveBranch` (`int BranchId`).
- **EF Core Global Query Filters**: `ErpDbContext.ConfigureGlobalBranchFilter<T>` filters by `CurrentBranchId <= 0 || e.BranchId == CurrentBranchId`. Child entities (`JournalEntryLine`, `VoucherLine`, `DocumentAdjustmentLine`, `ChequeDepositLine`, etc.) must inherit isolation via their parent header filter.
- **ChangeTracker Guard**: `ApplyBranchSecurity()` in `SaveChanges`/`SaveChangesAsync` enforces `BranchId = CurrentBranchId` on insert and blocks `BranchId` modification on update for non-superadmins.
- **Session Rule**: Even when `HasAllBranches == true`, active transaction screens, master data screens, reports, and lookups must scope strictly to `ICurrentUserContext.BranchId`. Never trust `BranchId` from query strings, form posts, or AJAX payloads without `CanAccessBranch` and active-session validation.

## 2. Server-Side RBAC Authorization
- **Controller Enforcement**: Every MVC and API action must declare `[HasPermission("Module.Screen.Action")]` (evaluated by `PermissionAuthorizationFilter` checking authentication, valid session `CompanyId`/`BranchId`/`FiscalYearId`, and `Permission` claims).
- **AJAX vs. Page Responses**: Unauthenticated -> `401` (AJAX) or redirect to `Account/Login`; invalid session -> `400`/redirect; missing permission -> `403` (AJAX) or `Account/AccessDenied`.
- **UI Checks Are Not Security**: `CurrentUserContext.HasPermission(...)` in Razor views only hides UI controls and never replaces `[HasPermission]` on the server.
- **Payment Method Permissions**: Voucher operations (`Create`, `Edit`, `Post`, `Unpost`, `Delete`, `Cancel`) must validate every line's `PaymentMethod` via `IPaymentMethodPermissionService`.

## 3. Lookup & Search Security (`erp-lookup.js`)
- Reuse `window.ErpLookup` (`ERP.Web/wwwroot/js/erp-lookup.js`) with `LookupsController` / `LookupController` (`ILookupService`) and server-side pagination; never load full customer/vendor/item/account tables into client dropdowns.
- Verify lookups filter out other branches' records and restrict `GLAccount` to `BranchId == null || BranchId == CurrentBranchId`.
