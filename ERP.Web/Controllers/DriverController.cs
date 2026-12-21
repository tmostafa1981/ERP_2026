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
    public class DriverController : Controller
    {
        private readonly ErpDbContext _context;
        private readonly ICurrentUserContext _currentUser;
        private readonly IAuditService _audit;
        private readonly ICodeSequenceService _sequenceService;

        private const string SC_Code = "DRVR001";
        private const string SC_Name = "Drivers";
        private const string SC_Module = "MasterData";
        private const string EntityName = "Driver";

        public DriverController(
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
        [HasPermission("MasterData.Drivers.View")]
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

            var query = _context.Drivers
                .Include(d => d.Branch)
                .AsNoTracking();

            if (currentBranchId > 0)
            {
                query = query.Where(d => d.BranchId == currentBranchId);
            }
            else if (effectiveBranchId.HasValue && effectiveBranchId.Value > 0)
            {
                if (!_currentUser.CanAccessBranch(effectiveBranchId.Value))
                    return Forbid();

                query = query.Where(d => d.BranchId == effectiveBranchId.Value);
            }
            else if (!_currentUser.HasAllBranches)
            {
                query = query.Where(d => d.BranchId == _currentUser.BranchId);
            }

            if (isActive.HasValue)
            {
                query = query.Where(d => d.IsActive == isActive.Value);
            }

            if (!string.IsNullOrWhiteSpace(searchString))
            {
                searchString = searchString.Trim();
                query = query.Where(d =>
                    d.Code.Contains(searchString) ||
                    d.NameAr.Contains(searchString) ||
                    d.NameEn.Contains(searchString) ||
                    (d.Phone != null && d.Phone.Contains(searchString)) ||
                    (d.Address != null && d.Address.Contains(searchString)));
            }

            int totalCount = await query.CountAsync();
            var items = await query
                .OrderBy(d => d.BranchId).ThenBy(d => d.Code)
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
        [HasPermission("MasterData.Drivers.Add")]
        public async Task<IActionResult> Create(Driver model, bool? isManualCode = null)
        {
            if (_currentUser.BranchId > 0)
            {
                model.BranchId = _currentUser.BranchId;
            }

            if (model.BranchId <= 0 || !_currentUser.CanAccessBranch(model.BranchId))
                ModelState.AddModelError("BranchId", "يرجى تحديد فرع صحيح تملك صلاحية الوصول إليه.");

            bool shouldAutoCode = isManualCode.HasValue
                ? (!isManualCode.Value && await _sequenceService.IsAutoEnabledAsync(EntityName, model.BranchId))
                : (string.IsNullOrWhiteSpace(model.Code) || (await _sequenceService.IsAutoEnabledAsync(EntityName, model.BranchId) && !await _sequenceService.IsManualAllowedAsync(EntityName, model.BranchId)));

            if (model.BranchId > 0 && shouldAutoCode)
            {
                model.Code = await _sequenceService.GetNextCodeAsync(EntityName, model.BranchId);
            }

            if (string.IsNullOrWhiteSpace(model.Code))
                ModelState.AddModelError("Code", "كود السائق مطلوب.");
            else if (await _context.Drivers.IgnoreQueryFilters().AnyAsync(d => d.BranchId == model.BranchId && d.Code == model.Code.Trim()))
                ModelState.AddModelError("Code", "كود السائق مسجل مسبقاً في هذا الفرع.");

            if (string.IsNullOrWhiteSpace(model.NameAr))
                ModelState.AddModelError("NameAr", "اسم السائق بالعربي مطلوب.");

            if (string.IsNullOrWhiteSpace(model.NameEn))
                model.NameEn = model.NameAr?.Trim() ?? string.Empty;

            if (ModelState.IsValid)
            {
                model.Code = model.Code.Trim();
                model.NameAr = model.NameAr?.Trim() ?? string.Empty;
                model.NameEn = string.IsNullOrWhiteSpace(model.NameEn) ? model.NameAr : model.NameEn.Trim();
                model.Phone = string.IsNullOrWhiteSpace(model.Phone) ? null : model.Phone.Trim();
                model.Address = string.IsNullOrWhiteSpace(model.Address) ? null : model.Address.Trim();
                model.Notes = string.IsNullOrWhiteSpace(model.Notes) ? null : model.Notes.Trim();
                model.CreatedAt = DateTime.UtcNow;

                _context.Drivers.Add(model);
                await _context.SaveChangesAsync();

                await _audit.LogCreateAsync(SC_Code, SC_Name, SC_Module,
                    entityName: EntityName,
                    entityId: model.Id.ToString(),
                    newValues: new { model.Id, model.BranchId, model.Code, model.NameAr, model.NameEn, model.Phone, model.Address, model.Notes, model.IsActive });

                if (Request.IsAjaxRequest())
                    return this.JsonSuccess("تم حفظ بيانات السائق بنجاح.", Url.Action(nameof(Index), new { branchId = model.BranchId }));

                TempData["SuccessMessage"] = "تم حفظ بيانات السائق بنجاح.";
                return RedirectToAction(nameof(Index), new { branchId = model.BranchId });
            }

            if (Request.IsAjaxRequest())
                return this.JsonValidationFailure("لا يمكن حفظ السائق. يرجى مراجعة الأخطاء الموضحة وتصحيحها.");

            TempData["ErrorMessage"] = string.Join(" | ", ModelState.Values.SelectMany(v => v.Errors).Select(e => e.ErrorMessage));
            return RedirectToAction(nameof(Index), new { branchId = model.BranchId });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission("MasterData.Drivers.Edit")]
        public async Task<IActionResult> Edit(Driver model)
        {
            var entity = await _context.Drivers.FindAsync(model.Id);
            if (entity == null) return NotFound();

            if (!_currentUser.CanAccessBranch(entity.BranchId))
                return Forbid();

            int targetBranchId = _currentUser.BranchId > 0 ? _currentUser.BranchId : model.BranchId;
            if (!_currentUser.CanAccessBranch(targetBranchId))
                return Forbid();

            if (string.IsNullOrWhiteSpace(model.Code))
                ModelState.AddModelError("Code", "كود السائق مطلوب.");
            else if (await _context.Drivers.IgnoreQueryFilters().AnyAsync(d => d.BranchId == targetBranchId && d.Code == model.Code.Trim() && d.Id != model.Id))
                ModelState.AddModelError("Code", "كود السائق مسجل مسبقاً في هذا الفرع.");

            if (string.IsNullOrWhiteSpace(model.NameAr))
                ModelState.AddModelError("NameAr", "اسم السائق بالعربي مطلوب.");

            if (string.IsNullOrWhiteSpace(model.NameEn))
                model.NameEn = model.NameAr?.Trim() ?? string.Empty;

            if (ModelState.IsValid)
            {
                var oldValues = new
                {
                    entity.Id,
                    entity.BranchId,
                    entity.Code,
                    entity.NameAr,
                    entity.NameEn,
                    entity.Phone,
                    entity.Address,
                    entity.Notes,
                    entity.IsActive
                };

                entity.BranchId = targetBranchId;
                entity.Code = model.Code.Trim();
                entity.NameAr = model.NameAr?.Trim() ?? string.Empty;
                entity.NameEn = string.IsNullOrWhiteSpace(model.NameEn) ? entity.NameAr : model.NameEn.Trim();
                entity.Phone = string.IsNullOrWhiteSpace(model.Phone) ? null : model.Phone.Trim();
                entity.Address = string.IsNullOrWhiteSpace(model.Address) ? null : model.Address.Trim();
                entity.Notes = string.IsNullOrWhiteSpace(model.Notes) ? null : model.Notes.Trim();
                entity.IsActive = model.IsActive;
                entity.UpdatedAt = DateTime.UtcNow;

                if (model.RowVersion != null && model.RowVersion.Length > 0)
                {
                    _context.Entry(entity).Property(e => e.RowVersion).OriginalValue = model.RowVersion;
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
                        entity.Phone,
                        entity.Address,
                        entity.Notes,
                        entity.IsActive
                    });

                if (Request.IsAjaxRequest())
                    return this.JsonSuccess("تم تحديث بيانات السائق بنجاح.", Url.Action(nameof(Index), new { branchId = entity.BranchId }));

                TempData["SuccessMessage"] = "تم تحديث بيانات السائق بنجاح.";
                return RedirectToAction(nameof(Index), new { branchId = entity.BranchId });
            }

            if (Request.IsAjaxRequest())
                return this.JsonValidationFailure("لا يمكن حفظ التعديلات. يرجى مراجعة الأخطاء الموضحة وتصحيحها.");

            TempData["ErrorMessage"] = string.Join(" | ", ModelState.Values.SelectMany(v => v.Errors).Select(e => e.ErrorMessage));
            return RedirectToAction(nameof(Index), new { branchId = entity.BranchId });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission("MasterData.Drivers.Delete")]
        public async Task<IActionResult> Delete(int id)
        {
            var entity = await _context.Drivers.FindAsync(id);
            if (entity == null) return NotFound();

            if (!_currentUser.CanAccessBranch(entity.BranchId))
                return Forbid();

            bool hasDocuments = await _context.DocumentHeaders.IgnoreQueryFilters().AnyAsync(d => d.DriverId == id);
            if (hasDocuments)
            {
                TempData["ErrorMessage"] = "لا يمكن حذف السائق لارتباطه بحركات سابقة. يمكنك تعطيله بدلاً من الحذف.";
                return RedirectToAction(nameof(Index), new { branchId = entity.BranchId });
            }

            var oldValues = new
            {
                entity.Id,
                entity.BranchId,
                entity.Code,
                entity.NameAr,
                entity.NameEn,
                entity.Phone,
                entity.Address,
                entity.Notes,
                entity.IsActive
            };

            try
            {
                _context.Drivers.Remove(entity);
                await _context.SaveChangesAsync();

                await _audit.LogDeleteAsync(SC_Code, SC_Name, SC_Module,
                    entityName: EntityName,
                    entityId: id.ToString(),
                    oldValues: oldValues);

                TempData["SuccessMessage"] = "تم حذف السائق بنجاح.";
            }
            catch (DbUpdateException)
            {
                TempData["ErrorMessage"] = "لا يمكن حذف السائق لوجود سجلات مرتبطة به. يمكنك تعطيله بدلاً من الحذف.";
            }

            return RedirectToAction(nameof(Index), new { branchId = entity.BranchId });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission("MasterData.Drivers.Edit")]
        public async Task<IActionResult> ToggleStatus(int id)
        {
            var entity = await _context.Drivers.FindAsync(id);
            if (entity == null) return NotFound();

            if (!_currentUser.CanAccessBranch(entity.BranchId))
                return Forbid();

            var oldValues = new { entity.Id, entity.BranchId, entity.Code, entity.IsActive };

            entity.IsActive = !entity.IsActive;
            entity.UpdatedAt = DateTime.UtcNow;
            await _context.SaveChangesAsync();

            await _audit.LogUpdateAsync(SC_Code, SC_Name, SC_Module,
                entityName: EntityName,
                entityId: id.ToString(),
                oldValues: oldValues,
                newValues: new { entity.Id, entity.BranchId, entity.Code, entity.IsActive });

            TempData["SuccessMessage"] = entity.IsActive
                ? "تم تفعيل السائق بنجاح."
                : "تم تعطيل السائق بنجاح.";
            return RedirectToAction(nameof(Index), new { branchId = entity.BranchId });
        }
    }
}
