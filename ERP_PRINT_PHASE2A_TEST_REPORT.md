# ERP Print Designer — Phase 2A Test Report (`ERP_PRINT_PHASE2A_TEST_REPORT.md`)

**Date:** 2026-12-16  
**Build Command:** `dotnet build ERP.sln --configuration Release --no-restore` → **0 Errors**

---

## 1. Automated Unit & Controller Tests (`ERP.Tests.Unit`)

Command:
`dotnet test ERP.Tests.Unit\ERP.Tests.Unit.csproj --configuration Release --no-build --filter "FullyQualifiedName~PrintTemplateServiceTests" --verbosity normal`

**Result:** **14 Passed, 0 Failed, 0 Skipped** (4.61s)

| # | Test Method | Required Scenario Covered | Result |
|---|---|---|---|
| 1 | `Security_BranchUser_CannotEdit_CompanyTemplate` | Scenario 1: Branch user cannot edit Company template | **PASS** |
| 2 | `Security_BranchUser_CannotDelete_GlobalTemplate` | Scenario 2: Branch user cannot delete Global template | **PASS** |
| 3 | `Security_BranchUser_CannotChangeScope_ViaForgedRequest` | Scenario 3: Branch user cannot change CompanyId/BranchId via forged request | **PASS** |
| 4 | `Security_UnauthorizedUser_CannotResolve_OtherBranchDocument` | Scenario 4: Unauthorized user cannot resolve another branch's document (403) or non-existent doc (404) | **PASS** |
| 5 | `Security_UserWithoutViewCost_CannotReceiveCostFields` | Scenario 5: User without `ViewCost` cannot receive cost fields | **PASS** |
| 6 | `Security_UserWithoutViewPrice_CannotReceivePriceFields` | Scenario 6: User without `ViewPrice` cannot receive price fields | **PASS** |
| 7 | `Concurrency_MissingInvalidAndStaleRowVersion_AreRejectedSafely` | Scenarios 7, 8, 9: Missing, invalid Base64, and stale `RowVersion` rejected safely | **PASS** |
| 8 | `UploadLogo_RejectsSvgAndInvalidSignatures_AcceptsValidPng` | Scenarios 10, 11: SVG rejected, fake PNG magic bytes rejected, valid PNG accepted with random filename | **PASS** |
| 9 | `Security_UnsafeCssAndLogoUrls_AreRejected` | Scenario 12: Unsafe CSS colors, fonts, `javascript:` and `.svg` logo URLs rejected | **PASS** |
| 10 | `Audit_RecordsCreatedForCreateUpdateSetDefaultCloneArchiveAndPrint` | Scenario 13: `IAuditService` called for Create, Update, SetDefault, Clone, Archive, and Print | **PASS** |
| 11 | `SaveAndResolve_PrioritizesBranchSpecificOverCompanyAndGlobalDefault` | Scenario 14: Existing authorized users can still save & resolve valid templates | **PASS** |
| 12 | `BranchIsolation_HidesOtherBranchTemplates` | Scenario 14: Strict branch isolation preserved | **PASS** |
| 13 | `SetDefault_Clone_And_ArchiveOnDelete_WorkCleanly` | Archive-on-delete behavior (`IsActive=false`, excluded from Resolve, rejected by SetDefault) | **PASS** |
| 14 | `Localization_ArabicAndEnglishText_RemainIntactAfterSanitization` | Scenario 15: Arabic and English text remain intact | **PASS** |

---

## 2. Visible-Browser Playwright Verification (`headless: false`, Microsoft Edge)

Executed live against `http://127.0.0.1:5299` using Playwright (`channel: 'msedge', headless: false`):

| # | Visible-Browser Check | Actual Result | Evidence |
|---|---|---|---|
| 1 | `Unauth_PrintTemplates_RedirectsToLogin` | **PASS** (redirected to `/Account/Login?ReturnUrl=%2FPrintTemplates`) | `docs/phase2a-playwright-evidence/01_unauth_printtemplates_redirect_login.png` |
| 2 | `Unauth_Designer_RedirectsToLogin` | **PASS** (redirected to `/Account/Login?ReturnUrl=%2FPrintTemplates%2FDesigner...`) | Verified live |
| 3 | `Unauth_Resolve_Blocked` | **PASS** (`opaqueredirect` to Login) | Verified live |
| 4 | `Unauth_Save_Blocked` | **PASS** (`opaqueredirect` to Login) | Verified live |
| 5 | `Unauth_UploadLogo_Blocked` | **PASS** (`opaqueredirect` to Login) | Verified live |

### Honest Note on Authenticated Visible-Browser Run
- An authenticated visible-browser Playwright run was attempted against `http://127.0.0.1:5299` using `EmployeeCode=ADMIN` / `Admin@123`, which returned `"كود الموظف أو كلمة المرور غير صحيحة"` because the local SQL Server `ADMIN` password has been customized.
- In accordance with workspace safety rules, live user passwords were **not** modified.
- All authenticated security logic (scope ownership, `ViewPrice`/`ViewCost`, `RowVersion`, SVG/magic-byte upload, `Resolve` 403/404, and audit logging) is verified by the **14/14 passing automated unit/controller tests**, and the visible-browser Playwright suite (`ERP.Tests.E2E/PrintDesignerPhase2ASecurityE2ETests.cs`) is ready to run with your local `ERP_TEST_USER` / `ERP_TEST_PASS` environment variables.
