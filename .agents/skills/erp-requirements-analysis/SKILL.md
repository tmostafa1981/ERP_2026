---
name: erp-requirements-analysis
description: Structured requirements analysis for ERP 2026 (ASP.NET Core 8 MVC, Clean Architecture, EF Core, SQL Server). Use when scoping a new module, screen, report, or workflow change to map business rules, multi-branch isolation, RBAC permissions, accounting/audit impact, and UI/search reuse before coding.
---

# ERP 2026 Requirements Analysis

Use this skill before designing or implementing any new feature, screen, report, or business rule change in **ERP 2026**.

## 1. Context & Pre-Flight Alignment
1. Read `ERP_PROJECT_CONTEXT.md` (especially Sections 2–6 and Section 18) to verify existing invariants.
2. Identify whether the requirement touches an existing module (`Accounting`, `Cash`, `Sales`, `Purchases`, `Inventory`, `FixedAssets`, `Cheques`, `LandedCost`, `Reports`) or introduces a new aggregate.
3. Check for existing services, DTOs, and lookup endpoints before proposing new ones.

## 2. Functional & Domain Decomposition
For every requirement, explicitly document:
- **Actors & Roles**: Which user roles perform each action?
- **Workflow & States**: Draft -> Posted -> Unposted / Cancelled / Reversed, or approval states.
- **Accounting & Financial Impact**:
  - Double-entry GL impact (debit/credit accounts, local vs. foreign currency, rounding).
  - Fiscal Year & Fiscal Period boundary checks (`IsClosed`, `StartDate <= TransactionDate <= EndDate`).
  - Sub-ledger / party balance impact (`Customer`, `Vendor`, `BankAccount`, `CashBox`).
- **Inventory & Costing Impact** (if applicable): Weighted average / FIFO costing, warehouse stock availability, serials/batches.

## 3. Mandatory ERP 2026 Non-Functional Checks
- **Multi-Branch Isolation**:
  - Does the entity implement `IMustHaveBranch`?
  - Are list queries, details, edits, deletes, reports, and lookups strictly scoped to `CurrentUserContext.BranchId` (Single-Active-Branch Session Isolation Rule)?
- **RBAC Permissions**:
  - Define exact `Module.Screen.Action` keys (`View`, `Add`, `Edit`, `Delete`, `Post`, `Unpost`, `Approve`, `Cancel`, `Print`, `Export`).
  - Enforce `[HasPermission("...")]` on every controller action and `CurrentUserContext.HasPermission("...")` in Razor views.
- **Search & Lookup Reuse**:
  - Reuse `ERP.Web/wwwroot/js/erp-lookup.js` (`window.ErpLookup`) and `LookupsController` / `LookupController` with server-side pagination; never load full master tables into client dropdowns.
- **Auditability & Concurrency**:
  - Implement `IAuditableEntity` and `IConcurrencyAware` (`RowVersion`) on transactional and master entities.
- **Bilingual & Formatting**:
  - Support Arabic (`NameAr`, RTL default) and English (`NameEn`, LTR), and use `ISystemFormatService` / `window.ErpFormat` for numbers, currencies, and dates.

## 4. Acceptance Criteria Template
Produce concrete, testable acceptance criteria covering:
1. Happy-path business and accounting outcome.
2. Negative/validation cases (closed fiscal year, unbalanced entry, missing permission, cross-branch access attempt).
3. Required unit tests (`ERP.Tests.Unit`) and E2E scenarios (`ERP.Tests.E2E`).
