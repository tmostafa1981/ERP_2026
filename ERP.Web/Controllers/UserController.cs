using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using ERP.Application.Interfaces;
using ERP.Infrastructure.Data;
using ERP.Infrastructure.Identity;
using ERP.Web.Authorization;
using ERP.Web.Extensions;
using ERP.Web.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Localization;

namespace ERP.Web.Controllers
{
    [Authorize]
    public class UserController : Controller
    {
        private readonly UserManager<ApplicationUser> _userManager;
        private readonly RoleManager<ApplicationRole> _roleManager;
        private readonly ErpDbContext _context;
        private readonly ICurrentUserContext _userContext;
        private readonly IAuditService _audit;
        private readonly IStringLocalizer<ERP.Web.Resources.SharedResource> _localizer;

        // ─── Screen constants ─────────────────────────────────────────────────────
        private const string SC_Code   = "USR001";
        private const string SC_Name   = "Users";
        private const string SC_Module = "Administration";

        public UserController(
            UserManager<ApplicationUser> userManager,
            RoleManager<ApplicationRole> roleManager,
            ErpDbContext context,
            ICurrentUserContext userContext,
            IAuditService audit,
            IStringLocalizer<ERP.Web.Resources.SharedResource> localizer)
        {
            _userManager = userManager;
            _roleManager = roleManager;
            _context     = context;
            _userContext = userContext;
            _audit       = audit;
            _localizer   = localizer;
        }

        // ─── GET: User List (Paginated, Searchable, Filterable) ───────────────────
        [HasPermission("Administration.Users.View")]
        public async Task<IActionResult> Index(string searchTerm = "", string statusFilter = "All", int pageNumber = 1, int pageSize = 10)
        {
            var query = _userManager.Users.AsQueryable();

            // Search filter
            if (!string.IsNullOrWhiteSpace(searchTerm))
            {
                var term = searchTerm.Trim().ToLower();
                query = query.Where(u =>
                    u.EmployeeCode.ToLower().Contains(term) ||
                    u.UserName!.ToLower().Contains(term) ||
                    (u.Email != null && u.Email.ToLower().Contains(term)) ||
                    (u.FullNameAr != null && u.FullNameAr.ToLower().Contains(term)) ||
                    (u.FullNameEn != null && u.FullNameEn.ToLower().Contains(term)) ||
                    (u.Mobile != null && u.Mobile.ToLower().Contains(term)));
            }

            // Status filter
            if (statusFilter == "Active") query = query.Where(u => u.IsActive);
            else if (statusFilter == "Inactive") query = query.Where(u => !u.IsActive);
            else if (statusFilter == "Locked") query = query.Where(u => u.LockoutEnd.HasValue && u.LockoutEnd.Value > DateTimeOffset.UtcNow);

            var totalItems = await query.CountAsync();
            pageNumber = Math.Max(1, pageNumber);

            var users = await query
                .OrderByDescending(u => u.CreatedAt)
                .Skip((pageNumber - 1) * pageSize)
                .Take(pageSize)
                .ToListAsync();

            var userIds = users.Select(u => u.Id).ToList();
            var userRolesQuery = await (from ur in _context.UserRoles.AsNoTracking()
                                        join r in _context.Roles.AsNoTracking() on ur.RoleId equals r.Id
                                        where userIds.Contains(ur.UserId)
                                        select new { ur.UserId, RoleName = r.Name })
                                        .ToListAsync();

            var userRolesMap = userRolesQuery
                .GroupBy(x => x.UserId)
                .ToDictionary(g => g.Key, g => g.Select(x => x.RoleName ?? string.Empty).ToList());

            var userItems = new List<UserItemViewModel>();
            foreach (var u in users)
            {
                var roles = userRolesMap.TryGetValue(u.Id, out var rList) ? rList : new List<string>();
                var isLocked = u.LockoutEnd.HasValue && u.LockoutEnd.Value > DateTimeOffset.UtcNow;

                userItems.Add(new UserItemViewModel
                {
                    Id = u.Id,
                    EmployeeCode = u.EmployeeCode,
                    UserName = u.UserName ?? string.Empty,
                    FullNameAr = u.FullNameAr,
                    FullNameEn = u.FullNameEn,
                    Email = u.Email ?? string.Empty,
                    Mobile = u.Mobile,
                    IsActive = u.IsActive,
                    IsLockedOut = isLocked,
                    HasAllBranches = u.HasAllBranches,
                    Roles = roles,
                    CreatedAt = u.CreatedAt
                });
            }

            ViewBag.AllRoles = await _roleManager.Roles.Where(r => r.IsActive).ToListAsync();

            var vm = new UserListViewModel
            {
                Users = userItems,
                SearchTerm = searchTerm,
                StatusFilter = statusFilter,
                PageNumber = pageNumber,
                PageSize = pageSize,
                TotalItems = totalItems
            };

            return View(vm);
        }

        // ─── POST: Create User ───────────────────────────────────────────────────
        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission("Administration.Users.Add")]
        public async Task<IActionResult> Create(UserCreateEditViewModel model)
        {
            if (string.IsNullOrWhiteSpace(model.EmployeeCode))
                ModelState.AddModelError("EmployeeCode", "كود الموظف مطلوب.");

            if (string.IsNullOrWhiteSpace(model.FullNameAr) && string.IsNullOrWhiteSpace(model.FullNameEn))
                ModelState.AddModelError("FullNameAr", "اسم المستخدم بالعربي أو بالإنجليزي مطلوب.");

            if (!string.IsNullOrWhiteSpace(model.EmployeeCode))
            {
                var existingEmpCode = await _userManager.Users.FirstOrDefaultAsync(u => u.EmployeeCode == model.EmployeeCode.Trim());
                if (existingEmpCode != null)
                {
                    ModelState.AddModelError("EmployeeCode", $"كود الموظف '{model.EmployeeCode}' مسجل لمستخدم آخر بالفعل.");
                }
            }

            if (ModelState.IsValid)
            {
                var username = !string.IsNullOrWhiteSpace(model.UserName) ? model.UserName.Trim() : model.EmployeeCode.Trim();

                var user = new ApplicationUser
                {
                    UserName = username,
                    EmployeeCode = model.EmployeeCode.Trim(),
                    FullNameAr = model.FullNameAr?.Trim() ?? string.Empty,
                    FullNameEn = model.FullNameEn?.Trim() ?? string.Empty,
                    FullName = model.FullNameAr ?? model.FullNameEn ?? username,
                    Email = model.Email?.Trim(),
                    Mobile = model.Mobile?.Trim() ?? string.Empty,
                    PhoneNumber = model.Mobile?.Trim(),
                    IsActive = model.IsActive,
                    LockoutEnabled = model.LockoutEnabled,
                    PasswordResetRequired = model.PasswordResetRequired,
                    HasAllBranches = model.HasAllBranches,
                    CreatedAt = DateTime.UtcNow,
                    CreatedBy = _userContext.Username
                };

                var pwd = !string.IsNullOrWhiteSpace(model.Password) ? model.Password : "User@123";
                var result = await _userManager.CreateAsync(user, pwd);

                if (result.Succeeded)
                {
                    if (model.SelectedRoleIds != null && model.SelectedRoleIds.Any())
                    {
                        var roles = await _roleManager.Roles.Where(r => model.SelectedRoleIds.Contains(r.Id)).Select(r => r.Name!).ToListAsync();
                        bool callerIsAdmin = User.IsInRole("Admin") || User.IsInRole("System Administrator");
                        if (!callerIsAdmin)
                        {
                            roles = roles.Where(r => !r.Equals("Admin", StringComparison.OrdinalIgnoreCase)
                                                  && !r.Equals("System Administrator", StringComparison.OrdinalIgnoreCase)).ToList();
                        }
                        if (roles.Any())
                        {
                            await _userManager.AddToRolesAsync(user, roles);
                        }
                    }

                    // ── Audit: Create ─────────────────────────────────────────────
                    await _audit.LogCreateAsync(SC_Code, SC_Name, SC_Module,
                        entityName: "User",
                        entityId:   user.Id,
                        newValues: new {
                            user.Id, user.EmployeeCode, user.UserName,
                            user.FullNameAr, user.FullNameEn,
                            user.Email, user.Mobile,
                            user.IsActive, user.HasAllBranches,
                            user.PasswordResetRequired
                        });

                    if (Request.IsAjaxRequest())
                        return this.JsonSuccess($"تم إنشاء المستخدم '{user.EmployeeCode}' بنجاح.");

                    TempData["SuccessMessage"] = $"تم إنشاء المستخدم '{user.EmployeeCode}' بنجاح.";
                    return RedirectToAction(nameof(Index));
                }

                foreach (var err in result.Errors)
                {
                    ModelState.AddModelError("", err.Description);
                }
            }

            if (Request.IsAjaxRequest())
                return this.JsonValidationFailure(ModelState, "يرجى تصحيح أخطاء الإدخال الموضحة أدناه.");

            TempData["ErrorMessage"] = string.Join(" | ", ModelState.Values.SelectMany(v => v.Errors).Select(e => e.ErrorMessage));
            return RedirectToAction(nameof(Index));
        }

        // ─── POST: Edit User ─────────────────────────────────────────────────────
        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission("Administration.Users.Edit")]
        public async Task<IActionResult> Edit(UserCreateEditViewModel model)
        {
            if (string.IsNullOrEmpty(model.Id))
            {
                if (Request.IsAjaxRequest())
                    return this.JsonValidationFailure(new[] { "المستخدم غير موجود أو تم حذفه." });
                return NotFound();
            }

            var user = await _userManager.FindByIdAsync(model.Id);
            if (user == null)
            {
                if (Request.IsAjaxRequest())
                    return this.JsonValidationFailure(new[] { "المستخدم غير موجود أو تم حذفه." });
                return NotFound();
            }

            bool callerIsAdmin = User.IsInRole("Admin") || User.IsInRole("System Administrator");
            bool targetIsAdmin = await _userManager.IsInRoleAsync(user, "Admin") || await _userManager.IsInRoleAsync(user, "System Administrator");
            if (targetIsAdmin && !callerIsAdmin)
            {
                if (Request.IsAjaxRequest())
                    return this.JsonValidationFailure(new[] { "غير مصرح لك بتعديل حساب مدير النظام." });
                return Forbid();
            }

            if (string.IsNullOrWhiteSpace(model.EmployeeCode))
                ModelState.AddModelError("EmployeeCode", "كود الموظف مطلوب.");

            if (string.IsNullOrWhiteSpace(model.FullNameAr) && string.IsNullOrWhiteSpace(model.FullNameEn))
                ModelState.AddModelError("FullNameAr", "اسم المستخدم بالعربي أو بالإنجليزي مطلوب.");

            // Check EmployeeCode uniqueness if changed
            if (!string.IsNullOrWhiteSpace(model.EmployeeCode) && user.EmployeeCode != model.EmployeeCode.Trim())
            {
                var codeExists = await _userManager.Users.AnyAsync(u => u.EmployeeCode == model.EmployeeCode.Trim() && u.Id != user.Id);
                if (codeExists)
                {
                    ModelState.AddModelError("EmployeeCode", $"كود الموظف '{model.EmployeeCode}' مسجل لمستخدم آخر بالفعل.");
                }
            }

            if (ModelState.IsValid)
            {
                // ── Capture OldValues BEFORE any changes ──────────────────────────────
                var oldValues = new {
                    user.Id, user.EmployeeCode, user.UserName,
                    user.FullNameAr, user.FullNameEn,
                    user.Email, user.Mobile,
                    user.IsActive, user.HasAllBranches,
                    user.PasswordResetRequired
                };

                user.EmployeeCode         = model.EmployeeCode.Trim();
                user.FullNameAr           = model.FullNameAr?.Trim() ?? string.Empty;
                user.FullNameEn           = model.FullNameEn?.Trim() ?? string.Empty;
                user.FullName             = user.FullNameAr;
                user.Email                = model.Email?.Trim();
                user.Mobile               = model.Mobile?.Trim() ?? string.Empty;
                user.PhoneNumber          = model.Mobile?.Trim();
                user.IsActive             = model.IsActive;
                user.LockoutEnabled       = model.LockoutEnabled;
                user.PasswordResetRequired = model.PasswordResetRequired;
                user.HasAllBranches       = model.HasAllBranches;
                user.UpdatedAt            = DateTime.UtcNow;
                user.UpdatedBy            = _userContext.Username;

                var result = await _userManager.UpdateAsync(user);
                if (result.Succeeded)
                {
                    // Update roles
                    var currentRoles = await _userManager.GetRolesAsync(user);
                    await _userManager.RemoveFromRolesAsync(user, currentRoles);

                    if (model.SelectedRoleIds != null && model.SelectedRoleIds.Any())
                    {
                        var newRoles = await _roleManager.Roles.Where(r => model.SelectedRoleIds.Contains(r.Id)).Select(r => r.Name!).ToListAsync();
                        if (!callerIsAdmin)
                        {
                            newRoles = newRoles.Where(r => !r.Equals("Admin", StringComparison.OrdinalIgnoreCase)
                                                        && !r.Equals("System Administrator", StringComparison.OrdinalIgnoreCase)).ToList();
                        }
                        if (newRoles.Any())
                        {
                            await _userManager.AddToRolesAsync(user, newRoles);
                        }
                    }

                    await _userManager.UpdateSecurityStampAsync(user);

                    // ── Audit: Update ─────────────────────────────────────────────────
                    await _audit.LogUpdateAsync(SC_Code, SC_Name, SC_Module,
                        entityName: "User",
                        entityId:   user.Id,
                        oldValues:  oldValues,
                        newValues: new {
                            user.Id, user.EmployeeCode, user.UserName,
                            user.FullNameAr, user.FullNameEn,
                            user.Email, user.Mobile,
                            user.IsActive, user.HasAllBranches,
                            user.PasswordResetRequired
                        });

                    if (Request.IsAjaxRequest())
                        return this.JsonSuccess($"تم تحديث بيانات المستخدم '{user.EmployeeCode}' بنجاح.");

                    TempData["SuccessMessage"] = $"تم تحديث بيانات المستخدم '{user.EmployeeCode}' بنجاح.";
                    return RedirectToAction(nameof(Index));
                }

                foreach (var err in result.Errors)
                {
                    ModelState.AddModelError("", err.Description);
                }
            }

            if (Request.IsAjaxRequest())
                return this.JsonValidationFailure(ModelState, "يرجى تصحيح أخطاء الإدخال الموضحة أدناه.");

            TempData["ErrorMessage"] = string.Join(" | ", ModelState.Values.SelectMany(v => v.Errors).Select(e => e.ErrorMessage));
            return RedirectToAction(nameof(Index));
        }

        // ─── POST: Toggle Active / Inactive ─────────────────────────────────────
        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission("Administration.Users.Edit")]
        public async Task<IActionResult> ToggleActive(string userId)
        {
            var user = await _userManager.FindByIdAsync(userId);
            if (user == null) return NotFound();

            bool callerIsAdmin = User.IsInRole("Admin") || User.IsInRole("System Administrator");
            if ((await _userManager.IsInRoleAsync(user, "Admin") || await _userManager.IsInRoleAsync(user, "System Administrator")) && !callerIsAdmin)
                return Forbid();

            user.IsActive = !user.IsActive;
            user.UpdatedAt = DateTime.UtcNow;
            user.UpdatedBy = _userContext.Username;

            await _userManager.UpdateAsync(user);
            await _userManager.UpdateSecurityStampAsync(user);
            TempData["SuccessMessage"] = user.IsActive ? $"User '{user.EmployeeCode}' activated." : $"User '{user.EmployeeCode}' deactivated.";
            return RedirectToAction(nameof(Index));
        }

        // ─── POST: Toggle Lockout / Unlock ──────────────────────────────────────
        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission("Administration.Users.Edit")]
        public async Task<IActionResult> ToggleLockout(string userId)
        {
            var user = await _userManager.FindByIdAsync(userId);
            if (user == null) return NotFound();

            bool callerIsAdmin = User.IsInRole("Admin") || User.IsInRole("System Administrator");
            if ((await _userManager.IsInRoleAsync(user, "Admin") || await _userManager.IsInRoleAsync(user, "System Administrator")) && !callerIsAdmin)
                return Forbid();

            bool isCurrentlyLocked = user.LockoutEnd.HasValue && user.LockoutEnd.Value > DateTimeOffset.UtcNow;
            if (isCurrentlyLocked)
            {
                await _userManager.SetLockoutEndDateAsync(user, null);
                TempData["SuccessMessage"] = $"User '{user.EmployeeCode}' has been unlocked.";
            }
            else
            {
                await _userManager.SetLockoutEndDateAsync(user, DateTimeOffset.UtcNow.AddYears(100));
                await _userManager.UpdateSecurityStampAsync(user);
                TempData["SuccessMessage"] = $"User '{user.EmployeeCode}' has been locked.";
            }

            return RedirectToAction(nameof(Index));
        }

        // ─── POST: Reset Password ───────────────────────────────────────────────
        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission("Administration.Users.Edit")]
        public async Task<IActionResult> ResetPassword(ResetPasswordViewModel model)
        {
            var user = await _userManager.FindByIdAsync(model.UserId);
            if (user == null)
            {
                if (Request.IsAjaxRequest())
                    return this.JsonValidationFailure(new[] { "المستخدم غير موجود أو تم حذفه." });
                return NotFound();
            }

            bool callerIsAdmin = User.IsInRole("Admin") || User.IsInRole("System Administrator");
            if ((await _userManager.IsInRoleAsync(user, "Admin") || await _userManager.IsInRoleAsync(user, "System Administrator")) && !callerIsAdmin)
            {
                if (Request.IsAjaxRequest())
                    return this.JsonValidationFailure(new[] { "غير مصرح لك بإعادة تعيين كلمة مرور مدير النظام." });
                return Forbid();
            }

            var token = await _userManager.GeneratePasswordResetTokenAsync(user);
            var result = await _userManager.ResetPasswordAsync(user, token, model.NewPassword);

            if (result.Succeeded)
            {
                user.PasswordResetRequired = model.RequirePasswordResetOnNextLogin;
                await _userManager.UpdateAsync(user);
                await _userManager.UpdateSecurityStampAsync(user);

                if (Request.IsAjaxRequest())
                    return this.JsonSuccess($"تم إعادة تعيين كلمة المرور للمستخدم '{user.EmployeeCode}' بنجاح.");

                TempData["SuccessMessage"] = $"تم إعادة تعيين كلمة المرور للمستخدم '{user.EmployeeCode}' بنجاح.";
                return RedirectToAction(nameof(Index));
            }

            if (Request.IsAjaxRequest())
                return this.JsonValidationFailure(result.Errors.Select(e => e.Description), "تعذر إعادة تعيين كلمة المرور.");

            TempData["ErrorMessage"] = string.Join(" | ", result.Errors.Select(e => e.Description));
            return RedirectToAction(nameof(Index));
        }

        // ─── GET: Live Roles Permissions Summary (AJAX for User Create/Edit Modal) ──
        [HttpGet]
        [HasPermission("Administration.Users.View")]
        public async Task<IActionResult> GetRolesPermissionsSummary([FromQuery] List<string>? roleIds)
        {
            var distinctRoleIds = (roleIds ?? new List<string>())
                .Where(id => !string.IsNullOrWhiteSpace(id))
                .Distinct()
                .ToList();

            if (!distinctRoleIds.Any())
            {
                return Json(new { totalGranted = 0, permissions = Array.Empty<object>() });
            }

            var rows = await BuildUserPermissionsRowsAsync(distinctRoleIds);
            var granted = rows
                .Where(r => r.IsGranted)
                .Select(r => new
                {
                    r.PermissionId,
                    r.Code,
                    r.Module,
                    r.ModuleDisplay,
                    r.Screen,
                    r.ScreenDisplay,
                    r.Action,
                    r.NameAr,
                    r.NameEn,
                    r.GrantedByRoles
                })
                .ToList();

            return Json(new { totalGranted = granted.Count, permissions = granted });
        }

        // ─── GET: User Permissions Inquiry / Report (All Screens & Actions in One View) ──
        [HttpGet]
        [HasPermission("Administration.Users.View")]
        public async Task<IActionResult> PermissionsReport(string? userId)
        {
            var allUsers = await _userManager.Users
                .AsNoTracking()
                .OrderBy(u => u.EmployeeCode)
                .Select(u => new UserLookupItem
                {
                    Id = u.Id,
                    EmployeeCode = u.EmployeeCode,
                    UserName = u.UserName ?? string.Empty,
                    DisplayName = !string.IsNullOrWhiteSpace(u.FullNameAr)
                        ? $"{u.EmployeeCode} - {u.FullNameAr} ({u.UserName})"
                        : $"{u.EmployeeCode} - {u.UserName}"
                })
                .ToListAsync();

            var vm = new UserPermissionsReportViewModel
            {
                AllUsers = allUsers,
                SelectedUserId = userId
            };

            if (string.IsNullOrWhiteSpace(userId) && allUsers.Any())
            {
                userId = allUsers.First().Id;
                vm.SelectedUserId = userId;
            }

            if (!string.IsNullOrWhiteSpace(userId))
            {
                var user = await _userManager.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == userId);
                if (user != null)
                {
                    vm.EmployeeCode = user.EmployeeCode;
                    vm.UserName = user.UserName ?? string.Empty;
                    vm.FullName = !string.IsNullOrWhiteSpace(user.FullNameAr) ? user.FullNameAr : (user.FullNameEn ?? user.UserName ?? string.Empty);
                    vm.IsActive = user.IsActive;
                    vm.HasAllBranches = user.HasAllBranches;

                    var userRoles = await (from ur in _context.UserRoles.AsNoTracking()
                                           join r in _context.Roles.AsNoTracking() on ur.RoleId equals r.Id
                                           where ur.UserId == user.Id
                                           select new { r.Id, Name = r.Name ?? string.Empty, r.NameAr })
                                           .ToListAsync();

                    vm.AssignedRoles = userRoles.Select(r => !string.IsNullOrWhiteSpace(r.NameAr) ? r.NameAr : r.Name).ToList();
                    var roleIds = userRoles.Select(r => r.Id).ToList();
                    vm.Permissions = await BuildUserPermissionsRowsAsync(roleIds);
                }
            }

            return View(vm);
        }

        private async Task<List<UserPermissionRowViewModel>> BuildUserPermissionsRowsAsync(List<string> roleIds)
        {
            bool isRtl = CultureInfo.CurrentUICulture.TextInfo.IsRightToLeft;

            var allPermissions = await _context.Permissions
                .AsNoTracking()
                .OrderBy(p => p.SortOrder)
                .ThenBy(p => p.Module)
                .ThenBy(p => p.Screen)
                .ThenBy(p => p.Id)
                .ToListAsync();

            var rolePermMap = new Dictionary<int, List<string>>();
            if (roleIds.Any())
            {
                var grantedPairs = await (from rp in _context.RolePermissions.AsNoTracking()
                                          join r in _context.Roles.AsNoTracking() on rp.RoleId equals r.Id
                                          where roleIds.Contains(rp.RoleId) && rp.IsGranted
                                          select new
                                          {
                                              rp.PermissionId,
                                              RoleLabel = isRtl && !string.IsNullOrWhiteSpace(r.NameAr) ? r.NameAr : (r.Name ?? string.Empty)
                                          })
                                          .ToListAsync();

                rolePermMap = grantedPairs
                    .GroupBy(x => x.PermissionId)
                    .ToDictionary(g => g.Key, g => g.Select(x => x.RoleLabel).Distinct().ToList());
            }

            // Compute screen title fallback per Screen within each Module
            var screenTitleMap = allPermissions
                .GroupBy(p => new { p.Module, p.Screen })
                .ToDictionary(
                    g => (g.Key.Module, g.Key.Screen),
                    g =>
                    {
                        var desc = g.Select(x => x.Description).FirstOrDefault(d => !string.IsNullOrWhiteSpace(d));
                        if (isRtl && !string.IsNullOrWhiteSpace(desc))
                            return desc!;
                        var loc = _localizer[g.Key.Screen];
                        return loc.ResourceNotFound ? g.Key.Screen : loc.Value;
                    });

            return allPermissions.Select(p =>
            {
                var modLoc = _localizer[p.Module];
                var modDisplay = modLoc.ResourceNotFound ? p.Module : modLoc.Value;
                var scrDisplay = screenTitleMap.TryGetValue((p.Module, p.Screen), out var sDisp) ? sDisp : p.Screen;
                var grantedBy = rolePermMap.TryGetValue(p.Id, out var rList) ? rList : new List<string>();

                return new UserPermissionRowViewModel
                {
                    PermissionId = p.Id,
                    Code = p.Code,
                    Module = p.Module,
                    ModuleDisplay = modDisplay,
                    Screen = p.Screen,
                    ScreenDisplay = scrDisplay,
                    Action = p.Action,
                    NameAr = p.NameAr,
                    NameEn = p.NameEn,
                    IsGranted = grantedBy.Any(),
                    GrantedByRoles = grantedBy
                };
            }).ToList();
        }
    }
}
