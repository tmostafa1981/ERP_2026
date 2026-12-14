---
name: playwright-dotnet-e2e
description: End-to-End (E2E) browser testing with Playwright for .NET (C#, xUnit) in ERP.Tests.E2E against ASP.NET Core 8 MVC, Bootstrap 5, jQuery, and Vue.js components. Use when authoring, debugging, or stabilizing E2E tests for ERP workflows, auth/branch isolation, lookups, and reports.
---

# Playwright .NET E2E Testing (ERP 2026)

Use this skill when writing or maintaining E2E tests in `ERP.Tests.E2E` (C# / `Microsoft.Playwright` / xUnit).

## 1. Core Playwright .NET Rules
- **No Arbitrary Sleeps**: Never use `Thread.Sleep` or `Task.Delay` for UI synchronization. Use Playwright's web-first assertions (`await Expect(locator).ToBeVisibleAsync()`, `ToHaveTextAsync()`, `ToBeEnabledAsync()`) and `WaitForResponseAsync` / `WaitForURLAsync`.
- **Resilient Locators**:
  - Prefer `Page.GetByRole(...)`, `Page.GetByLabel(...)`, `Page.GetByPlaceholder(...)`, `Page.GetByText(...)`, or explicit `data-testid` / stable IDs.
  - Remember **ERP 2026 defaults to Arabic (RTL)**; keep locators resilient to Arabic labels or use stable `id` / `name` / `data-*` attributes where appropriate.
- **Test Isolation**:
  - Each test should use an isolated `IBrowserContext` (or clean authenticated state) so cookies, branch selection session, and anti-forgery tokens do not bleed across tests.
  - Seed or create test-specific records with unique codes/timestamps rather than mutating shared baseline seed data destructively.

## 2. ERP 2026 Workflow Patterns
- **Authentication & Branch Context**:
  - Verify login flow (`/Account/Login`) and confirm active branch in the topbar before running transactional tests.
  - Include negative authorization tests (user without permission receives 403/redirect; user in Branch A cannot access Branch B records).
- **Server-Side Lookups (`erp-lookup.js`)**:
  - When testing `.erp-lookup-picker` or `#erpGlobalLookupModal`, await the `/Lookups/Search` or `/api/Lookup/...` network response before asserting or clicking a result row.
- **Modals & Anti-Forgery**:
  - Wait for Bootstrap 5 modals (`show` class / visible state) before interacting with modal inputs, and await POST responses + toast/redirect confirmation before asserting database state.
- **Diagnostics on Failure**:
  - Capture screenshots and Playwright traces (`Tracing.StartAsync` / `StopAsync`) on failure for fast root-cause analysis.

## 3. Running E2E Tests
- Build in Release or Debug when app is not locked:
  `dotnet test ERP.Tests.E2E/ERP.Tests.E2E.csproj -c Release`
- Filter targeted tests during iteration:
  `dotnet test ERP.Tests.E2E/ERP.Tests.E2E.csproj -c Release --filter "FullyQualifiedName~<TestClass>"`
