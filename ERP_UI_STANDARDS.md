# ERP 2026 — Permanent UI Engineering Standards

**Document**: `ERP_UI_STANDARDS.md`  
**Audience**: All developers building or migrating screens in `ERP.Web`.  
**Enforcement**: Mandatory for all new modules and incremental migrations (Phases 6–10+).

---

## 1. Non-Negotiable Technology Rules

1. **Stay on ASP.NET Core 8 MVC + Razor + Bootstrap 5.3 + jQuery + selective Vue 3**. Never introduce React, Angular, Tailwind CSS, or parallel SPAs.
2. **Zero Hardcoded Colors**: Never write hex (`#1e40af`, `#0284c7`) or `rgb()` values in Razor views or module CSS. Always use `var(--erp-*)` tokens from `wwwroot/css/design-system/tokens.css`.
3. **Zero Inline `<style>` Blocks in New/Migrated Views**: All styles belong in `wwwroot/css/design-system/` or a minimal module stylesheet that consumes `--erp-*` tokens.
4. **No Duplicate Component Primitives**: Never create new prefixes like `.xyz-header-bar`, `.xyz-kpi-strip`, `.xyz-panel`, or `.xyz-table`. Reuse `.erp-page-header`, `.erp-kpi-strip`, `.erp-panel`, and `.erp-grid`.

---

## 2. RTL / LTR & Bilingual Localization Rules

1. **Every Visible String Must Be Bilingual**:
   - Prefer `@Localizer["Key"]` backed by `SharedResource.ar.resx` and `SharedResource.en.resx`.
   - Where dynamic screen-specific labels use `T(ar, en)`, **every single label, placeholder, tooltip, validation message, and modal string** must pass through `T(ar, en)`—never leave Arabic literals in English mode or English literals in Arabic mode.
2. **Use CSS Logical Properties Exclusively**:
   - Use `margin-inline-start` / `margin-inline-end` instead of `margin-left` / `margin-right`.
   - Use `padding-inline-start` / `padding-inline-end` instead of `padding-left` / `padding-right`.
   - Use `border-inline-start` instead of `border-left`.
   - Use `text-align: start` / `text-align: end` instead of `left` / `right`.
   - In Bootstrap 5 utility classes, always use `ms-*`, `me-*`, `ps-*`, `pe-*`, `text-start`, `text-end`.
3. **Directional Icons**: Arrows/chevrons indicating navigation (Next/Previous, Back, Expand) must flip according to `isRtl`.
4. **Numbers & Codes**: All financial amounts, quantities, percentages, dates, and alphanumeric document codes must apply `.erp-num` (`tabular-nums`, `direction: ltr; unicode-bidi: isolate`).

---

## 3. Security, RBAC & Branch Isolation Rules

1. **Never Rely on UI Hiding Alone**: Every controller action must retain `[HasPermission("...")]` and server-side `CurrentUserContext.BranchId` filtering.
2. **Preserve Permission-Aware Rendering**: Always wrap action buttons, price/cost columns, and menu items in `@if (CurrentUserContext.HasPermission(...))` or `ViewBag.CanViewPrice` / `ViewBag.CanViewCost`.
3. **Preserve Organizational Context**: Never bypass `Account/SwitchCompany`, `Account/SwitchBranch`, or `Account/SwitchFiscalYear` POST flows, and never leak data from another branch into lookups or dropdowns.
4. **Preserve CSRF & Concurrency**: Keep `@Html.AntiForgeryToken()`, the global `RequestVerificationToken` prefilter, and `RowVersion` fields intact.

---

## 4. Data Grid & Performance Standards (200 Concurrent Users)

1. **Server-Side Pagination Required**: Any list view capable of exceeding 100 records (Invoices, Vouchers, Journal Entries, Items, Customers, Vendors, Audit Logs) must use server-side pagination (`Skip`/`Take` or DataTables server-side AJAX). Never serialize thousands of rows into initial HTML.
2. **Debounced Lookups**: All AJAX search inputs must debounce at `250ms–350ms` and cancel or ignore stale responses.
3. **No Duplicate Event Handlers**: Always namespace jQuery delegated events (e.g., `.off('click.erpGrid').on('click.erpGrid', ...)`) or bind once inside `DOMContentLoaded` / Vue `mounted()`.
4. **Prevent Double-Submit**: Keep `initErpDoubleClickProtection()` active on standard forms and disable submit buttons with a spinner during AJAX/Vue saves.

---

## 5. Accessibility & Keyboard Standards

1. **Visible Focus**: Never set `outline: none` without a matching `:focus-visible` ring (`var(--erp-focus-ring)`).
2. **Form Labels**: Every `<input>`, `<select>`, and `<textarea>` must have an associated `<label for="...">` or `aria-label`.
3. **Icon-Only Buttons**: Must include both `title="..."` and `aria-label="..."`.
4. **Destructive Actions**: Delete, Cancel, and Unpost actions must always use `ErpUI.confirm({ variant: 'danger', ... })` before executing.
5. **Keyboard-First Data Entry**: Transaction screens must support `Ctrl+S` (Save), `Alt+N` (Add Line), `F2` (Open Lookup when focused on a lookup field), and `Shift+?` (Shortcuts Help).

---

## 6. Screen Migration Checklist (Phase 9+)

Before marking any migrated screen complete:
- [ ] Zero inline `<style>` blocks and zero hardcoded hex colors.
- [ ] Uses `.erp-page-header`, `.erp-panel`, `.erp-grid`, `.erp-toolbar`, `.erp-badge`.
- [ ] 100% bilingual in both Arabic RTL and English LTR.
- [ ] Verified at Desktop (`1440×900`), Tablet (`768×1024`), and Mobile (`390×844`).
- [ ] All existing `data-testid` attributes and E2E tests still pass.
- [ ] Branch isolation, fiscal year validation, and RBAC guards verified unchanged.
