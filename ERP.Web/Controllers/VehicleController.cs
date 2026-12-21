using ERP.Application.Interfaces;
using ERP.Domain.Entities;
using ERP.Infrastructure.Data;
using ERP.Web.Authorization;
using ERP.Web.Extensions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System;
using System.Linq;
using System.Threading.Tasks;

namespace ERP.Web.Controllers
{
    [Authorize]
    public class VehicleController : Controller
    {
        private readonly ErpDbContext _context;
        private readonly ICurrentUserContext _currentUser;
        private readonly IAuditService _audit;
        private readonly ICodeSequenceService _sequenceService;

        private const string SC_Code = "VHCL001";
        private const string SC_Name = "Vehicles";
        private const string SC_Module = "MasterData";
        private const string EntityName = "Vehicle";

        public VehicleController(
            ErpDbContext context,
            ICurrentUserContext currentUser,
            IAuditService audit,
            ICodeSequenceService sequenceService)
        {
            _context = context;
            _currentUser = currentUser;
            _audit = audit;
            _sequenceService = sequenceService;
        }

        [HttpGet]
        [HasPermission("MasterData.Vehicles.View")]
        public async Task<IActionResult> Index(string? searchString, int? branchId, bool? isActive, int page = 1)
        {
            int pageSize = 15;
            if (page < 1) page = 1;

            var branchesQuery = _currentUser.HasAllBranches
                ? _context.Branches.Where(b => b.IsActive)
                : _context.Branches.Where(b => b.IsActive && b.CompanyId == _currentUser.CompanyId);

            var allBranches = await branchesQuery.OrderBy(b => b.Code).ToListAsync();
            if (!_currentUser.HasAllBranches)
            {
                allBranches = allBranches.Where(b => _currentUser.CanAccessBranch(b.Id)).ToList();
            }
            ViewBag.Branches = allBranches;

            int currentBranchId = _currentUser.BranchId;
            int? effectiveBranchId = currentBranchId > 0 ? currentBranchId : branchId;

            var query = _context.Vehicles
                .Include(v => v.Branch)
                .AsNoTracking();

            if (currentBranchId > 0)
            {
                query = query.Where(v => v.BranchId == currentBranchId);
            }
            else if (effectiveBranchId.HasValue && effectiveBranchId.Value > 0)
            {
                if (!_currentUser.CanAccessBranch(effectiveBranchId.Value))
                    return Forbid();

                query = query.Where(v => v.BranchId == effectiveBranchId.Value);
            }
            else if (!_currentUser.HasAllBranches)
            {
                query = query.Where(v => v.BranchId == _currentUser.BranchId);
            }

            if (isActive.HasValue)
            {
                query = query.Where(v => v.IsActive == isActive.Value);
            }

            if (!string.IsNullOrWhiteSpace(searchString))
            {
                searchString = searchString.Trim();
                query = query.Where(v =>
                    v.Code.Contains(searchString) ||
                    v.NameAr.Contains(searchString) ||
                    v.NameEn.Contains(searchString) ||
                    v.PlateNumber.Contains(searchString) ||
                    (v.VehicleType != null && v.VehicleType.Contains(searchString)) ||
                    (v.Model != null && v.Model.Contains(searchString)));
            }

            int totalCount = await query.CountAsync();
            var items = await query
                .OrderBy(v => v.BranchId).ThenBy(v => v.Code)
                .Skip((page - 1) * pageSize)
                .Take(pageSize)
                .ToListAsync();

            int? defaultBranchId = effectiveBranchId.HasValue && effectiveBranchId.Value > 0
                ? effectiveBranchId.Value
                : (allBranches.FirstOrDefault()?.Id ?? _currentUser.BranchId);

            var seqConfig = defaultBranchId.HasValue && defaultBranchId.Value > 0
                ? await _sequenceService.GetConfigAsync(EntityName, defaultBranchId.Value)
                : await _sequenceService.GetConfigAsync(EntityName);

            ViewBag.SearchString = searchString;
            ViewBag.BranchId = effectiveBranchId;
            ViewBag.IsActiveFilter = isActive;
            ViewBag.CurrentPage = page;
            ViewBag.TotalPages = (int)Math.Ceiling(totalCount / (double)pageSize);
            ViewBag.TotalCount = totalCount;
            ViewBag.NextCode = seqConfig.PreviewCode;
            ViewBag.IsAutoCode = seqConfig.IsAuto;
            ViewBag.IsManualAllowed = seqConfig.IsManualAllowed;
            ViewBag.DefaultBranchId = defaultBranchId;

            return View(items);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission("MasterData.Vehicles.Add")]
        public async Task<IActionResult> Create(Vehicle input, bool? isManualCode = null)
        {
            if (_currentUser.BranchId > 0)
            {
                input.BranchId = _currentUser.BranchId;
            }

            if (input.BranchId <= 0 || !_currentUser.CanAccessBranch(input.BranchId))
                ModelState.AddModelError("BranchId", "يرجى تحديد فرع صحيح تملك صلاحية الوصول إليه.");

            bool shouldAutoCode = isManualCode.HasValue
                ? (!isManualCode.Value && await _sequenceService.IsAutoEnabledAsync(EntityName, input.BranchId))
                : (string.IsNullOrWhiteSpace(input.Code) || (await _sequenceService.IsAutoEnabledAsync(EntityName, input.BranchId) && !await _sequenceService.IsManualAllowedAsync(EntityName, input.BranchId)));

            if (input.BranchId > 0 && shouldAutoCode)
            {
                input.Code = await _sequenceService.GetNextCodeAsync(EntityName, input.BranchId);
            }

            if (string.IsNullOrWhiteSpace(input.Code))
                ModelState.AddModelError("Code", "كود السيارة مطلوب.");
            else if (await _context.Vehicles.IgnoreQueryFilters().AnyAsync(v => v.BranchId == input.BranchId && v.Code == input.Code.Trim()))
                ModelState.AddModelError("Code", "كود السيارة مسجل مسبقاً في هذا الفرع.");

            if (string.IsNullOrWhiteSpace(input.NameAr))
                ModelState.AddModelError("NameAr", "اسم أو وصف السيارة مطلوب.");

            if (string.IsNullOrWhiteSpace(input.PlateNumber))
                ModelState.AddModelError("PlateNumber", "رقم اللوحة مطلوب.");
            else if (await _context.Vehicles.IgnoreQueryFilters().AnyAsync(v => v.BranchId == input.BranchId && v.PlateNumber == input.PlateNumber.Trim()))
                ModelState.AddModelError("PlateNumber", "رقم اللوحة مسجل مسبقاً لسيارة أخرى في هذا الفرع.");

            if (string.IsNullOrWhiteSpace(input.NameEn))
                input.NameEn = input.NameAr?.Trim() ?? string.Empty;

            if (ModelState.IsValid)
            {
                input.Code = input.Code.Trim();
                input.NameAr = input.NameAr?.Trim() ?? string.Empty;
                input.NameEn = string.IsNullOrWhiteSpace(input.NameEn) ? input.NameAr : input.NameEn.Trim();
                input.PlateNumber = input.PlateNumber.Trim();
                input.VehicleType = string.IsNullOrWhiteSpace(input.VehicleType) ? null : input.VehicleType.Trim();
                input.Model = string.IsNullOrWhiteSpace(input.Model) ? null : input.Model.Trim();
                input.Notes = string.IsNullOrWhiteSpace(input.Notes) ? null : input.Notes.Trim();
                input.CreatedAt = DateTime.UtcNow;

                _context.Vehicles.Add(input);
                await _context.SaveChangesAsync();

                await _audit.LogCreateAsync(SC_Code, SC_Name, SC_Module,
                    entityName: EntityName,
                    entityId: input.Id.ToString(),
                    newValues: new { input.Id, input.BranchId, input.Code, input.NameAr, input.NameEn, input.PlateNumber, input.VehicleType, input.Model, input.Notes, input.IsActive });

                if (Request.IsAjaxRequest())
                    return this.JsonSuccess("تم حفظ بيانات السيارة بنجاح.", Url.Action(nameof(Index), new { branchId = input.BranchId }));

                TempData["SuccessMessage"] = "تم حفظ بيانات السيارة بنجاح.";
                return RedirectToAction(nameof(Index), new { branchId = input.BranchId });
            }

            if (Request.IsAjaxRequest())
                return this.JsonValidationFailure("لا يمكن حفظ السيارة. يرجى مراجعة الأخطاء الموضحة وتصحيحها.");

            TempData["ErrorMessage"] = string.Join(" | ", ModelState.Values.SelectMany(v => v.Errors).Select(e => e.ErrorMessage));
            return RedirectToAction(nameof(Index), new { branchId = input.BranchId });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission("MasterData.Vehicles.Edit")]
        public async Task<IActionResult> Edit(Vehicle input)
        {
            var entity = await _context.Vehicles.FindAsync(input.Id);
            if (entity == null) return NotFound();

            if (!_currentUser.CanAccessBranch(entity.BranchId))
                return Forbid();

            int targetBranchId = _currentUser.BranchId > 0 ? _currentUser.BranchId : input.BranchId;
            if (!_currentUser.CanAccessBranch(targetBranchId))
                return Forbid();

            if (string.IsNullOrWhiteSpace(input.Code))
                ModelState.AddModelError("Code", "كود السيارة مطلوب.");
            else if (await _context.Vehicles.IgnoreQueryFilters().AnyAsync(v => v.BranchId == targetBranchId && v.Code == input.Code.Trim() && v.Id != input.Id))
                ModelState.AddModelError("Code", "كود السيارة مسجل مسبقاً في هذا الفرع.");

            if (string.IsNullOrWhiteSpace(input.NameAr))
                ModelState.AddModelError("NameAr", "اسم أو وصف السيارة مطلوب.");

            if (string.IsNullOrWhiteSpace(input.PlateNumber))
                ModelState.AddModelError("PlateNumber", "رقم اللوحة مطلوب.");
            else if (await _context.Vehicles.IgnoreQueryFilters().AnyAsync(v => v.BranchId == targetBranchId && v.PlateNumber == input.PlateNumber.Trim() && v.Id != input.Id))
                ModelState.AddModelError("PlateNumber", "رقم اللوحة مسجل مسبقاً لسيارة أخرى في هذا الفرع.");

            if (string.IsNullOrWhiteSpace(input.NameEn))
                input.NameEn = input.NameAr?.Trim() ?? string.Empty;

            if (ModelState.IsValid)
            {
                var oldValues = new
                {
                    entity.Id,
                    entity.BranchId,
                    entity.Code,
                    entity.NameAr,
                    entity.NameEn,
                    entity.PlateNumber,
                    entity.VehicleType,
                    entity.Model,
                    entity.Notes,
                    entity.IsActive
                };

                entity.BranchId = targetBranchId;
                entity.Code = input.Code.Trim();
                entity.NameAr = input.NameAr?.Trim() ?? string.Empty;
                entity.NameEn = string.IsNullOrWhiteSpace(input.NameEn) ? entity.NameAr : input.NameEn.Trim();
                entity.PlateNumber = input.PlateNumber.Trim();
                entity.VehicleType = string.IsNullOrWhiteSpace(input.VehicleType) ? null : input.VehicleType.Trim();
                entity.Model = string.IsNullOrWhiteSpace(input.Model) ? null : input.Model.Trim();
                entity.Notes = string.IsNullOrWhiteSpace(input.Notes) ? null : input.Notes.Trim();
                entity.IsActive = input.IsActive;
                entity.UpdatedAt = DateTime.UtcNow;

                if (input.RowVersion != null && input.RowVersion.Length > 0)
                {
                    _context.Entry(entity).Property(e => e.RowVersion).OriginalValue = input.RowVersion;
                }

                try
                {
                    await _context.SaveChangesAsync();
                }
                catch (DbUpdateConcurrencyException)
                {
                    const string msg = "تم تعديل السجل بواسطة مستخدم آخر. يرجى إعادة التحميل.";
                    if (Request.IsAjaxRequest())
                        return this.JsonValidationFailure(msg);
                    TempData["ErrorMessage"] = msg;
                    return RedirectToAction(nameof(Index), new { branchId = entity.BranchId });
                }

                await _audit.LogUpdateAsync(SC_Code, SC_Name, SC_Module,
                    entityName: EntityName,
                    entityId: entity.Id.ToString(),
                    oldValues: oldValues,
                    newValues: new
                    {
                        entity.Id,
                        entity.BranchId,
                        entity.Code,
                        entity.NameAr,
                        entity.NameEn,
                        entity.PlateNumber,
                        entity.VehicleType,
                        entity.Model,
                        entity.Notes,
                        entity.IsActive
                    });

                if (Request.IsAjaxRequest())
                    return this.JsonSuccess("تم تحديث بيانات السيارة بنجاح.", Url.Action(nameof(Index), new { branchId = entity.BranchId }));

                TempData["SuccessMessage"] = "تم تحديث بيانات السيارة بنجاح.";
                return RedirectToAction(nameof(Index), new { branchId = entity.BranchId });
            }

            if (Request.IsAjaxRequest())
                return this.JsonValidationFailure("لا يمكن حفظ التعديلات. يرجى مراجعة الأخطاء الموضحة وتصحيحها.");

            TempData["ErrorMessage"] = string.Join(" | ", ModelState.Values.SelectMany(v => v.Errors).Select(e => e.ErrorMessage));
            return RedirectToAction(nameof(Index), new { branchId = entity.BranchId });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission("MasterData.Vehicles.Delete")]
        public async Task<IActionResult> Delete(int id)
        {
            var entity = await _context.Vehicles.FindAsync(id);
            if (entity == null) return NotFound();

            if (!_currentUser.CanAccessBranch(entity.BranchId))
                return Forbid();

            bool hasDocuments = await _context.DocumentHeaders.IgnoreQueryFilters().AnyAsync(d => d.VehicleId == id);
            if (hasDocuments)
            {
                TempData["ErrorMessage"] = "لا يمكن حذف السيارة لارتباطها بحركات سابقة. يمكنك تعطيلها بدلاً من الحذف.";
                return RedirectToAction(nameof(Index), new { branchId = entity.BranchId });
            }

            var oldValues = new
            {
                entity.Id,
                entity.BranchId,
                entity.Code,
                entity.NameAr,
                entity.NameEn,
                entity.PlateNumber,
                entity.VehicleType,
                entity.Model,
                entity.Notes,
                entity.IsActive
            };

            try
            {
                _context.Vehicles.Remove(entity);
                await _context.SaveChangesAsync();

                await _audit.LogDeleteAsync(SC_Code, SC_Name, SC_Module,
                    entityName: EntityName,
                    entityId: id.ToString(),
                    oldValues: oldValues);

                TempData["SuccessMessage"] = "تم حذف السيارة بنجاح.";
            }
            catch (DbUpdateException)
            {
                TempData["ErrorMessage"] = "لا يمكن حذف السيارة لوجود سجلات مرتبطة بها. يمكنك تعطيلها بدلاً من الحذف.";
            }

            return RedirectToAction(nameof(Index), new { branchId = entity.BranchId });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission("MasterData.Vehicles.Edit")]
        public async Task<IActionResult> ToggleStatus(int id)
        {
            var entity = await _context.Vehicles.FindAsync(id);
            if (entity == null) return NotFound();

            if (!_currentUser.CanAccessBranch(entity.BranchId))
                return Forbid();

            var oldValues = new { entity.Id, entity.BranchId, entity.Code, entity.PlateNumber, entity.IsActive };

            entity.IsActive = !entity.IsActive;
            entity.UpdatedAt = DateTime.UtcNow;
            await _context.SaveChangesAsync();

            await _audit.LogUpdateAsync(SC_Code, SC_Name, SC_Module,
                entityName: EntityName,
                entityId: id.ToString(),
                oldValues: oldValues,
                newValues: new { entity.Id, entity.BranchId, entity.Code, entity.PlateNumber, entity.IsActive });

            TempData["SuccessMessage"] = entity.IsActive
                ? "تم تفعيل السيارة بنجاح."
                : "تم تعطيل السيارة بنجاح.";
            return RedirectToAction(nameof(Index), new { branchId = entity.BranchId });
        }
    }
}
