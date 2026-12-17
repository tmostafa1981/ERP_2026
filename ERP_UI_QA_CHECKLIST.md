# ERP 2026 — Visual & Functional UI QA Checklist

**Document**: `ERP_UI_QA_CHECKLIST.md`  
**Verification Tooling**: Playwright for .NET (`ERP.Tests.E2E`) against the running ASP.NET Core 8 MVC application.  
**Rule**: No visual check may be marked Passed without executing Playwright and inspecting the actual rendered screenshots.

---

## 1. Viewport & Locale Matrix (Mandatory Capture Set)

Every shell change, reusable component, and reference/migrated screen must be captured and visually inspected across **6 configurations**:

| # | Locale / Direction | Viewport | Resolution | File Naming Convention |
|---|---|---|---|---|
| 1 | Arabic (`ar-EG`, RTL) | Desktop | `1440 × 900` | `{screen}_ar_desktop.png` |
| 2 | English (`en-US`, LTR) | Desktop | `1440 × 900` | `{screen}_en_desktop.png` |
| 3 | Arabic (`ar-EG`, RTL) | Tablet | `768 × 1024` | `{screen}_ar_tablet.png` |
| 4 | English (`en-US`, LTR) | Tablet | `768 × 1024` | `{screen}_en_tablet.png` |
| 5 | Arabic (`ar-EG`, RTL) | Mobile | `390 × 844` | `{screen}_ar_mobile.png` |
| 6 | English (`en-US`, LTR) | Mobile | `390 × 844` | `{screen}_en_mobile.png` |

---

## 2. Application Shell QA

- [ ] **Top Header**: Single-line layout on desktop (`52px`); zero text wrapping or vertical clipping on Company, Branch, Fiscal Year, Language, and User controls.
- [ ] **Mobile Context Access**: On `< 768px`, Company, Branch, and Fiscal Year context and switchers remain accessible without horizontal page overflow.
- [ ] **Sidebar Collapse & Drawer**: `Ctrl + B` and toggle button cleanly collapse/expand sidebar on desktop and open/close overlay drawer on tablet/mobile.
- [ ] **Sidebar Active Highlight**: Current screen is highlighted and its parent submenu is auto-expanded on load.
- [ ] **Sidebar Search**: Typing filters menu items across Arabic and English labels; clearing restores default collapsed/expanded state.
- [ ] **Working Tabs Bar**: Opening screens adds/activates tabs; clicking switches; clicking `×` closes cleanly.
- [ ] **Breadcrumb**: Reflects accurate hierarchy without duplicate in-page breadcrumbs.
- [ ] **Language Switcher**: Switching `ar-EG` ↔ `en-US` reloads with correct `dir="rtl"` / `dir="ltr"`, correct font (`Cairo` vs. `Inter`), and zero mixed-language leakage in shell controls.

---

## 3. Forms, Inputs & Lookups QA

- [ ] **Consistent Heights**: Text inputs, number inputs, date pickers, selects, Select2, and lookup input-groups align cleanly at `32px` height.
- [ ] **Searchable Select (Select2)**: Dropdown opens above modals (`z-index`), filters via `/api/lookup/*`, and displays RTL/LTR invalid state cleanly.
- [ ] **Master Data Lookup (`erp-lookup.js`)**: Quick search dropdown and modal dialog display in Arabic in RTL mode and English in LTR mode; double-click and keyboard Enter select items properly.
- [ ] **Validation Messages**: Missing required fields and server-side validation errors render both `.erp-val-summary` and inline `.invalid-feedback` without losing entered form data.

---

## 4. Transaction Screen QA (Reference & Migrated)

- [ ] **Record Navigation Bar**: First / Prev / Next / Last / Direct Search by Document # work and flip directional icons in RTL vs. LTR.
- [ ] **Document Header**: Document type, number, date, branch, party, currency, exchange rate, and status badge are scannable without clutter.
- [ ] **Detail Grid**: Sticky headers, aligned numeric columns (`.erp-num`), smooth row add (`Alt+N`) and delete, inline validation, horizontal scroll on narrow screens without breaking page layout.
- [ ] **Totals Panel**: Subtotal, Discounts, Additions, Taxes, and Net Total align vertically and update live.
- [ ] **Action Footer**: Save, Cancel, Print, Export, and destructive confirmation (`ErpUI.confirm`) work as expected.

---

## 5. Data Grid & Feedback QA

- [ ] **Grid Density & Alignment**: Balanced row density, crisp header borders, numeric columns end-aligned, dates formatted per `ISystemFormatService`.
- [ ] **Pagination & Empty/Loading States**: Server-side pagination navigates cleanly; empty searches show `_ErpEmptyState`; loading shows spinner/skeleton.
- [ ] **Toast & Confirmation Dialogs**: Toasts appear at top-end (top-left in RTL, top-right in LTR) and auto-dismiss; confirmations trap focus and support `Esc`.
- [ ] **Keyboard Shortcuts Modal**: `Shift + ?` opens the shortcuts guide and lists active global + screen shortcuts.

---

## 6. ERP Business Rule & Security Verification

- [ ] **Branch Isolation**: Switching branches updates topbar context and scopes all grids, lookups, and navigation strictly to the active branch.
- [ ] **RBAC Visibility**: Restricted users do not see unauthorized menu items, price/cost columns, or restricted action buttons; direct URL access still returns `403` / `AccessDenied`.
- [ ] **Console & Network Cleanliness**: Zero JavaScript console errors, zero `404` asset requests, zero broken font/icon loads.
