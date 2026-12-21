using System;
using System.Linq;
using System.Threading.Tasks;
using ERP.Application.DTOs.FixedAssets;
using ERP.Application.Interfaces;
using ERP.Domain.Enums;
using ERP.Infrastructure.Data;
using ERP.Web.Authorization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;

namespace ERP.Web.Controllers
{
    [Authorize]
    public class AssetDepreciationController : Controller
    {
        private readonly IAssetDepreciationService _depreciationService;
        private readonly ErpDbContext _context;
        private readonly ICurrentUserContext _currentUser;

        public AssetDepreciationController(
            IAssetDepreciationService depreciationService,
            ErpDbContext context,
            ICurrentUserContext currentUser)
        {
            _depreciationService = depreciationService;
            _context = context;
            _currentUser = currentUser;
        }

        [HasPermission("FixedAssets.Depreciation.View")]
        public async Task<IActionResult> Index(int? branchId, int? fiscalYearId)
        {
            int companyId = _currentUser.CompanyId > 0 ? _currentUser.CompanyId : 1;
            if (!_currentUser.HasAllBranches)
            {
                if (!branchId.HasValue || branchId <= 0 || !_currentUser.CanAccessBranch(branchId.Value))
                    branchId = _currentUser.BranchId;
            }

            var runs = await _depreciationService.GetDepreciationRunsAsync(companyId, branchId, fiscalYearId, _currentUser.UserId ?? "SYSTEM");

            await PopulateFilterDropDownsAsync();
            ViewBag.SelectedBranchId = branchId;
            ViewBag.SelectedFiscalYearId = fiscalYearId;

            return View(runs);
        }

        [HasPermission("FixedAssets.Depreciation.Run")]
        public async Task<IActionResult> Create()
        {
            await PopulateFormDropDownsAsync();
            var model = new ExecuteDepreciationRunDto
            {
                RunDate = DateTime.Today,
                BranchId = _currentUser.HasAllBranches ? null : _currentUser.BranchId,
                CompanyId = _currentUser.CompanyId > 0 ? _currentUser.CompanyId : 1,
                AutoPost = true
            };
            return View(model);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission("FixedAssets.Depreciation.Run,FixedAssets.Depreciation.View")]
        public async Task<IActionResult> Preview([FromBody] RunDepreciationFilterDto filter)
        {
            if (filter == null) return Json(new { success = false, message = "بيانات غير صالحة." });

            filter.CompanyId = _currentUser.CompanyId > 0 ? _currentUser.CompanyId : 1;
            if (!_currentUser.HasAllBranches)
            {
                if (!filter.BranchId.HasValue || filter.BranchId <= 0 || !_currentUser.CanAccessBranch(filter.BranchId.Value))
                    filter.BranchId = _currentUser.BranchId;

                if (filter.SpecificAssetId.HasValue && filter.SpecificAssetId > 0)
                {
                    var assetBranch = await _context.FixedAssets.IgnoreQueryFilters()
                        .Where(a => a.Id == filter.SpecificAssetId.Value)
                        .Select(a => (int?)a.BranchId)
                        .FirstOrDefaultAsync();
                    if (!assetBranch.HasValue || !_currentUser.CanAccessBranch(assetBranch.Value))
                        return Json(new { success = false, message = "غير مصرح لك بالوصول لهذا الأصل." });
                }
            }

            var result = await _depreciationService.PreviewDepreciationRunAsync(filter, _currentUser.UserId ?? "SYSTEM");
            return Json(result);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission("FixedAssets.Depreciation.Run")]
        public async Task<IActionResult> Create(ExecuteDepreciationRunDto dto)
        {
            dto.CompanyId = _currentUser.CompanyId > 0 ? _currentUser.CompanyId : 1;
            if (!_currentUser.HasAllBranches)
            {
                if (!dto.BranchId.HasValue || dto.BranchId <= 0 || !_currentUser.CanAccessBranch(dto.BranchId.Value))
                    dto.BranchId = _currentUser.BranchId;

                if (dto.SpecificAssetId.HasValue && dto.SpecificAssetId > 0)
                {
                    var assetBranch = await _context.FixedAssets.IgnoreQueryFilters()
                        .Where(a => a.Id == dto.SpecificAssetId.Value)
                        .Select(a => (int?)a.BranchId)
                        .FirstOrDefaultAsync();
                    if (!assetBranch.HasValue || !_currentUser.CanAccessBranch(assetBranch.Value))
                        return Forbid();
                }
            }

            var res = await _depreciationService.ExecuteDepreciationRunAsync(dto, _currentUser.UserId ?? "SYSTEM");

            if (!res.Success)
            {
                TempData["ErrorMessage"] = res.Message;
                await PopulateFormDropDownsAsync();
                return View(dto);
            }

            TempData["SuccessMessage"] = res.Message;
            return RedirectToAction(nameof(Details), new { id = res.RunId });
        }

        [HasPermission("FixedAssets.Depreciation.View")]
        public async Task<IActionResult> Details(int id)
        {
            if (!await CanAccessRunAsync(id)) return Forbid();
            var run = await _depreciationService.GetDepreciationRunByIdAsync(id, _currentUser.UserId ?? "SYSTEM");
            if (run == null) return NotFound();

            return View(run);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission("FixedAssets.Depreciation.Approve")]
        public async Task<IActionResult> Approve(int id)
        {
            if (!await CanAccessRunAsync(id)) return Forbid();
            var res = await _depreciationService.ApproveDepreciationRunAsync(id, _currentUser.UserId ?? "SYSTEM");
            if (!res.Success) TempData["ErrorMessage"] = res.Message;
            else TempData["SuccessMessage"] = res.Message;

            return RedirectToAction(nameof(Details), new { id });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission("FixedAssets.Depreciation.Reverse")]
        public async Task<IActionResult> Reverse(int id, DateTime? reversalDate)
        {
            if (!await CanAccessRunAsync(id)) return Forbid();
            var date = reversalDate ?? DateTime.Today;
            var res = await _depreciationService.ReverseDepreciationRunAsync(id, date, _currentUser.UserId ?? "SYSTEM");
            if (!res.Success) TempData["ErrorMessage"] = res.Message;
            else TempData["SuccessMessage"] = res.Message;

            return RedirectToAction(nameof(Details), new { id });
        }

        [HasPermission("FixedAssets.Depreciation.View")]
        public async Task<IActionResult> Print(int id)
        {
            if (!await CanAccessRunAsync(id)) return Forbid();
            var run = await _depreciationService.GetDepreciationRunByIdAsync(id, _currentUser.UserId ?? "SYSTEM");
            if (run == null) return NotFound();

            var company = await _context.Companies.FirstOrDefaultAsync(c => c.Id == (_currentUser.CompanyId > 0 ? _currentUser.CompanyId : 1));
            ViewBag.Company = company;

            return View(run);
        }

        private async Task<bool> CanAccessRunAsync(int runId)
        {
            var run = await _context.AssetDepreciationRuns.AsNoTracking()
                .Where(r => r.Id == runId)
                .Select(r => new { r.CompanyId, r.BranchId })
                .FirstOrDefaultAsync();
            if (run == null) return true; // Let action return NotFound()
            if (!_currentUser.HasAllBranches)
            {
                if (_currentUser.CompanyId > 0 && run.CompanyId != _currentUser.CompanyId)
                    return false;
                if (!run.BranchId.HasValue || !_currentUser.CanAccessBranch(run.BranchId.Value))
                    return false;
            }
            return true;
        }

        private async Task PopulateFilterDropDownsAsync()
        {
            var branchesQuery = _context.Branches.IgnoreQueryFilters().AsNoTracking().Where(b => b.IsActive);
            if (!_currentUser.HasAllBranches && _currentUser.BranchId > 0)
                branchesQuery = branchesQuery.Where(b => b.Id == _currentUser.BranchId);
            var branches = await branchesQuery.OrderBy(b => b.Code).ToListAsync();
            ViewBag.Branches = new SelectList(branches, "Id", "LocalizedName");

            var fiscalYears = await _context.FiscalYears.IgnoreQueryFilters().AsNoTracking().OrderByDescending(y => y.Year).ToListAsync();
            ViewBag.FiscalYears = new SelectList(fiscalYears, "Id", "LocalizedName");
        }

        private async Task PopulateFormDropDownsAsync()
        {
            await PopulateFilterDropDownsAsync();

            var categories = await _context.AssetCategories.IgnoreQueryFilters().AsNoTracking().Where(c => c.IsActive).OrderBy(c => c.Code).ToListAsync();
            ViewBag.Categories = new SelectList(categories, "Id", "LocalizedName");

            var assetsQuery = _context.FixedAssets.IgnoreQueryFilters().AsNoTracking()
                .Where(a => a.Status == AssetStatus.InService && !a.IsFullyDepreciated);
            if (!_currentUser.HasAllBranches && _currentUser.BranchId > 0)
                assetsQuery = assetsQuery.Where(a => a.BranchId == _currentUser.BranchId);

            var assets = await assetsQuery
                .OrderBy(a => a.AssetCode)
                .Select(a => new { a.Id, Display = $"{a.AssetCode} - {a.NameAr}" })
                .ToListAsync();
            ViewBag.Assets = new SelectList(assets, "Id", "Display");
        }
    }
}
