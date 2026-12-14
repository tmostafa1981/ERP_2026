---
name: erp-dotnet-architect
description: ASP.NET Core 8 MVC, C# 12, and Clean Architecture engineering guide for ERP 2026. Use when designing controllers, application/infrastructure services, dependency injection lifetimes, async/await flows, DTO mapping, caching, or refactoring .NET 8 backend modules.
---

# ERP 2026 .NET 8 Architect

Use this skill when architecting or reviewing C# 12 / ASP.NET Core 8 MVC modules in **ERP 2026**.

## 1. Clean Architecture Layering Rules
- **`ERP.Domain`**: Pure entities, enums, value objects, and marker interfaces (`IMustHaveBranch`, `IConcurrencyAware`, `IAuditableEntity`). Zero dependencies on EF Core or ASP.NET Core.
- **`ERP.Application`**: Service interfaces (`I*Service`) and DTOs (`*Dto`). Keep contracts decoupled from `ErpDbContext` and `HttpContext`.
- **`ERP.Infrastructure`**: `ErpDbContext`, EF Core configurations, migrations, and service implementations (`*Service`).
- **`ERP.Web`**: Thin MVC & JSON controllers (`[Authorize]`, `[HasPermission("...")]`), Razor views, ViewModels, and DI registration in `Program.cs`.

## 2. ASP.NET Core 8 MVC & Controller Standards
- **Thin Controllers**: Business rules, accounting posting, and multi-entity transactions belong in `ERP.Application` / `ERP.Infrastructure` services—never inside controllers.
- **Security & CSRF**: Always decorate state-changing `[HttpPost]` actions with `[ValidateAntiForgeryToken]` and `[HasPermission("Module.Screen.Action")]`.
- **Consistent Responses**:
  - MVC views return `View(model)` or `RedirectToAction(...)` with `TempData` feedback.
  - AJAX/JSON endpoints return predictable payloads (`{ success, message, data }`) and never swallow `DbUpdateConcurrencyException`.

## 3. C# 12, Async/Await & Dependency Injection
- **Async All the Way**: Never block on async calls (`.Result`, `.Wait()`, `.GetAwaiter().GetResult()`). Pass `CancellationToken` on read/query endpoints where supported.
- **DI Lifetimes**:
  - Register services and `ErpDbContext` as `Scoped`. Never inject a `Scoped` service (like `ErpDbContext` or `ICurrentUserContext`) into a `Singleton`.
  - Invalidate `IMemoryCache` keys explicitly on writes (e.g., `SystemFormatService`, `PaymentMethodPermissionService`).
- **Transaction & SaveChanges Discipline**: Wrap multi-step financial posting (e.g., Document + JournalEntry + CostHistory) inside `IDbContextTransaction` or `Database.CreateExecutionStrategy()` so partial saves cannot corrupt ledger balance.
