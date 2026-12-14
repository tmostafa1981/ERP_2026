using ERP.Application.Interfaces;
using ERP.Domain.Entities;
using ERP.Infrastructure.Data;
using ERP.Web.Authorization;
using ERP.Web.Extensions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;

namespace ERP.Web.Controllers
{
    [Authorize]
    public class BanksController : Controller
    {
        private readonly ErpDbContext _context;
        private readonly IAuditService _audit;
        private readonly ICodeSequenceService _sequenceService;

        private const string SC_Code = "BNK001";
        private const string SC_Name = "Banks";
        private const string SC_Module = "MasterData";
        private const string EntityName = "Bank";

        public BanksController(
            ErpDbContext context,
            IAuditService audit,
            ICodeSequenceService sequenceService)
        {
            _context = context;
            _audit = audit;
            _sequenceService = sequenceService;
        }

        private static bool IsArabicUi =>
            CultureInfo.CurrentUICulture.Name.StartsWith("ar", StringComparison.OrdinalIgnoreCase);

        [HttpGet]
        [HasPermission("MasterData.Banks.View")]
        public async Task<IActionResult> Index(string? searchString, string? status = null, int page = 1)
        {
            if (page < 1) page = 1;
            const int pageSize = 15;

            var baseQuery = _context.Banks.AsNoTracking();

            int totalAll = await baseQuery.CountAsync();
            int totalActive = await baseQuery.CountAsync(b => b.IsActive);
            int totalInactive = totalAll - totalActive;

            var query = baseQuery;

            if (!string.IsNullOrWhiteSpace(searchString))
            {
                searchString = searchString.Trim();
                query = query.Where(b =>
                    b.Code.Contains(searchString) ||
                    b.NameAr.Contains(searchString) ||
                    b.NameEn.Contains(searchString) ||
                    (b.SwiftCode != null && b.SwiftCode.Contains(searchString)));
            }

            if (string.Equals(status, "active", StringComparison.OrdinalIgnoreCase))
                query = query.Where(b => b.IsActive);
            else if (string.Equals(status, "inactive", StringComparison.OrdinalIgnoreCase))
                query = query.Where(b => !b.IsActive);

            int totalCount = await query.CountAsync();
            int totalPages = Math.Max(1, (int)Math.Ceiling(totalCount / (double)pageSize));
            if (page > totalPages) page = totalPages;

            var items = await query
                .OrderBy(b => b.Code)
                .Skip((page - 1) * pageSize)
                .Take(pageSize)
                .ToListAsync();

            var seqConfig = await _sequenceService.GetConfigAsync(EntityName);

            ViewBag.SearchString = searchString;
            ViewBag.StatusFilter = status;
            ViewBag.CurrentPage = page;
            ViewBag.TotalPages = totalPages;
            ViewBag.TotalCount = totalCount;
            ViewBag.TotalAll = totalAll;
            ViewBag.TotalActive = totalActive;
            ViewBag.TotalInactive = totalInactive;
            ViewBag.NextCode = seqConfig.PreviewCode;
            ViewBag.IsAutoCode = seqConfig.IsAuto;
            ViewBag.IsManualAllowed = seqConfig.IsManualAllowed;

            return View(items);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission("MasterData.Banks.Add")]
        public async Task<IActionResult> Create(Bank model, bool? isManualCode = null)
        {
            bool shouldAutoCode = isManualCode.HasValue
                ? (!isManualCode.Value && await _sequenceService.IsAutoEnabledAsync(EntityName))
                : (string.IsNullOrWhiteSpace(model.Code) ||
                   (await _sequenceService.IsAutoEnabledAsync(EntityName) &&
                    !await _sequenceService.IsManualAllowedAsync(EntityName)));

            if (shouldAutoCode)
            {
                model.Code = await _sequenceService.GetNextCodeAsync(EntityName);
            }

            model.Code = model.Code?.Trim() ?? string.Empty;
            model.NameAr = model.NameAr?.Trim() ?? string.Empty;
            model.NameEn = string.IsNullOrWhiteSpace(model.NameEn) ? model.NameAr : model.NameEn.Trim();
            model.SwiftCode = string.IsNullOrWhiteSpace(model.SwiftCode) ? null : model.SwiftCode.Trim().ToUpperInvariant();

            if (string.IsNullOrWhiteSpace(model.Code))
                ModelState.AddModelError("Code", IsArabicUi ? "كود البنك مطلوب." : "Bank code is required.");
            else if (model.Code.Length > 20)
                ModelState.AddModelError("Code", IsArabicUi ? "كود البنك يجب ألا يتجاوز 20 حرفاً." : "Bank code must not exceed 20 characters.");
            else if (await _context.Banks.AnyAsync(b => b.Code == model.Code))
                ModelState.AddModelError("Code", IsArabicUi ? "كود البنك موجود بالفعل." : "Bank code already exists.");

            if (string.IsNullOrWhiteSpace(model.NameAr))
                ModelState.AddModelError("NameAr", IsArabicUi ? "اسم البنك بالعربي مطلوب." : "Arabic bank name is required.");
            else if (model.NameAr.Length > 150)
                ModelState.AddModelError("NameAr", IsArabicUi ? "اسم البنك بالعربي يجب ألا يتجاوز 150 حرفاً." : "Arabic bank name must not exceed 150 characters.");

            if (model.NameEn.Length > 150)
                ModelState.AddModelError("NameEn", IsArabicUi ? "اسم البنك بالإنجليزي يجب ألا يتجاوز 150 حرفاً." : "English bank name must not exceed 150 characters.");

            if (model.SwiftCode != null && model.SwiftCode.Length > 20)
                ModelState.AddModelError("SwiftCode", IsArabicUi ? "كود SWIFT يجب ألا يتجاوز 20 حرفاً." : "SWIFT code must not exceed 20 characters.");

            if (ModelState.IsValid)
            {
                model.CreatedAt = DateTime.UtcNow;

                _context.Banks.Add(model);
                await _context.SaveChangesAsync();

                await _audit.LogCreateAsync(SC_Code, SC_Name, SC_Module,
                    entityName: EntityName,
                    entityId: model.Id.ToString(),
                    newValues: new { model.Id, model.Code, model.NameAr, model.NameEn, model.SwiftCode, model.IsActive });

                var okMsg = IsArabicUi ? "تم إضافة البنك بنجاح." : "Bank added successfully.";
                if (Request.IsAjaxRequest())
                    return this.JsonSuccess(okMsg);

                TempData["SuccessMessage"] = okMsg;
                return RedirectToAction(nameof(Index));
            }

            if (Request.IsAjaxRequest())
                return this.JsonValidationFailure(ModelState, IsArabicUi ? "يرجى تصحيح أخطاء الإدخال الموضحة أدناه." : "Please fix the validation errors below.");

            TempData["ErrorMessage"] = string.Join(" | ", ModelState.Values.SelectMany(v => v.Errors).Select(e => e.ErrorMessage));
            return RedirectToAction(nameof(Index));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission("MasterData.Banks.Edit")]
        public async Task<IActionResult> Edit(Bank model)
        {
            var entity = await _context.Banks.FindAsync(model.Id);
            if (entity == null)
            {
                var notFoundMsg = IsArabicUi ? "البنك غير موجود أو تم حذفه." : "Bank was not found or has been deleted.";
                if (Request.IsAjaxRequest())
                    return this.JsonValidationFailure(new[] { notFoundMsg });
                return NotFound();
            }

            model.Code = model.Code?.Trim() ?? string.Empty;
            model.NameAr = model.NameAr?.Trim() ?? string.Empty;
            model.NameEn = string.IsNullOrWhiteSpace(model.NameEn) ? model.NameAr : model.NameEn.Trim();
            model.SwiftCode = string.IsNullOrWhiteSpace(model.SwiftCode) ? null : model.SwiftCode.Trim().ToUpperInvariant();

            if (string.IsNullOrWhiteSpace(model.Code))
                ModelState.AddModelError("Code", IsArabicUi ? "كود البنك مطلوب." : "Bank code is required.");
            else if (model.Code.Length > 20)
                ModelState.AddModelError("Code", IsArabicUi ? "كود البنك يجب ألا يتجاوز 20 حرفاً." : "Bank code must not exceed 20 characters.");
            else if (await _context.Banks.AnyAsync(b => b.Code == model.Code && b.Id != model.Id))
                ModelState.AddModelError("Code", IsArabicUi ? "كود البنك موجود بالفعل." : "Bank code already exists.");

            if (string.IsNullOrWhiteSpace(model.NameAr))
                ModelState.AddModelError("NameAr", IsArabicUi ? "اسم البنك بالعربي مطلوب." : "Arabic bank name is required.");
            else if (model.NameAr.Length > 150)
                ModelState.AddModelError("NameAr", IsArabicUi ? "اسم البنك بالعربي يجب ألا يتجاوز 150 حرفاً." : "Arabic bank name must not exceed 150 characters.");

            if (model.NameEn.Length > 150)
                ModelState.AddModelError("NameEn", IsArabicUi ? "اسم البنك بالإنجليزي يجب ألا يتجاوز 150 حرفاً." : "English bank name must not exceed 150 characters.");

            if (model.SwiftCode != null && model.SwiftCode.Length > 20)
                ModelState.AddModelError("SwiftCode", IsArabicUi ? "كود SWIFT يجب ألا يتجاوز 20 حرفاً." : "SWIFT code must not exceed 20 characters.");

            if (ModelState.IsValid)
            {
                var oldValues = new
                {
                    entity.Id,
                    entity.Code,
                    entity.NameAr,
                    entity.NameEn,
                    entity.SwiftCode,
                    entity.IsActive
                };

                entity.Code = model.Code;
                entity.NameAr = model.NameAr;
                entity.NameEn = model.NameEn;
                entity.SwiftCode = model.SwiftCode;
                entity.IsActive = model.IsActive;
                entity.UpdatedAt = DateTime.UtcNow;

                await _context.SaveChangesAsync();

                var newValues = new
                {
                    entity.Id,
                    entity.Code,
                    entity.NameAr,
                    entity.NameEn,
                    entity.SwiftCode,
                    entity.IsActive
                };

                await _audit.LogUpdateAsync(SC_Code, SC_Name, SC_Module,
                    entityName: EntityName,
                    entityId: entity.Id.ToString(),
                    oldValues: oldValues,
                    newValues: newValues);

                var okMsg = IsArabicUi ? "تم تحديث بيانات البنك بنجاح." : "Bank updated successfully.";
                if (Request.IsAjaxRequest())
                    return this.JsonSuccess(okMsg);

                TempData["SuccessMessage"] = okMsg;
                return RedirectToAction(nameof(Index));
            }

            if (Request.IsAjaxRequest())
                return this.JsonValidationFailure(ModelState, IsArabicUi ? "يرجى تصحيح أخطاء الإدخال الموضحة أدناه." : "Please fix the validation errors below.");

            TempData["ErrorMessage"] = string.Join(" | ", ModelState.Values.SelectMany(v => v.Errors).Select(e => e.ErrorMessage));
            return RedirectToAction(nameof(Index));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission("MasterData.Banks.Edit")]
        public async Task<IActionResult> ToggleStatus(int id)
        {
            var entity = await _context.Banks.FindAsync(id);
            if (entity == null) return NotFound();

            var oldValues = new { entity.Id, entity.Code, entity.IsActive };

            entity.IsActive = !entity.IsActive;
            entity.UpdatedAt = DateTime.UtcNow;
            await _context.SaveChangesAsync();

            await _audit.LogUpdateAsync(SC_Code, SC_Name, SC_Module,
                entityName: EntityName,
                entityId: id.ToString(),
                oldValues: oldValues,
                newValues: new { entity.Id, entity.Code, entity.IsActive });

            TempData["SuccessMessage"] = IsArabicUi
                ? (entity.IsActive ? "تم تفعيل البنك بنجاح." : "تم إيقاف تفعيل البنك بنجاح.")
                : $"Bank status changed to {(entity.IsActive ? "Active" : "Inactive")}.";
            return RedirectToAction(nameof(Index));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission("MasterData.Banks.Delete")]
        public async Task<IActionResult> Delete(int id)
        {
            var entity = await _context.Banks.FindAsync(id);
            if (entity == null) return NotFound();

            bool isReferenced =
                await _context.Cheques.AnyAsync(c => c.BankId == id || c.DepositBankId == id) ||
                await _context.ChequeDeposits.AnyAsync(d => d.BankId == id) ||
                await _context.ChequeReturns.AnyAsync(r => r.BankId == id) ||
                await _context.OutgoingCheques.AnyAsync(o => o.BankId == id) ||
                await _context.VoucherLines.AnyAsync(v => v.BankId == id);

            if (isReferenced)
            {
                TempData["ErrorMessage"] = IsArabicUi
                    ? "لا يمكن حذف البنك لارتباطه بشيكات أو سندات مسجلة. يمكنك إيقاف تفعيله بدلاً من ذلك."
                    : "Cannot delete this bank because it is referenced by existing cheques or vouchers. You can deactivate it instead.";
                return RedirectToAction(nameof(Index));
            }

            var oldValues = new { entity.Id, entity.Code, entity.NameAr, entity.NameEn, entity.SwiftCode, entity.IsActive };

            _context.Banks.Remove(entity);
            await _context.SaveChangesAsync();

            await _audit.LogDeleteAsync(SC_Code, SC_Name, SC_Module,
                entityName: EntityName,
                entityId: id.ToString(),
                oldValues: oldValues);

            TempData["SuccessMessage"] = IsArabicUi ? "تم حذف البنك بنجاح." : "Bank deleted successfully.";
            return RedirectToAction(nameof(Index));
        }
    }
}
