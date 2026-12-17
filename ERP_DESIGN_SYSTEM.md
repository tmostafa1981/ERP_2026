# ERP 2026 — Enterprise Design System Specification

**Document**: `ERP_DESIGN_SYSTEM.md`  
**Status**: Official Design System Architecture (Source of Truth)  
**Design Style**: Hybrid Enterprise (SAP Fiori workflow clarity + Microsoft Dynamics 365 modern ergonomics + Oracle Fusion Cloud financial precision)  
**Density**: Balanced Enterprise  
**Technology**: ASP.NET Core 8 MVC, Razor Views & Partial Views, Bootstrap 5.3 (RTL/LTR), CSS3 Custom Properties, jQuery 3.6, Vue 3 (selective transaction editors)

---

## 1. Design Principles

1. **Productivity Over Decoration**: Every pixel serves operational clarity. No marketing gradients, oversized hero banners, or decorative animations.
2. **Visual Consistency Across Modules**: Accounting, Sales, Purchases, Inventory, Cash/Bank, Fixed Assets, Master Data, and Reports share one unified token set and component grammar.
3. **Direction-First Internationalization (RTL/LTR)**: Arabic (`ar-EG`, RTL) and English (`en-US`, LTR) are first-class citizens powered by CSS Logical Properties (`margin-inline`, `padding-inline`, `border-inline-start`, `inset-inline-start`).
4. **Balanced Enterprise Density**: High information density without crowding—engineered for 8-hour daily accounting and order-entry sessions.
5. **Theme-Ready Architecture**: Zero hardcoded hex colors in component or page styles. All colors reference semantic CSS custom properties under `:root` (`[data-theme="light"]`) with `[data-theme="dark"]` prepared.
6. **Zero Business-Logic Compromise**: UI modernization never alters branch isolation (`CurrentBranchId`), RBAC (`[HasPermission]`), fiscal year guards, optimistic concurrency (`RowVersion`), or audit logging.

---

## 2. Color System & Semantic Tokens

All tokens live centrally in `ERP.Web/wwwroot/css/design-system/tokens.css`.

### 2.1 Brand & Accent Palette

| Token | Light Value | Role |
|---|---|---|
| `--erp-primary` | `#0F294A` | Deep Enterprise Navy — primary actions, active focus accents, brand anchors |
| `--erp-primary-hover` | `#163A66` | Primary hover state |
| `--erp-primary-active` | `#0A1D36` | Primary pressed state |
| `--erp-primary-subtle` | `#EBF2FA` | Tinted surface for selected rows, active badges |
| `--erp-secondary` | `#1D63B8` | Professional Blue — links, interactive controls, secondary emphasis |
| `--erp-secondary-hover` | `#175199` | Secondary hover state |
| `--erp-secondary-subtle` | `#EFF6FF` | Subtle blue tint |

### 2.2 Neutral & Surface Palette

| Token | Light Value | Role |
|---|---|---|
| `--erp-bg` | `#F4F6F9` | Soft Neutral Gray — application workspace canvas |
| `--erp-surface` | `#FFFFFF` | Pure White — cards, panels, modals, inputs, tables |
| `--erp-surface-subtle` | `#F8FAFC` | Table headers, panel headers, zebra stripes |
| `--erp-surface-hover` | `#F1F5F9` | Row hover, interactive list item hover |
| `--erp-border` | `#D8E0EA` | Default structural border (panels, inputs, grids) |
| `--erp-border-subtle` | `#E8EDF3` | Internal row dividers, subtle separators |
| `--erp-border-strong` | `#B8C5D6` | Emphasized input borders, table header underlines |
| `--erp-text-primary` | `#0F172A` | Dark Navy — primary headings, body copy, financial figures |
| `--erp-text-secondary` | `#475569` | Muted Slate — labels, metadata, secondary descriptions |
| `--erp-text-muted` | `#64748B` | Placeholders, helper text, timestamps |
| `--erp-text-inverse` | `#FFFFFF` | Text on primary/dark surfaces |

### 2.3 Semantic Status Palette

| Semantic Role | Text / Accent Token | Subtle Background Token | Border Token |
|---|---|---|---|
| **Success** (Posted, Active, Balanced) | `--erp-success: #157347` | `--erp-success-subtle: #E9F7EF` | `--erp-success-border: #B7E4C7` |
| **Warning** (Draft, Pending, Reorder) | `--erp-warning: #B45309` | `--erp-warning-subtle: #FEF3C7` | `--erp-warning-border: #FCD34D` |
| **Danger** (Cancelled, Unbalanced, Error) | `--erp-danger: #C81E1E` | `--erp-danger-subtle: #FEF2F2` | `--erp-danger-border: #FECACA` |
| **Info** (System Notice, Reference) | `--erp-info: #0369A1` | `--erp-info-subtle: #E0F2FE` | `--erp-info-border: #BAE6FD` |

### 2.4 Shell & Sidebar Tokens

| Token | Value | Role |
|---|---|---|
| `--erp-sidebar-bg` | `#0B192C` | Deep Navy navigation rail |
| `--erp-sidebar-brand-bg` | `#071120` | Sidebar brand header |
| `--erp-sidebar-surface-hover` | `#152945` | Menu item hover |
| `--erp-sidebar-surface-active` | `#1C375C` | Active menu item background |
| `--erp-sidebar-accent` | `#3B82F6` | Active indicator bar (`border-inline-start`) |
| `--erp-sidebar-text` | `#CBD5E1` | Default navigation text |
| `--erp-sidebar-text-muted` | `#94A3B8` | Group headers & icons |
| `--erp-topbar-bg` | `#FFFFFF` | Unified top header bar |

### 2.5 Dark Theme Readiness
`tokens.css` defines a `[data-theme="dark"]` block overriding surface, background, border, text, and subtle semantic tokens. Switching `document.documentElement.dataset.theme = 'dark'` will automatically re-skin every token-backed component without rewriting stylesheets.

---

## 3. Typography System

### 3.1 Font Families
- **Arabic (`html[dir="rtl"]`)**: `'Cairo', 'Segoe UI', Tahoma, sans-serif` (weights: 400, 500, 600, 700)
- **English (`html[dir="ltr"]`)**: `'Inter', 'Segoe UI', -apple-system, BlinkMacSystemFont, sans-serif` (weights: 400, 500, 600, 700)
- **Monospace / Codes**: `'JetBrains Mono', 'Cascadia Code', Consolas, monospace`

### 3.2 Type Scale (Balanced Enterprise Density)

| Role | Token | Size | Weight | Line Height |
|---|---|---:|---:|---:|
| Page Title (`h1` / `.erp-page-title`) | `--erp-text-xl` | `18px` (`1.125rem`) | `700` | `1.3` |
| Section / Panel Title | `--erp-text-md` | `14px` (`0.875rem`) | `600` | `1.35` |
| Body / Default UI | `--erp-text-base` | `13px` (`0.8125rem`) | `400` | `1.45` |
| Table Cell / Form Control | `--erp-text-sm` | `12.5px` (`0.78125rem`) | `400` | `1.4` |
| Label / Badge / Breadcrumb | `--erp-text-xs` | `11.5px` (`0.71875rem`) | `600` | `1.3` |
| KPI Figure | `--erp-text-kpi` | `17px` (`1.0625rem`) | `700` | `1.2` |

### 3.3 Financial & Tabular Numbers
All currency amounts, quantities, exchange rates, account numbers, and document codes **must** use `.erp-num`:
```css
.erp-num {
    font-variant-numeric: tabular-nums;
    direction: ltr;
    unicode-bidi: isolate;
    white-space: nowrap;
}
```
This guarantees vertical decimal alignment across table columns in both Arabic RTL and English LTR modes.

---

## 4. Spacing, Sizing & Layout Geometry

### 4.1 4px Spacing Scale
`--erp-space-1: 4px`, `--erp-space-2: 8px`, `--erp-space-3: 12px`, `--erp-space-4: 16px`, `--erp-space-5: 20px`, `--erp-space-6: 24px`, `--erp-space-8: 32px`.

### 4.2 Standard Component Dimensions

| Element | Token | Standard Dimension |
|---|---|---|
| Top Header Height | `--erp-topbar-height` | `52px` |
| Workspace Tabs Bar Height | `--erp-tabs-height` | `34px` |
| Breadcrumb Bar Height | `--erp-breadcrumb-height` | `34px` |
| Footer Height | `--erp-footer-height` | `30px` |
| Sidebar Expanded Width | `--erp-sidebar-width` | `256px` |
| Sidebar Collapsed Rail Width | `--erp-sidebar-collapsed-width` | `64px` |
| Standard Form Input / Select Height | `--erp-control-height` | `32px` (dense grid: `28px`) |
| Primary / Toolbar Button Height | `--erp-btn-height` | `32px` |
| Data Grid Header Row Height | `--erp-table-head-height` | `36px` |
| Data Grid Body Row Height | `--erp-table-row-height` | `36px` (transaction line: `34px`) |
| Dialog / Modal Body Padding | `--erp-modal-padding` | `16px 20px` |

### 4.3 Border Radius, Shadows & Icons
- **Border Radius**: `--erp-radius-sm: 4px` (inputs, buttons, badges), `--erp-radius-md: 6px` (panels, cards, dropdowns), `--erp-radius-lg: 8px` (modals). Never use pill/oversized `16px+` corners on enterprise containers.
- **Shadows**: `--erp-shadow-xs: 0 1px 2px rgba(15, 23, 42, 0.05)`, `--erp-shadow-sm: 0 2px 6px rgba(15, 23, 42, 0.07)`, `--erp-shadow-md: 0 8px 24px rgba(15, 23, 42, 0.12)` (dropdowns/modals).
- **Icons**: Standardized on **FontAwesome 6 Free** (`fa-solid` / `fa-regular`). Standard sizes: `14px` (inline/buttons), `15px` (sidebar), `16px` (panel headers), `20px` (empty states). Do not mix Bootstrap Icons.

---

## 5. Application Shell Architecture

```
┌──────────────┬─────────────────────────────────────────────────────────────┐
│              │ TOP HEADER (52px): Sidebar Toggle | Company/Sister Co. |    │
│   SIDEBAR    │ Branch Switcher | Fiscal Year | Language | Alerts | User    │
│  (256px /    ├─────────────────────────────────────────────────────────────┤
│   64px rail) │ WORKING TABS BAR (34px): Open Screens + Close + New Tab     │
│              ├─────────────────────────────────────────────────────────────┤
│  - Brand     │ BREADCRUMB BAR (34px): Home › Module › Screen | Status      │
│  - Menu      ├─────────────────────────────────────────────────────────────┤
│    Search    │                                                             │
│  - Grouped   │                 MAIN WORKSPACE (.erp-content)               │
│    Modules   │       Page Header → Filter/Header Panel → Grid/Totals       │
│    (RBAC)    │                                                             │
│              ├─────────────────────────────────────────────────────────────┤
│              │ FOOTER (30px): App Name | Company | Branch | Version        │
└──────────────┴─────────────────────────────────────────────────────────────┘
```

### Shell Guarantees
- **Single-line Top Header**: All context chips use `white-space: nowrap` and `text-overflow: ellipsis` with `max-width` caps so no element wraps or clips. On mobile (`< 768px`), Company, Branch, and Fiscal Year switchers remain accessible inside the User/Context drawer menu.
- **Unified Sidebar Collapse**: One state model (`expanded` ↔ `collapsed` rail on desktop, off-canvas drawer on `< 992px`), triggered by both the topbar toggle and `Ctrl + B`, persisted in `localStorage`.
- **Active Route & Auto-Expand**: JavaScript matches the current URL path + query parameters (`module`, `type`) against sidebar links, highlights the active item, and auto-expands its parent module submenu.
- **Sidebar Menu Search**: Real-time client-side filter input at the top of the sidebar searches both Arabic and English menu labels and auto-expands matching groups.
- **Working Tabs Bar**: Tracks recently opened ERP screens in `sessionStorage`, highlights the active screen, supports one-click switching and closing (`×`), and respects existing server navigation & RBAC rules.

---

## 6. Transaction Screen Standard Layout

Every ERP transaction screen (Sales Invoices, Purchase Invoices, Receipt/Payment Vouchers, Journal Entries, Inventory Receipts/Issues, Transfers) follows a 5-zone vertical rhythm:

1. **Navigation & Page Header**: `_TransactionNavigationBar` (First / Prev / Next / Last / Quick Search) + compact `_ErpPageHeader` (Document Type, Document Number, Branch badge, Status badge, Switch Type / Back actions).
2. **Document Header Card**: Clean 3–4 column grid (Date, Party/Account lookup, Payment Method, Currency & Exchange Rate, Warehouse/Cashbox, Reference/Notes).
3. **Editable Detail Grid**: Sticky-header table with keyboard-first navigation (`Enter`/`Tab` between cells, `Alt+N` new row, `Delete` row, inline validation highlight, lookup modal trigger).
4. **Totals & Adjustments Summary**: Two-column bottom zone — Adjustments/Notes on the inline-start side, structured financial totals (Subtotal, Discounts, Additions, Taxes, Net Total) in crisp tabular numbers on the inline-end side.
5. **Sticky Action Footer**: Consistent action placement — Primary Save/Post on the primary side, Secondary Edit/Print/Export/Cancel on the opposite side, Delete protected by `ErpUI.confirm()`.

---

## 7. Shared Frontend File Organization

```
ERP.Web/
├── Views/Shared/
│   ├── _Layout.cshtml                     # Unified Application Shell
│   ├── _TransactionNavigationBar.cshtml   # Record navigation strip
│   └── Components/                        # Reusable Razor Partials (Erp*)
│       ├── _ErpPageHeader.cshtml
│       ├── _ErpActionToolbar.cshtml
│       ├── _ErpBreadcrumb.cshtml
│       ├── _ErpFilterPanel.cshtml
│       ├── _ErpPagination.cshtml
│       ├── _ErpModal.cshtml
│       ├── _ErpStatusBadge.cshtml
│       ├── _ErpEmptyState.cshtml
│       ├── _ErpErrorState.cshtml
│       └── _ErpLoadingState.cshtml
└── wwwroot/
    ├── css/
    │   ├── design-system/
    │   │   ├── tokens.css                 # Centralized CSS variables (Light + Dark)
    │   │   ├── base.css                   # Typography, layout shell, focus, utilities
    │   │   ├── components.css             # All 20 reusable UI components & grids
    │   │   └── rtl.css                    # Direction-aware logical overrides
    │   └── site.css                       # Imports design-system + legacy compatibility aliases
    └── js/
        ├── erp-ui.js                      # Toasts, Confirmations, Shortcuts, Shell, Tabs, Grid helpers
        ├── erp-lookup.js                  # Bilingual (AR/EN) dual-mode Master Data Lookup
        ├── erp-format.js                  # System-format number & date formatting
        ├── erp-grid-paste.js              # Excel Ctrl+V paste helper
        ├── transaction-navigation.js      # First/Prev/Next/Last/Search controller
        └── site.js                        # Select2 global init, modal validation, double-click guard
```
