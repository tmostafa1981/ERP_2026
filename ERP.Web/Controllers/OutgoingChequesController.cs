using System;
using System.Linq;
using System.Threading.Tasks;
using ERP.Application.DTOs;
using ERP.Application.Interfaces;
using ERP.Domain.Enums;
using ERP.Infrastructure.Data;
using ERP.Web.Authorization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace ERP.Web.Controllers
{
    [Authorize]
    public class OutgoingChequesController : Controller
    {
        private readonly IOutgoingChequeService _service;
        private readonly ErpDbContext _context;
        private readonly ICurrentUserContext _currentUser;

        public OutgoingChequesController(
            IOutgoingChequeService service,
            ErpDbContext context,
            ICurrentUserContext currentUser)
        {
            _service = service;
            _context = context;
            _currentUser = currentUser;
        }

        [HttpGet]
        [HasPermission("Cash.OutgoingCheque.View")]
        public async Task<IActionResult> Index()
        {
            await PopulateBankAccountsAsync();
            return View();
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission("Cash.OutgoingCheque.View")]
        public async Task<IActionResult> LoadTableData()
        {
            try
            {
                var form = Request.Form;
                var filter = new OutgoingChequeFilterDto
                {
                    Start = int.TryParse(form["start"].FirstOrDefault(), out var s) ? s : 0,
                    Length = int.TryParse(form["length"].FirstOrDefault(), out var l) ? l : 25,
                    Search = form["search[value]"].FirstOrDefault()?.Trim(),
                    ChequeNumber = form["chequeNumber"].FirstOrDefault()?.Trim(),
                    VendorId = int.TryParse(form["vendorId"].FirstOrDefault(), out var vid) && vid > 0 ? vid : null,
                    BankAccountId = int.TryParse(form["bankAccountId"].FirstOrDefault(), out var bid) && bid > 0 ? bid : null,
                    Status = int.TryParse(form["status"].FirstOrDefault(), out var st) && st > 0 ? (OutgoingChequeStatus)st : null,
                    DueDateFrom = DateTime.TryParse(form["dueDateFrom"].FirstOrDefault(), out var ddf) ? ddf : null,
                    DueDateTo = DateTime.TryParse(form["dueDateTo"].FirstOrDefault(), out var ddt) ? ddt : null
                };

                int draw = int.TryParse(form["draw"].FirstOrDefault(), out var d) ? d : 1;
                var result = await _service.GetPagedAsync(filter);

                return Json(new
                {
                    draw,
                    recordsTotal = result.TotalRecords,
                    recordsFiltered = result.FilteredRecords,
                    data = result.Data.Select(c => new
                    {
                        c.Id,
                        c.OutgoingChequeIssueId,
                        c.IssueNumber,
                        IssueDate = c.IssueDate.ToString("yyyy-MM-dd"),
                        c.ChequeNumber,
                        VendorDisplay = $"{c.VendorCode} - {c.VendorName}",
                        c.BankAccountName,
                        c.PayeeName,
                        DueDate = c.DueDate.ToString("yyyy-MM-dd"),
                        c.CurrencyCode,
                        c.AmountForeign,
                        Status = (int)c.Status,
                        c.StatusText,
                        ClearedAt = c.ClearedAt?.ToString("yyyy-MM-dd") ?? "-",
                        c.ClearanceReference,
                        c.ReturnReason
                    })
                });
            }
            catch (Exception ex)
            {
                return Json(new { draw = 1, recordsTotal = 0, recordsFiltered = 0, error = ex.Message });
            }
        }

        [HttpGet]
        [HasPermission("Cash.OutgoingCheque.Issue")]
        public async Task<IActionResult> Issue()
        {
            await PopulateBankAccountsAsync();
            var currencies = await _context.Currencies.Where(c => c.IsActive)
                .OrderByDescending(c => c.IsBaseCurrency).ThenBy(c => c.Code).AsNoTracking().ToListAsync();
            ViewBag.Currencies = currencies;
            ViewBag.BaseCurrencyId = currencies.FirstOrDefault(c => c.IsBaseCurrency)?.Id ?? 1;
            ViewBag.CurrentBranchName = _currentUser.BranchName;
            return View();
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission("Cash.OutgoingCheque.Issue")]
        public async Task<IActionResult> Issue([FromBody] CreateOutgoingChequeIssueDto dto)
        {
            if (dto == null)
                return Json(new { success = false, message = "بيانات إصدار الشيكات غير صالحة." });

            var result = await _service.IssueChequesAsync(dto);
            return Json(new
            {
                success = result.Success,
                message = result.Message,
                operationId = result.OperationId,
                operationNumber = result.OperationNumber,
                journalEntryHeaderId = result.JournalEntryHeaderId
            });
        }

        [HttpGet]
        [HasPermission("Cash.OutgoingCheque.View")]
        public async Task<IActionResult> IssueDetails(int id)
        {
            var dto = await _service.GetIssueDetailsAsync(id);
            if (dto == null)
            {
                TempData["ErrorMessage"] = "حركة إصدار الشيكات غير موجودة أو غير مصرح لك بالوصول إليها.";
                return RedirectToAction(nameof(Index));
            }
            return View(dto);
        }

        [HttpGet]
        [HasPermission("Cash.OutgoingCheque.Print")]
        public async Task<IActionResult> PrintIssue(int id)
        {
            var dto = await _service.GetIssueDetailsAsync(id);
            if (dto == null)
            {
                TempData["ErrorMessage"] = "حركة إصدار الشيكات غير موجودة أو غير مصرح لك بالوصول إليها.";
                return RedirectToAction(nameof(Index));
            }
            return View(dto);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission("Cash.OutgoingCheque.Clear")]
        public async Task<IActionResult> Clear([FromBody] ClearOutgoingChequeDto dto)
        {
            if (dto == null)
                return Json(new { success = false, message = "بيانات الصرف غير صالحة." });

            var result = await _service.ClearChequeAsync(dto);
            return Json(new { success = result.Success, message = result.Message, journalEntryHeaderId = result.JournalEntryHeaderId });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission("Cash.OutgoingCheque.Return")]
        public async Task<IActionResult> Return([FromBody] ReturnOutgoingChequeDto dto)
        {
            if (dto == null)
                return Json(new { success = false, message = "بيانات الارتداد غير صالحة." });

            var result = await _service.ReturnChequeAsync(dto);
            return Json(new { success = result.Success, message = result.Message, journalEntryHeaderId = result.JournalEntryHeaderId });
        }

        [HttpGet]
        [HasPermission("Cash.OutgoingCheque.Issue")]
        public async Task<IActionResult> Edit(int id)
        {
            var model = await _service.GetChequeForEditAsync(id);
            if (model == null) return NotFound();

            if (model.Status != OutgoingChequeStatus.Issued)
            {
                TempData["ErrorMessage"] = $"لا يمكن تعديل شيك حالته الحالية ({model.StatusText}).";
                return RedirectToAction(nameof(IssueDetails), new { id = model.OutgoingChequeIssueId });
            }

            await PopulateBankAccountsAsync();
            ViewBag.Banks = await _context.Banks.Where(b => b.IsActive).OrderBy(b => b.Code).AsNoTracking().ToListAsync();
            return View(model);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission("Cash.OutgoingCheque.Issue")]
        public async Task<IActionResult> Edit([FromBody] EditOutgoingChequeDto dto)
        {
            if (dto == null)
                return Json(new { success = false, message = "بيانات التعديل غير صالحة." });

            var result = await _service.EditChequeAsync(dto);
            return Json(new { success = result.Success, message = result.Message, operationId = result.OperationId });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission("Cash.OutgoingCheque.Cancel")]
        public async Task<IActionResult> Cancel(int id, string reason)
        {
            var result = await _service.CancelChequeAsync(id, reason);
            return Json(new { success = result.Success, message = result.Message, journalEntryHeaderId = result.JournalEntryHeaderId });
        }

        private async Task PopulateBankAccountsAsync()
        {
            int branchId = _currentUser.BranchId;
            var bankAccounts = await _context.GLAccounts
                .AsNoTracking()
                .Where(a => a.IsActive && !a.IsGroup && a.SubLedgerType == SubLedgerType.Bank)
                .Where(a => a.BranchId == null || branchId <= 0 || a.BranchId == branchId)
                .Where(a => !a.Code.StartsWith("110103") && !a.Code.StartsWith("110101") && !a.Code.StartsWith("120102"))
                .OrderBy(a => a.Code)
                .ToListAsync();

            ViewBag.BankAccounts = bankAccounts;
        }
    }
}
