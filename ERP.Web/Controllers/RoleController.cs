using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using ERP.Application.DTOs;
using ERP.Application.Interfaces;
using ERP.Domain.Entities;
using ERP.Infrastructure.Data;
using ERP.Infrastructure.Identity;
using ERP.Web.Authorization;
using ERP.Web.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Localization;

namespace ERP.Web.Controllers
{
    [Authorize]
    public class RoleController : Controller
    {
        private readonly RoleManager<ApplicationRole> _roleManager;
        private readonly UserManager<ApplicationUser> _userManager;
        private readonly ErpDbContext _context;
        private readonly ICurrentUserContext _userContext;
        private readonly IAuditService _audit;
        private readonly ITransactionTypeService _ttService;
        private readonly IStringLocalizer<ERP.Web.Resources.SharedResource> _localizer;

        // ─── Screen constants ─────────────────────────────────────────────────────
        private const string SC_Code   = "ROL001";
        private const string SC_Name   = "Roles";
        private const string SC_Module = "Administration";

        public RoleController(
            RoleManager<ApplicationRole> roleManager,
            UserManager<ApplicationUser> userManager,
            ErpDbContext context,
            ICurrentUserContext userContext,
            IAuditService audit,
            ITransactionTypeService ttService,
            IStringLocalizer<ERP.Web.Resources.SharedResource> localizer)
        {
            _roleManager = roleManager;
            _userManager = userManager;
            _context     = context;
            _userContext = userContext;
            _audit       = audit;
            _ttService   = ttService;
            _localizer   = localizer;
        }

        // ─── GET: Role List ───────────────────────────────────────────────────────
        [HasPermission("Administration.Roles.View")]
        public async Task<IActionResult> Index()
        {
            var roles = await _roleManager.Roles.AsNoTracking().OrderBy(r => r.Name).ToListAsync();
            var roleIds = roles.Select(r => r.Id).ToList();

            var userRoleCounts = await _context.UserRoles
                .AsNoTracking()
                .Where(ur => roleIds.Contains(ur.RoleId))
                .GroupBy(ur => ur.RoleId)
                .Select(g => new { RoleId = g.Key, Count = g.Count() })
                .ToDictionaryAsync(x => x.RoleId, x => x.Count);

            var permCounts = await _context.RolePermissions
                .AsNoTracking()
                .Where(rp => roleIds.Contains(rp.RoleId) && rp.IsGranted)
                .GroupBy(rp => rp.RoleId)
                .Select(g => new { RoleId = g.Key, Count = g.Count() })
                .ToDictionaryAsync(x => x.RoleId, x => x.Count);

            var roleItems = roles.Select(r => new RoleItemViewModel
            {
                Id = r.Id,
                Name = r.Name ?? string.Empty,
                NameAr = r.NameAr,
                NameEn = r.NameEn,
                Description = r.Description,
                IsActive = r.IsActive,
                UserCount = userRoleCounts.TryGetValue(r.Id, out var uc) ? uc : 0,
                GrantedPermissionCount = permCounts.TryGetValue(r.Id, out var pc) ? pc : 0,
                CreatedAt = r.CreatedAt
            }).ToList();

            return View(roleItems);
        }

        // ─── POST: Create Role ───────────────────────────────────────────────────
        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission("Administration.Roles.Add")]
        public async Task<IActionResult> Create(RoleCreateEditViewModel model)
        {
            if (ModelState.IsValid)
            {
                var trimmedName = model.Name.Trim();
                bool callerIsAdmin = User.IsInRole("Admin") || User.IsInRole("System Administrator");
                if (!callerIsAdmin && (trimmedName.Equals("Admin", StringComparison.OrdinalIgnoreCase) || trimmedName.Equals("System Administrator", StringComparison.OrdinalIgnoreCase)))
                {
                    TempData["ErrorMessage"] = "غير مصرح بإنشاء دور باسم إداري محجوز.";
                    return RedirectToAction(nameof(Index));
                }

                var roleExists = await _roleManager.RoleExistsAsync(trimmedName);
                if (roleExists)
                {
                    TempData["ErrorMessage"] = $"Role name '{model.Name}' already exists.";
                    return RedirectToAction(nameof(Index));
                }

                var role = new ApplicationRole(model.Name.Trim())
                {
                    NameAr = model.NameAr?.Trim() ?? model.Name.Trim(),
                    NameEn = model.NameEn?.Trim() ?? model.Name.Trim(),
                    Description = model.Description?.Trim() ?? string.Empty,
                    IsActive = model.IsActive,
                    CreatedAt = DateTime.UtcNow,
                    CreatedBy = _userContext.Username
                };

                var result = await _roleManager.CreateAsync(role);
                if (result.Succeeded)
                {
                    // ── Audit: Create ─────────────────────────────────────────────
                    await _audit.LogCreateAsync(SC_Code, SC_Name, SC_Module,
                        entityName: "Role",
                        entityId:   role.Id,
                        newValues: new {
                            role.Id, role.Name, role.NameAr, role.NameEn,
                            role.Description, role.IsActive
                        });

                    TempData["SuccessMessage"] = $"Role '{role.Name}' created successfully.";
                    return RedirectToAction(nameof(Index));
                }

                TempData["ErrorMessage"] = string.Join(" | ", result.Errors.Select(e => e.Description));
            }

            return RedirectToAction(nameof(Index));
        }

        // ─── POST: Edit Role ─────────────────────────────────────────────────────
        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission("Administration.Roles.Edit")]
        public async Task<IActionResult> Edit(RoleCreateEditViewModel model)
        {
            if (string.IsNullOrEmpty(model.Id)) return NotFound();

            var role = await _roleManager.FindByIdAsync(model.Id);
            if (role == null) return NotFound();

            bool callerIsAdmin = User.IsInRole("Admin") || User.IsInRole("System Administrator");
            bool isReservedRole = (role.Name?.Equals("Admin", StringComparison.OrdinalIgnoreCase) == true)
                               || (role.Name?.Equals("System Administrator", StringComparison.OrdinalIgnoreCase) == true);
            bool renamingToReserved = model.Name.Trim().Equals("Admin", StringComparison.OrdinalIgnoreCase)
                                   || model.Name.Trim().Equals("System Administrator", StringComparison.OrdinalIgnoreCase);
            if (!callerIsAdmin && (isReservedRole || renamingToReserved))
            {
                TempData["ErrorMessage"] = "غير مصرح بتعديل الأدوار الإدارية المحجوزة.";
                return RedirectToAction(nameof(Index));
            }

            if (role.Name != model.Name)
            {
                var exists = await _roleManager.RoleExistsAsync(model.Name);
                if (exists)
                {
                    TempData["ErrorMessage"] = $"Role name '{model.Name}' is already taken.";
                    return RedirectToAction(nameof(Index));
                }
            }

            // ── Capture OldValues BEFORE any changes ──────────────────────────────
            var oldValues = new {
                role.Id, role.Name, role.NameAr, role.NameEn,
                role.Description, role.IsActive
            };

            role.Name        = model.Name.Trim();
            role.NameAr      = model.NameAr?.Trim() ?? model.Name;
            role.NameEn      = model.NameEn?.Trim() ?? model.Name;
            role.Description = model.Description?.Trim() ?? string.Empty;
            role.IsActive    = model.IsActive;
            role.UpdatedAt   = DateTime.UtcNow;
            role.UpdatedBy   = _userContext.Username;

            var result = await _roleManager.UpdateAsync(role);
            if (result.Succeeded)
            {
                // ── Audit: Update ─────────────────────────────────────────────────
                await _audit.LogUpdateAsync(SC_Code, SC_Name, SC_Module,
                    entityName: "Role",
                    entityId:   role.Id,
                    oldValues:  oldValues,
                    newValues: new {
                        role.Id, role.Name, role.NameAr, role.NameEn,
                        role.Description, role.IsActive
                    });

                TempData["SuccessMessage"] = $"Role '{role.Name}' updated successfully.";
            }
            else
            {
                TempData["ErrorMessage"] = string.Join(" | ", result.Errors.Select(e => e.Description));
            }

            return RedirectToAction(nameof(Index));
        }

        // ─── POST: Toggle Active ─────────────────────────────────────────────────
        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission("Administration.Roles.Edit")]
        public async Task<IActionResult> ToggleActive(string roleId)
        {
            var role = await _roleManager.FindByIdAsync(roleId);
            if (role == null) return NotFound();

            if (role.IsActive &&
                (string.Equals(role.Name, "Admin", StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(role.Name, "System Administrator", StringComparison.OrdinalIgnoreCase)))
            {
                TempData["ErrorMessage"] = $"لا يمكن تعطيل الدور الأساسي للنظام '{role.Name}'.";
                return RedirectToAction(nameof(Index));
            }

            role.IsActive = !role.IsActive;
            role.UpdatedAt = DateTime.UtcNow;
            role.UpdatedBy = _userContext.Username;

            await _roleManager.UpdateAsync(role);
            TempData["SuccessMessage"] = role.IsActive ? $"Role '{role.Name}' activated." : $"Role '{role.Name}' deactivated.";
            return RedirectToAction(nameof(Index));
        }

        // ─── GET: Permissions Matrix ─────────────────────────────────────────────
        [HasPermission("Administration.Permissions.View")]
        public async Task<IActionResult> Permissions(string roleId)
        {
            if (string.IsNullOrEmpty(roleId)) return NotFound();

            var role = await _roleManager.FindByIdAsync(roleId);
            if (role == null) return NotFound();

            var allPermissions = await _context.Permissions
                .OrderBy(p => p.SortOrder)
                .ThenBy(p => p.Module)
                .ThenBy(p => p.Screen)
                .ToListAsync();

            var grantedPermissionIds = await _context.RolePermissions
                .Where(rp => rp.RoleId == roleId && rp.IsGranted)
                .Select(rp => rp.PermissionId)
                .ToListAsync();

            // Group by Module -> Screen
            var modules = allPermissions
                .GroupBy(p => p.Module)
                .Select(modGrp => new PermissionModuleGroupViewModel
                {
                    ModuleName = modGrp.Key,
                    Screens = modGrp
                        .GroupBy(s => s.Screen)
                        .Select(scrGrp => new PermissionScreenGroupViewModel
                        {
                            ScreenName = scrGrp.Key,
                            ScreenTitleAr = scrGrp.FirstOrDefault(a => !string.IsNullOrEmpty(a.Description))?.Description,
                            ScreenTitleEn = scrGrp.FirstOrDefault(a => !string.IsNullOrEmpty(a.Description))?.Description,
                            Actions = scrGrp.Select(a => new PermissionActionItemViewModel
                            {
                                PermissionId = a.Id,
                                Code = a.Code,
                                Action = a.Action,
                                NameAr = a.NameAr,
                                NameEn = a.NameEn,
                                IsGranted = grantedPermissionIds.Contains(a.Id)
                            }).ToList()
                        }).ToList()
                }).ToList();

            var ttPerms = await _ttService.GetRolePermissionMatrixAsync(roleId);
            bool hasConfiguredTt = await _context.RoleTransactionTypePermissions
                .AsNoTracking()
                .AnyAsync(p => p.RoleId == roleId);

            var vm = new RolePermissionsMatrixViewModel
            {
                RoleId = role.Id,
                RoleName = role.LocalizedName,
                RoleDescription = role.Description,
                Modules = modules,
                SelectedPermissionIds = grantedPermissionIds,
                HasConfiguredTransactionTypes = hasConfiguredTt,
                TransactionTypePermissions = ttPerms
            };

            return View(vm);
        }

        // ─── POST: Save Permissions Matrix ───────────────────────────────────────
        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission("Administration.Permissions.Edit")]
        public async Task<IActionResult> SavePermissions(
            string roleId,
            List<int> selectedPermissionIds,
            List<RoleTransactionTypePermissionInputDto>? transactionTypePermissions,
            bool restrictTransactionTypes = false)
        {
            if (string.IsNullOrEmpty(roleId)) return NotFound();

            var role = await _roleManager.FindByIdAsync(roleId);
            if (role == null) return NotFound();

            bool callerIsAdmin = User.IsInRole("Admin") || User.IsInRole("System Administrator");
            bool isReservedRole = (role.Name?.Equals("Admin", StringComparison.OrdinalIgnoreCase) == true)
                               || (role.Name?.Equals("System Administrator", StringComparison.OrdinalIgnoreCase) == true);
            if (!callerIsAdmin && isReservedRole)
                return Forbid();

            // Remove current role permissions
            var existingPermissions = await _context.RolePermissions
                .Where(rp => rp.RoleId == roleId)
                .ToListAsync();
            var oldPermIds = existingPermissions.Select(p => p.PermissionId).ToList();

            _context.RolePermissions.RemoveRange(existingPermissions);

            // Add newly selected permissions
            if (selectedPermissionIds != null && selectedPermissionIds.Any())
            {
                foreach (var permId in selectedPermissionIds.Distinct())
                {
                    _context.RolePermissions.Add(new RolePermission
                    {
                        RoleId = roleId,
                        PermissionId = permId,
                        IsGranted = true,
                        CreatedAt = DateTime.UtcNow
                    });
                }
            }

            await _context.SaveChangesAsync();

            // Save role-level transaction type permissions if configured, restricted, or any action is checked
            bool hasAnyExistingTt = await _context.RoleTransactionTypePermissions
                .AsNoTracking()
                .AnyAsync(p => p.RoleId == roleId);
            bool hasAnyCheckedTt = transactionTypePermissions != null && transactionTypePermissions.Any(t =>
                t.CanView || t.CanCreate || t.CanEdit || t.CanDelete || t.CanPost || t.CanUnpost || t.CanConvert);

            if (transactionTypePermissions != null && transactionTypePermissions.Any() && (restrictTransactionTypes || hasAnyExistingTt || hasAnyCheckedTt))
            {
                await _ttService.SaveRolePermissionsAsync(roleId, transactionTypePermissions);
            }

            // Refresh security stamps for users in this role so permission changes take effect promptly
            if (!string.IsNullOrEmpty(role.Name))
            {
                var roleUsers = await _userManager.GetUsersInRoleAsync(role.Name);
                foreach (var u in roleUsers)
                {
                    await _userManager.UpdateSecurityStampAsync(u);
                }
            }

            await _audit.LogUpdateAsync(SC_Code, SC_Name, SC_Module,
                entityName: "RolePermissions",
                entityId: role.Id,
                oldValues: new { RoleName = role.Name, PermissionIds = oldPermIds },
                newValues: new { RoleName = role.Name, PermissionIds = selectedPermissionIds?.Distinct().ToList() ?? new List<int>() });

            TempData["SuccessMessage"] = $"Permissions updated for role '{role.Name}' successfully.";
            return RedirectToAction(nameof(Permissions), new { roleId });
        }

        // ─── Localization Helpers for Read-Only Screens Explorer ────────────────
        private string LocalizeModule(string mod, bool isRtl)
        {
            var loc = _localizer[mod];
            if (!loc.ResourceNotFound) return loc.Value;
            return mod switch
            {
                "FixedAssets" => isRtl ? "الأصول الثابتة" : "Fixed Assets",
                _ => mod
            };
        }

        private string LocalizeScreen(string scr, string? desc, bool isRtl)
        {
            if (isRtl && !string.IsNullOrWhiteSpace(desc))
                return desc!;
            var loc = _localizer[scr];
            if (!loc.ResourceNotFound) return loc.Value;
            return scr switch
            {
                "StockTransfer" => isRtl ? "التحويلات المخزنية" : "Stock Transfer",
                "PaymentMethodPermissions" => isRtl ? "صلاحيات وسائل الدفع" : "Payment Method Permissions",
                "SystemFeedback" => isRtl ? "ملاحظات واقتراحات النظام" : "System Feedback",
                "UserBranch" => isRtl ? "ربط المستخدمين بالفروع" : "User Branches",
                "UserCompany" => isRtl ? "ربط المستخدمين بالشركات" : "User Companies",
                "Documents" => isRtl ? "المستندات المخزنية" : "Inventory Documents",
                _ => scr
            };
        }

        private string LocalizeAction(string action, bool isRtl)
        {
            if (!isRtl) return action;
            return action switch
            {
                "View" => "عرض",
                "Add" => "إضافة",
                "Create" => "إنشاء",
                "Edit" => "تعديل",
                "Delete" => "حذف",
                "Print" => "طباعة",
                "Approve" => "اعتماد",
                "Cancel" => "إلغاء",
                "Post" => "ترحيل",
                "Unpost" => "فك ترحيل",
                "Export" => "تصدير",
                "ViewPrice" => "عرض السعر",
                "Receive" => "استلام",
                "Deposit" => "إيداع",
                "Collect" => "تحصيل",
                "PartialCollect" => "تحصيل جزئي",
                "Return" => "مرتجع",
                "Clear" => "صرف",
                "Issue" => "إصدار",
                "Reverse" => "عكس",
                "Manage" => "إدارة",
                "AddExpense" => "إضافة مصروف",
                "EditExpense" => "تعديل مصروف",
                "Reallocate" => "إعادة توزيع",
                _ => action
            };
        }

        private static string GetRoleDisplayName(ApplicationRole r, bool isRtl) =>
            isRtl
                ? (!string.IsNullOrWhiteSpace(r.NameAr) ? r.NameAr! : (r.Name ?? string.Empty))
                : (!string.IsNullOrWhiteSpace(r.NameEn) ? r.NameEn! : (r.Name ?? string.Empty));

        // ─── GET: Role Screens Report (Read-Only Inquiry) ───────────────────────
        [HttpGet]
        [HasPermission("Administration.Roles.View")]
        public async Task<IActionResult> ScreensReport(string? roleId = null, string? userId = null, string? module = null, bool includeInactive = false)
        {
            bool isRtl = CultureInfo.CurrentUICulture.TextInfo.IsRightToLeft;

            var allRolesRaw = await _roleManager.Roles
                .AsNoTracking()
                .OrderBy(r => r.Name)
                .ToListAsync();

            var allUsersRaw = await _context.Users
                .AsNoTracking()
                .OrderBy(u => u.FullName)
                .ThenBy(u => u.UserName)
                .Select(u => new UserSummaryItemViewModel
                {
                    Id = u.Id,
                    UserName = u.UserName ?? string.Empty,
                    FullName = !string.IsNullOrWhiteSpace(u.FullName) ? u.FullName : (u.UserName ?? string.Empty),
                    IsActive = u.IsActive
                })
                .ToListAsync();

            var activeUserIdSet = allUsersRaw
                .Where(u => includeInactive || u.IsActive)
                .Select(u => u.Id)
                .ToHashSet();

            var userRolesRaw = await _context.UserRoles
                .AsNoTracking()
                .ToListAsync();

            var userIdsByRole = userRolesRaw
                .Where(ur => activeUserIdSet.Contains(ur.UserId))
                .GroupBy(ur => ur.RoleId)
                .ToDictionary(g => g.Key, g => g.Select(x => x.UserId).Distinct().ToList());

            var userRoleIds = string.IsNullOrWhiteSpace(userId)
                ? null
                : userRolesRaw.Where(ur => ur.UserId == userId).Select(ur => ur.RoleId).ToHashSet();

            var activeRoles = allRolesRaw
                .Where(r => includeInactive || r.IsActive)
                .ToList();

            var filteredRoles = activeRoles
                .Where(r => (string.IsNullOrWhiteSpace(roleId) || r.Id == roleId)
                         && (userRoleIds == null || userRoleIds.Contains(r.Id)))
                .ToList();

            var allPermissions = await _context.Permissions
                .AsNoTracking()
                .OrderBy(p => p.SortOrder)
                .ThenBy(p => p.Module)
                .ThenBy(p => p.Screen)
                .ThenBy(p => p.Id)
                .ToListAsync();

            var activeRoleIds = activeRoles.Select(r => r.Id).ToHashSet();

            var grantedPermsAll = await _context.RolePermissions
                .AsNoTracking()
                .Where(rp => rp.IsGranted && activeRoleIds.Contains(rp.RoleId))
                .Select(rp => new { rp.RoleId, rp.PermissionId })
                .ToListAsync();

            var permById = allPermissions.ToDictionary(p => p.Id, p => p);

            // Role-centric summary rows (counts only for fast initial load with 300+ users)
            var permsByRole = grantedPermsAll
                .Where(rp => permById.ContainsKey(rp.PermissionId))
                .GroupBy(rp => rp.RoleId)
                .ToDictionary(g => g.Key, g => g.Select(x => permById[x.PermissionId]).ToList());

            var roleItems = filteredRoles.Select(r =>
            {
                var rolePerms = permsByRole.TryGetValue(r.Id, out var list) ? list : new List<ERP.Domain.Entities.Permission>();
                if (!string.IsNullOrWhiteSpace(module))
                    rolePerms = rolePerms.Where(p => p.Module == module).ToList();

                int scrCount = rolePerms.Select(p => (p.Module, p.Screen)).Distinct().Count();
                int uCount = userIdsByRole.TryGetValue(r.Id, out var uIds) ? uIds.Count : 0;

                return new RoleScreensItemViewModel
                {
                    RoleId = r.Id,
                    RoleName = r.Name ?? string.Empty,
                    RoleDisplayName = GetRoleDisplayName(r, isRtl),
                    IsActive = r.IsActive,
                    UserCount = uCount,
                    ScreensCount = scrCount
                };
            })
            .OrderBy(r => r.RoleDisplayName)
            .ToList();

            // Screen-centric summary rows (counts only — details loaded on-demand in drawer)
            var grantedByPermId = grantedPermsAll
                .GroupBy(x => x.PermissionId)
                .ToDictionary(g => g.Key, g => g.Select(x => x.RoleId).Distinct().ToList());

            var screenRows = allPermissions
                .Where(p => string.IsNullOrWhiteSpace(module) || p.Module == module)
                .GroupBy(p => new { p.Module, p.Screen })
                .Select(sg =>
                {
                    var desc = sg.Select(x => x.Description).FirstOrDefault(d => !string.IsNullOrWhiteSpace(d));
                    var modDisp = LocalizeModule(sg.Key.Module, isRtl);
                    var scrDisp = LocalizeScreen(sg.Key.Screen, desc, isRtl);

                    var matchedRoleIds = new HashSet<string>();
                    foreach (var perm in sg)
                    {
                        if (!grantedByPermId.TryGetValue(perm.Id, out var rIds)) continue;
                        foreach (var rid in rIds)
                        {
                            if (!string.IsNullOrWhiteSpace(roleId) && rid != roleId) continue;
                            if (userRoleIds != null && !userRoleIds.Contains(rid)) continue;
                            matchedRoleIds.Add(rid);
                        }
                    }

                    var distinctUserIds = new HashSet<string>();
                    foreach (var rid in matchedRoleIds)
                    {
                        if (!userIdsByRole.TryGetValue(rid, out var uIds)) continue;
                        foreach (var uid in uIds)
                        {
                            if (!string.IsNullOrWhiteSpace(userId) && uid != userId) continue;
                            distinctUserIds.Add(uid);
                        }
                    }

                    return new ScreenAccessRowViewModel
                    {
                        Module = sg.Key.Module,
                        ModuleDisplay = modDisp,
                        Screen = sg.Key.Screen,
                        ScreenDisplay = scrDisp,
                        GrantedRolesCount = matchedRoleIds.Count,
                        UsersCount = distinctUserIds.Count
                    };
                })
                .Where(sr => (string.IsNullOrWhiteSpace(roleId) && string.IsNullOrWhiteSpace(userId)) || sr.GrantedRolesCount > 0)
                .OrderBy(sr => sr.ModuleDisplay)
                .ThenBy(sr => sr.ScreenDisplay)
                .ToList();

            var allModules = allPermissions
                .Select(p => p.Module)
                .Distinct()
                .Select(m => new ModuleLookupItem { Module = m, DisplayName = LocalizeModule(m, isRtl) })
                .OrderBy(m => m.DisplayName)
                .ToList();

            var vm = new RoleScreensReportViewModel
            {
                SelectedRoleId = roleId,
                SelectedUserId = userId,
                SelectedModule = module,
                IncludeInactive = includeInactive,
                AllRoles = allRolesRaw.Select(r => new RoleLookupItem
                {
                    Id = r.Id,
                    Name = r.Name ?? string.Empty,
                    DisplayName = GetRoleDisplayName(r, isRtl),
                    IsActive = r.IsActive
                }).OrderBy(r => r.DisplayName).ToList(),
                AllUsers = allUsersRaw.Where(u => includeInactive || u.IsActive).ToList(),
                AllModules = allModules,
                Roles = roleItems,
                Screens = screenRows
            };

            return View(vm);
        }

        // ─── GET: On-Demand Screen Details (Read-Only JSON for Drawer) ──────────
        [HttpGet]
        [HasPermission("Administration.Roles.View")]
        public async Task<IActionResult> ScreenDetails(string module, string screen, string? roleId = null, string? userId = null, bool includeInactive = false)
        {
            if (string.IsNullOrWhiteSpace(module) || string.IsNullOrWhiteSpace(screen))
                return BadRequest();

            bool isRtl = CultureInfo.CurrentUICulture.TextInfo.IsRightToLeft;

            var perms = await _context.Permissions
                .AsNoTracking()
                .Where(p => p.Module == module && p.Screen == screen)
                .OrderBy(p => p.SortOrder)
                .ThenBy(p => p.Id)
                .ToListAsync();

            var permIds = perms.Select(p => p.Id).ToList();
            var desc = perms.Select(p => p.Description).FirstOrDefault(d => !string.IsNullOrWhiteSpace(d));

            var rolesQuery = _roleManager.Roles.AsNoTracking();
            if (!includeInactive) rolesQuery = rolesQuery.Where(r => r.IsActive);
            if (!string.IsNullOrWhiteSpace(roleId)) rolesQuery = rolesQuery.Where(r => r.Id == roleId);

            var rolesList = await rolesQuery.ToListAsync();
            var roleMap = rolesList.ToDictionary(r => r.Id, r => r);
            var candidateRoleIds = roleMap.Keys.ToList();

            var granted = await _context.RolePermissions
                .AsNoTracking()
                .Where(rp => rp.IsGranted && permIds.Contains(rp.PermissionId) && candidateRoleIds.Contains(rp.RoleId))
                .Select(rp => new { rp.RoleId, rp.PermissionId })
                .ToListAsync();

            var permActionMap = perms.ToDictionary(p => p.Id, p => LocalizeAction(p.Action, isRtl));

            var grantedRoleIds = granted.Select(g => g.RoleId).Distinct().ToList();

            var userRoles = await _context.UserRoles
                .AsNoTracking()
                .Where(ur => grantedRoleIds.Contains(ur.RoleId))
                .ToListAsync();

            var userIds = userRoles.Select(ur => ur.UserId).Distinct().ToList();
            if (!string.IsNullOrWhiteSpace(userId))
                userIds = userIds.Where(id => id == userId).ToList();

            var usersRaw = await _context.Users
                .AsNoTracking()
                .Where(u => userIds.Contains(u.Id) && (includeInactive || u.IsActive))
                .OrderBy(u => u.FullName)
                .ThenBy(u => u.UserName)
                .Select(u => new
                {
                    u.Id,
                    UserName = u.UserName ?? string.Empty,
                    FullName = !string.IsNullOrWhiteSpace(u.FullName) ? u.FullName : (u.UserName ?? string.Empty),
                    u.IsActive
                })
                .ToListAsync();

            var validUserIdSet = usersRaw.Select(u => u.Id).ToHashSet();

            var rolesResult = granted
                .GroupBy(g => g.RoleId)
                .Where(g => roleMap.ContainsKey(g.Key))
                .Select(g =>
                {
                    var r = roleMap[g.Key];
                    int rUserCount = userRoles.Count(ur => ur.RoleId == r.Id && validUserIdSet.Contains(ur.UserId));
                    return new
                    {
                        roleId = r.Id,
                        roleName = r.Name ?? string.Empty,
                        roleDisplayName = GetRoleDisplayName(r, isRtl),
                        isActive = r.IsActive,
                        userCount = rUserCount,
                        actions = g.Select(x => permActionMap[x.PermissionId]).Distinct().ToList()
                    };
                })
                .OrderBy(x => x.roleDisplayName)
                .ToList();

            var roleDispById = rolesResult.ToDictionary(r => r.roleId, r => r.roleDisplayName);

            var usersResult = usersRaw.Select(u => new
            {
                id = u.Id,
                userName = u.UserName,
                fullName = u.FullName,
                isActive = u.IsActive,
                roles = userRoles
                    .Where(ur => ur.UserId == u.Id && roleDispById.ContainsKey(ur.RoleId))
                    .Select(ur => roleDispById[ur.RoleId])
                    .Distinct()
                    .OrderBy(n => n)
                    .ToList()
            }).ToList();

            return Json(new
            {
                module,
                moduleDisplay = LocalizeModule(module, isRtl),
                screen,
                screenDisplay = LocalizeScreen(screen, desc, isRtl),
                roles = rolesResult,
                users = usersResult
            });
        }

        // ─── GET: On-Demand Role Details (Read-Only JSON for Drawer) ────────────
        [HttpGet]
        [HasPermission("Administration.Roles.View")]
        public async Task<IActionResult> RoleDetails(string roleId, string? module = null, bool includeInactive = false)
        {
            if (string.IsNullOrWhiteSpace(roleId))
                return BadRequest();

            bool isRtl = CultureInfo.CurrentUICulture.TextInfo.IsRightToLeft;

            var role = await _roleManager.Roles.AsNoTracking().FirstOrDefaultAsync(r => r.Id == roleId);
            if (role == null) return NotFound();

            var permsQuery = _context.RolePermissions
                .AsNoTracking()
                .Where(rp => rp.RoleId == roleId && rp.IsGranted && rp.Permission != null)
                .Select(rp => rp.Permission!);

            if (!string.IsNullOrWhiteSpace(module))
                permsQuery = permsQuery.Where(p => p.Module == module);

            var perms = await permsQuery
                .OrderBy(p => p.Module)
                .ThenBy(p => p.Screen)
                .ThenBy(p => p.SortOrder)
                .ThenBy(p => p.Id)
                .ToListAsync();

            var screensResult = perms
                .GroupBy(p => new { p.Module, p.Screen })
                .Select(sg => new
                {
                    module = sg.Key.Module,
                    moduleDisplay = LocalizeModule(sg.Key.Module, isRtl),
                    screen = sg.Key.Screen,
                    screenDisplay = LocalizeScreen(sg.Key.Screen, sg.Select(x => x.Description).FirstOrDefault(d => !string.IsNullOrWhiteSpace(d)), isRtl),
                    actions = sg.Select(a => LocalizeAction(a.Action, isRtl)).Distinct().ToList()
                })
                .OrderBy(s => s.moduleDisplay)
                .ThenBy(s => s.screenDisplay)
                .ToList();

            var userIds = await _context.UserRoles
                .AsNoTracking()
                .Where(ur => ur.RoleId == roleId)
                .Select(ur => ur.UserId)
                .Distinct()
                .ToListAsync();

            var usersResult = await _context.Users
                .AsNoTracking()
                .Where(u => userIds.Contains(u.Id) && (includeInactive || u.IsActive))
                .OrderBy(u => u.FullName)
                .ThenBy(u => u.UserName)
                .Select(u => new
                {
                    id = u.Id,
                    userName = u.UserName ?? string.Empty,
                    fullName = !string.IsNullOrWhiteSpace(u.FullName) ? u.FullName : (u.UserName ?? string.Empty),
                    isActive = u.IsActive
                })
                .ToListAsync();

            return Json(new
            {
                roleId = role.Id,
                roleName = role.Name ?? string.Empty,
                roleDisplayName = GetRoleDisplayName(role, isRtl),
                isActive = role.IsActive,
                screens = screensResult,
                users = usersResult
            });
        }
    }
}
