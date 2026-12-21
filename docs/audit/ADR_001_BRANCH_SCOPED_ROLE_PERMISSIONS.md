# ADR-001: Branch-Scoped Role Permissions

- **Status:** Proposed (Decision Pending Stakeholders)
- **Date:** 2026-12-20
- **Context:** ERP 2026 Comprehensive Audit — Phase P3 (`#20`)

## Context

Currently, ERP 2026 models organizational access and functional permissions in two separate layers:

1. **Branch Access (`UserBranches`)**: Associates `ApplicationUser.Id` with allowed `Branch.Id` rows. Users with `HasAllBranches = true` or `Admin`/`System Administrator` role bypass branch restrictions.
2. **Functional Permissions (`AspNetUserRoles` → `RolePermissions` → `Permissions`)**: Roles are assigned **globally** per user, not per branch. A user who is assigned the `Accountant` role in `AspNetUserRoles` holds `Accountant` permissions in every branch they can access via `UserBranches`.
3. **Transaction-Type Permissions (`UserTransactionTypePermissions` / `RoleTransactionTypePermissions`)**: Control document operations per transaction type and are likewise not scoped by `BranchId`.

As the organization scales to **42 branches** and **~200 concurrent users**, business stakeholders may require a user to act as e.g. *Branch Manager* in Branch A while having *Read-Only / Auditor* rights in Branch B.

## Options Considered

### Option A — Retain Current Model (Global Roles + `UserBranches`)
- **Pros:**
  - Zero schema migration, zero risk to existing `AspNetUserRoles` and `[HasPermission]` queries.
  - Simple mental model and fast `IMemoryCache` keying (`auth_role_perms_{sortedRoles}`).
  - Session claims stay compact and predictable.
- **Cons:**
  - Cannot grant different role permissions to the same user across two branches.
  - Workaround requires maintaining two separate user accounts for dual-role managers.

### Option B — Introduce `UserBranchRoles` Table (Per-Branch Role Assignment)
- **Proposed Schema:**
  ```sql
  CREATE TABLE dbo.UserBranchRoles (
      Id         INT IDENTITY(1,1) NOT NULL PRIMARY KEY,
      UserId     NVARCHAR(450) NOT NULL REFERENCES dbo.AspNetUsers(Id),
      BranchId   INT NOT NULL REFERENCES dbo.Branches(Id),
      RoleId     NVARCHAR(450) NOT NULL REFERENCES dbo.AspNetRoles(Id),
      IsActive   BIT NOT NULL DEFAULT 1,
      CreatedAt  DATETIME2 NOT NULL DEFAULT SYSUTCDATETIME(),
      CONSTRAINT UQ_UserBranchRoles UNIQUE (UserId, BranchId, RoleId)
  );
  ```
- **Claim Refresh Impact:**
  - `AccountController.Login`, `SwitchBranch`, `SwitchCompany`, and `SecurityStampValidatorOptions.OnRefreshingPrincipal` would load `Permission` claims from `UserBranchRoles` filtered by `(user.Id, activeBranchId)` instead of global `AspNetUserRoles`.
  - Role cache key becomes `auth_branch_role_perms_{userId}_{branchId}` (or sorted role IDs for that branch).
- **Pros:**
  - True per-branch least-privilege RBAC (e.g., *Cashier* in Branch 1, *Viewer* in Branch 2).
  - Preserves ASP.NET Core Identity `AspNetRoles` and `RolePermissions` without breaking `IdentityDbContext`.
- **Cons:**
  - Requires schema migration, backfill script from `UserBranches × AspNetUserRoles`, updates to `UserBranchController`/`RoleController`/`AccountController`, and additional E2E/unit test coverage.
  - Increases operational complexity in the Roles/Permissions UI.

## Recommendation

- **Short term:** Stay on **Option A** until a concrete multi-role-per-branch business requirement is signed off, since Option A is already hardened with server-side `OnRefreshingPrincipal` DB re-validation and branch isolation (`IMustHaveBranch` + `[HasPermission]`).
- **If required:** Adopt **Option B** with a dual-read rollout (prefer `UserBranchRoles` when rows exist for `(userId, activeBranchId)`, otherwise fall back to `AspNetUserRoles` during migration) before cutting over.
