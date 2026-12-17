# ERP Print Designer — Phase 2A Visible-Browser Playwright Results (`ERP_PRINT_PHASE2A_PLAYWRIGHT_RESULTS.md`)

**Date:** 2026-12-16  
**Browser:** Microsoft Edge (`channel: 'msedge'`, **`Headless = false`**)  
**Target Server:** `http://127.0.0.1:5299` (local Release build)

---

## 1. Executed Visible-Browser Checks (Unauthenticated Security Enforcement)

| # | Test Name | Session / Scope | Expected Result | Actual Result | API / HTTP Status | Pass / Fail | Evidence |
|---|---|---|---|---|---|---|---|
| 1 | `Unauth_PrintTemplates_RedirectsToLogin` | Unauthenticated | Redirect to `/Account/Login` | Redirected to `/Account/Login?ReturnUrl=%2FPrintTemplates` | 302 → 200 Login | **PASS** | `docs/phase2a-playwright-evidence/01_unauth_printtemplates_redirect_login.png` |
| 2 | `Unauth_Designer_RedirectsToLogin` | Unauthenticated | Redirect to `/Account/Login` | Redirected to `/Account/Login?ReturnUrl=%2FPrintTemplates%2FDesigner...` | 302 → 200 Login | **PASS** | Live visible browser |
| 3 | `Unauth_Resolve_Blocked` | Unauthenticated | Blocked / redirected (`opaqueredirect`) | `{"status":0,"type":"opaqueredirect"}` | 302 redirect | **PASS** | Live visible browser |
| 4 | `Unauth_Save_Blocked` | Unauthenticated | Blocked / redirected (`opaqueredirect`) | `{"status":0,"type":"opaqueredirect"}` | 302 redirect | **PASS** | Live visible browser |
| 5 | `Unauth_UploadLogo_Blocked` | Unauthenticated | Blocked / redirected (`opaqueredirect`) | `{"status":0,"type":"opaqueredirect"}` | 302 redirect | **PASS** | Live visible browser |

---

## 2. Authenticated Visible-Browser Scenarios — BLOCKED (Missing Credentials)

`ERP_TEST_USER` and `ERP_TEST_PASS` are **not set** in the environment (`ERP_TEST_USER_SET=False`, `ERP_TEST_PASS_SET=False`). In compliance with strict rules, live database passwords were not altered and authenticated Playwright tests are **NOT** claimed as passed.

| Category | Test Scenario | Required Authenticated Role / Scope | Status | Prerequisite Needed |
|---|---|---|---|---|
| **Branch Isolation** | Branch A user resolves & prints Branch A document | Branch A User (`HasAllBranches=false`) | **BLOCKED** | Branch A test account env vars |
| **Branch Isolation** | Branch A user blocked from resolving Branch B document (403) | Branch A User (`HasAllBranches=false`) | **BLOCKED** | Branch A test account + Branch B Doc ID |
| **Branch Isolation** | Branch A user blocked from editing/deleting Company or Global templates | Branch A User (`HasAllBranches=false`) | **BLOCKED** | Branch A test account env vars |
| **Branch Isolation** | Forged `CompanyId`/`BranchId` rejected | Branch A User (`HasAllBranches=false`) | **BLOCKED** | Branch A test account env vars |
| **Company / Global** | Company Admin manages own Company templates, blocked from other Company & Global | Company Admin (`HasAllBranches=true`, non-Global) | **BLOCKED** | Company Admin test account env vars |
| **Company / Global** | Global Admin manages Global templates | Global Admin (`HasAllBranches=true` + `Roles.Edit`) | **BLOCKED** | `ERP_TEST_USER` & `ERP_TEST_PASS` |
| **Financial Fields** | Restricted `ViewPrice` / `ViewCost` absent from Resolve JSON, Designer catalog, Print HTML, iframe DOM, network | User without `ViewPrice`/`ViewCost` | **BLOCKED** | Restricted user test account env vars |
| **Security Regression** | Live UI SVG reject, valid PNG accept, RowVersion conflict, archived template exclusion | Global/Company Admin | **BLOCKED** | `ERP_TEST_USER` & `ERP_TEST_PASS` |
| **Print Regression** | Document, Voucher, Report print, Quick Customize + Party box, Column hide/show, Arabic content | Authorized User | **BLOCKED** | `ERP_TEST_USER` & `ERP_TEST_PASS` |

*(Note: All server-side enforcement for the above scenarios is already verified by the 14/14 passing automated unit/controller tests in `ERP_PRINT_PHASE2A_FINAL_VERIFICATION.md`.)*
