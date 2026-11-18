using System.Linq;
using System.Threading.Tasks;
using ERP.Application.DTOs.SystemSettings;
using ERP.Application.Interfaces;
using ERP.Infrastructure.Data;
using ERP.Web.Authorization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;

namespace ERP.Web.Controllers
{
    [Authorize]
    public class SystemSettingsController : Controller
    {
        private readonly ISystemFormatService _formatService;
        private readonly ICurrentUserContext _currentUser;
        private readonly ErpDbContext _context;

        public SystemSettingsController(
            ISystemFormatService formatService,
            ICurrentUserContext currentUser,
            ErpDbContext context)
        {
            _formatService = formatService;
            _currentUser = currentUser;
            _context = context;
        }

        [HttpGet]
        [HasPermission("SystemSettings.Format.View")]
        public async Task<IActionResult> FormatSettings(int? companyId = null)
        {
            var companies = await _context.Companies.AsNoTracking()
                .Where(c => c.IsActive)
                .OrderBy(c => c.Code)
                .ToListAsync();

            ViewBag.Companies = new SelectList(companies, "Id", "LocalizedName", companyId);
            var settings = await _formatService.GetSettingsAsync(companyId);
            return View(settings);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission("SystemSettings.Format.Edit")]
        public async Task<IActionResult> SaveFormatSettings([FromBody] SystemFormatSettingsDto dto)
        {
            if (dto == null)
                return Json(new { success = false, message = "لم يتم استلام بيانات الإعدادات." });

            var res = await _formatService.SaveSettingsAsync(dto, _currentUser.UserId ?? "admin");
            return Json(new { success = res.Success, message = res.Message });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission("SystemSettings.Format.Reset")]
        public async Task<IActionResult> ResetFormatSettings(int? companyId = null)
        {
            var res = await _formatService.ResetToDefaultsAsync(companyId, _currentUser.UserId ?? "admin");
            return Json(new { success = res.Success, message = res.Message });
        }
    }
}
