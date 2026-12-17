# ERP 2026 — Reusable UI Component Library

**Document**: `ERP_UI_COMPONENTS.md`  
**Scope**: All 20 standardized ERP UI components (Razor Partial Views, CSS primitives, and `ErpUI` JavaScript APIs).  
**Location**: `ERP.Web/Views/Shared/Components/` · `ERP.Web/wwwroot/css/design-system/components.css` · `ERP.Web/wwwroot/js/erp-ui.js`

---

## Component Index

| # | Component | Type | Path / API |
|---|---|---|---|
| 1 | ERP Page Header | Razor Partial + CSS | `Views/Shared/Components/_ErpPageHeader.cshtml` / `.erp-page-header` |
| 2 | ERP Action Toolbar | Razor Partial + CSS | `Views/Shared/Components/_ErpActionToolbar.cshtml` / `.erp-toolbar` |
| 3 | ERP Breadcrumb | Razor Partial + CSS | `Views/Shared/Components/_ErpBreadcrumb.cshtml` / `.erp-breadcrumb-bar` |
| 4 | ERP Text Input | CSS + Markup Standard | `.erp-field`, `.erp-label`, `.erp-input` |
| 5 | ERP Number Input | CSS + `erp-format.js` | `.erp-input.erp-num` |
| 6 | ERP Date Picker | CSS + Markup Standard | `.erp-date-input` |
| 7 | ERP Searchable Select | Select2 + `site.js` | `select.erp-select2` |
| 8 | ERP Master Data Lookup | JS + Modal (`erp-lookup.js`) | `ErpLookup.open(...)` / `.erp-lookup-group` |
| 9 | ERP Data Grid | CSS + `erp-ui.js` | `.erp-grid-wrap`, `.erp-grid`, `ErpUI.initGrid(...)` |
| 10 | ERP Pagination | Razor Partial + CSS | `Views/Shared/Components/_ErpPagination.cshtml` |
| 11 | ERP Filter Panel | Razor Partial + CSS | `Views/Shared/Components/_ErpFilterPanel.cshtml` |
| 12 | ERP Modal | Razor Partial + CSS | `Views/Shared/Components/_ErpModal.cshtml` / `.erp-modal` |
| 13 | ERP Confirmation Dialog | JS API (`erp-ui.js`) | `ErpUI.confirm(options)` |
| 14 | ERP Toast Notifications | JS API (`erp-ui.js`) | `ErpUI.toast(type, title, message)` |
| 15 | ERP Validation Messages | CSS + `site.js` | `.erp-val-summary`, `.invalid-feedback` |
| 16 | ERP Status Badge | Razor Partial + CSS | `Views/Shared/Components/_ErpStatusBadge.cshtml` / `.erp-badge` |
| 17 | ERP Loading State | Razor Partial + CSS | `Views/Shared/Components/_ErpLoadingState.cshtml` / `.erp-loading` |
| 18 | ERP Empty State | Razor Partial + CSS | `Views/Shared/Components/_ErpEmptyState.cshtml` / `.erp-empty-state` |
| 19 | ERP Error State | Razor Partial + CSS | `Views/Shared/Components/_ErpErrorState.cshtml` / `.erp-error-state` |
| 20 | ERP Keyboard Shortcuts Helper | JS API + Modal (`erp-ui.js`) | `ErpUI.registerShortcut(...)` / `Shift + ?` |

---

## Detailed Usage Guide

### 1. ERP Page Header (`_ErpPageHeader.cshtml`)
Displays the page title, optional subtitle, icon, metadata badges (e.g., Document Code, Branch, Status), and primary/secondary header actions in a clean white/subtle surface bar (no heavy dark gradients).

```cshtml
@await Html.PartialAsync("Components/_ErpPageHeader", new ERP.Web.Models.UI.ErpPageHeaderModel
{
    Title = T("فاتورة مبيعات", "Sales Invoice"),
    Subtitle = T("إدخال وتعديل المستندات المعتمدة", "Create and manage posted documents"),
    Icon = "fa-solid fa-file-invoice-dollar",
    Badges = new() { new("SI_MAIN", "neutral"), new(branchName, "info") }
})
```

### 2. ERP Action Toolbar (`_ErpActionToolbar.cshtml`)
Standardized horizontal command bar for top-of-grid actions or sticky bottom transaction footers (`.erp-toolbar`, `.erp-toolbar-sticky`). Separates primary actions from destructive actions.

### 3. ERP Breadcrumb (`_ErpBreadcrumb.cshtml`)
Rendered automatically in `_Layout.cshtml`. Views can supply multi-level breadcrumbs via `ViewData["Breadcrumbs"]` (`List<ErpBreadcrumbItem>`). Falls back cleanly to `Home › @ViewData["Title"]`.

### 4. ERP Text Input
```html
<div class="erp-field">
    <label class="erp-label" for="ReferenceNumber">
        Reference Number <span class="erp-required">*</span>
    </label>
    <input type="text" id="ReferenceNumber" name="ReferenceNumber" class="form-control erp-input" required />
</div>
```
- Standard height: `32px`, `border-radius: var(--erp-radius-sm)`, clear `:focus-visible` ring.

### 5. ERP Number Input
```html
<input type="number" step="0.01" class="form-control erp-input erp-num text-end" />
```
- Always applies `font-variant-numeric: tabular-nums; direction: ltr; unicode-bidi: isolate;`.

### 6. ERP Date Picker
```html
<div class="erp-date-wrap">
    <input type="date" class="form-control erp-input erp-date-input" required />
</div>
```
- Consistent height (`32px`), calendar indicator aligned properly in RTL and LTR.

### 7. ERP Searchable Select (`select.erp-select2`)
Auto-initialized by `site.js` (`initErpSelect2`). Supports AJAX lookups via `data-lookup-entity`, cascading resets via `data-branch-selector` / `data-gov-selector` / `data-company-selector`, and direction-aware RTL/LTR validation icons.

### 8. ERP Master Data Lookup (`erp-lookup.js`)
Dual-mode inline autocomplete + F2/button modal dialog. Fully bilingual (`ar` / `en` detected from `document.documentElement.dir`), server-side paginated, and branch-isolated via `/api/lookup/*`.
```js
ErpLookup.open({
    entity: 'item',
    extraParams: { warehouseId: 1 },
    onSelect: function (item) { /* bind selected item */ }
});
```

### 9. ERP Data Grid (`.erp-grid`)
```html
<div class="erp-grid-wrap" data-erp-grid="documentsGrid">
    <div class="erp-grid-toolbar">
        <!-- Search, Column Visibility Toggle, Export -->
    </div>
    <div class="erp-grid-scroll">
        <table class="table erp-grid">
            <thead><tr>...</tr></thead>
            <tbody>...</tbody>
        </table>
    </div>
</div>
```
- Sticky headers (`position: sticky; top: 0`), balanced row height (`36px`), hover highlight, numeric end-alignment (`.erp-col-num`), date formatting, column visibility dropdown (`ErpUI.initColumnToggle`), and horizontal scroll on narrow screens.

### 10. ERP Pagination (`_ErpPagination.cshtml`)
Server-side pagination bar displaying record range (`Showing 1–15 of 240`), page size selector, and accessible First/Prev/Page/Next/Last buttons.
```cshtml
@await Html.PartialAsync("Components/_ErpPagination", new ERP.Web.Models.UI.ErpPaginationModel
{
    CurrentPage = currentPage,
    TotalPages = totalPages,
    TotalCount = totalCount,
    PageSize = pageSize,
    BaseUrl = Url.Action("Index")!
})
```

### 11. ERP Filter Panel (`_ErpFilterPanel.cshtml`)
Collapsible filter bar with active-filter count indicator, Apply/Search primary button, and Reset button.

### 12. ERP Modal (`_ErpModal.cshtml` / `.erp-modal`)
Unified modal styling: subtle neutral header (`--erp-surface-subtle`), dark title text, `16px 20px` scrollable body, sticky action footer, and built-in `.erp-val-summary` container.

### 13. ERP Confirmation Dialog (`ErpUI.confirm`)
Promise-based bilingual confirmation modal (replaces native `confirm()` and inconsistent SweetAlert calls):
```js
const confirmed = await ErpUI.confirm({
    title: isRtl ? 'تأكيد الحذف' : 'Confirm Deletion',
    message: isRtl ? 'هل أنت متأكد من حذف هذا السجل؟' : 'Are you sure you want to delete this record?',
    confirmText: isRtl ? 'حذف' : 'Delete',
    variant: 'danger' // 'primary' | 'danger' | 'warning'
});
if (confirmed) { /* proceed */ }
```

### 14. ERP Toast Notifications (`ErpUI.toast`)
Non-blocking, ARIA-live notification stack anchored to top-end (top-left in RTL, top-right in LTR):
```js
ErpUI.toast('success', 'Saved', 'Document SI-2026-00012 saved successfully.');
ErpUI.toast('danger', 'Error', 'Total debit must equal total credit.');
```
Also automatically renders `TempData["SuccessMessage"]`, `TempData["ErrorMessage"]`, and `TempData["WarningMessage"]` if present.

### 15. ERP Validation Messages
- Summary block: `.erp-val-summary` (uses `border-inline-start: 4px solid var(--erp-danger)`).
- Field error: `.is-invalid` + `.invalid-feedback` with full RTL/LTR support for inputs, selects, Select2, and lookup groups.

### 16. ERP Status Badge (`_ErpStatusBadge.cshtml` / `.erp-badge`)
Semantic variants: `erp-badge-success`, `erp-badge-warning`, `erp-badge-danger`, `erp-badge-info`, `erp-badge-neutral`, `erp-badge-primary`. Includes optional status dot.

### 17. ERP Loading State (`_ErpLoadingState.cshtml`)
Three modes: `inline` (button/toolbar spinner), `overlay` (panel/form busy mask), and `skeleton` (table placeholder rows).

### 18. ERP Empty State (`_ErpEmptyState.cshtml`)
Centered, restrained empty state with icon, concise title, helper description, and optional primary CTA button.

### 19. ERP Error State (`_ErpErrorState.cshtml`)
Structured inline or full-panel error alert with error code/message and optional Retry button.

### 20. ERP Keyboard Shortcuts Helper (`ErpUI.shortcuts`)
Global shortcut manager supporting:
- `Ctrl + B`: Toggle Sidebar
- `Ctrl + K` or `Alt + M`: Focus Sidebar Menu Search
- `Shift + ?`: Open Keyboard Shortcuts Help Modal
- Screen-level registration via `ErpUI.registerShortcut({ keys: 'Alt+N', descriptionAr: 'إضافة سطر جديد', descriptionEn: 'Add new line', handler: fn })`.
