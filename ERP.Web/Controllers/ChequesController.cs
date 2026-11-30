using System;
using System.Collections.Generic;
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
    public class ChequesController : Controller
    {
        private readonly IChequeService _chequeService;
        private readonly ErpDbContext _context;
        private readonly ICurrentUserContext _currentUser;

        public ChequesController(
            IChequeService chequeService,
            ErpDbContext context,
            ICurrentUserContext currentUser)
        {
            _chequeService = chequeService;
            _context = context;
            _currentUser = currentUser;
        }

        [HttpGet]
        [HasPermission("Cash.Cheque.View")]
        public async Task<IActionResult> Index(ChequeStatus? status = null)
        {
            await PopulateFilterLookupsAsync();
            ViewBag.InitialStatus = status.HasValue ? ((int)status.Value).ToString() : "";
            return View();
        }

        [HttpPost]
        [HasPermission("Cash.Cheque.View")]
        public async Task<IActionResult> LoadTableData()
        {
            try
            {
                var form = Request.Form;
                var filter = new ChequeListFilterDto
                {
                    Start = int.TryParse(form["start"].FirstOrDefault(), out var s) ? s : 0,
                    Length = int.TryParse(form["length"].FirstOrDefault(), out var l) ? l : 25,
                    Search = form["search[value]"].FirstOrDefault()?.Trim(),
                    ChequeNumber = form["chequeNumber"].FirstOrDefault()?.Trim(),
                    CustomerSearch = form["customerSearch"].FirstOrDefault()?.Trim(),
                    VoucherNumber = form["voucherNumber"].FirstOrDefault()?.Trim(),
                    BankId = int.TryParse(form["bankId"].FirstOrDefault(), out var bid) && bid > 0 ? bid : null,
                    DepositBankAccountId = int.TryParse(form["depositBankAccountId"].FirstOrDefault(), out var dbid) && dbid > 0 ? dbid : null,
                    Status = int.TryParse(form["status"].FirstOrDefault(), out var st) && st > 0 ? (ChequeStatus)st : null,
                    ChequeDateFrom = DateTime.TryParse(form["chequeDateFrom"].FirstOrDefault(), out var cdf) ? cdf : null,
                    ChequeDateTo = DateTime.TryParse(form["chequeDateTo"].FirstOrDefault(), out var cdt) ? cdt : null,
                    DueDateFrom = DateTime.TryParse(form["dueDateFrom"].FirstOrDefault(), out var ddf) ? ddf : null,
                    DueDateTo = DateTime.TryParse(form["dueDateTo"].FirstOrDefault(), out var ddt) ? ddt : null
                };

                int draw = int.TryParse(form["draw"].FirstOrDefault(), out var d) ? d : 1;
                var result = await _chequeService.GetPagedChequesAsync(filter);

                return Json(new
                {
                    draw,
                    recordsTotal = result.TotalRecords,
                    recordsFiltered = result.FilteredRecords,
                    data = result.Data.Select(c => new
                    {
                        c.Id,
                        c.ChequeNumber,
                        CustomerDisplay = !string.IsNullOrWhiteSpace(c.CustomerCode) ? $"{c.CustomerCode} - {c.CustomerName}" : (c.DrawerName ?? "-"),
                        BankName = c.BankName ?? "-",
                        ChequeDate = c.ChequeDate?.ToString("yyyy-MM-dd") ?? "-",
                        DueDate = c.DueDate.ToString("yyyy-MM-dd"),
                        c.CurrencyCode,
                        c.OriginalAmountForeign,
                        c.CollectedAmountForeign,
                        c.ReturnedAmountForeign,
                        c.RemainingAmountForeign,
                        Status = (int)c.Status,
                        c.StatusText,
                        c.BranchName,
                        c.VoucherHeaderId,
                        c.VoucherNumber,
                        DepositBankAccountName = c.DepositBankAccountName ?? "-"
                    })
                });
            }
            catch (Exception ex)
            {
                return Json(new { draw = 1, recordsTotal = 0, recordsFiltered = 0, error = ex.Message });
            }
        }

        [HttpGet]
        [HasPermission("Cash.Cheque.View")]
        public async Task<IActionResult> Details(int id)
        {
            var dto = await _chequeService.GetChequeDetailsAsync(id);
            if (dto == null)
            {
                TempData["ErrorMessage"] = "الشيك غير موجود أو غير مصرح لك بالوصول إليه.";
                return RedirectToAction(nameof(Index));
            }

            await PopulateBankAndCashboxLookupsAsync();
            ViewBag.Banks = await _context.Banks.Where(b => b.IsActive).OrderBy(b => b.Code).AsNoTracking().ToListAsync();
            return View(dto);
        }

        [HttpGet]
        [HasPermission("Cash.Cheque.Deposit")]
        public async Task<IActionResult> Deposit()
        {
            var cheques = await _chequeService.GetDepositableChequesAsync();
            await PopulateBankAndCashboxLookupsAsync();
            ViewBag.Banks = await _context.Banks.Where(b => b.IsActive).OrderBy(b => b.Code).AsNoTracking().ToListAsync();
            return View(cheques);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission("Cash.Cheque.Deposit")]
        public async Task<IActionResult> Deposit([FromBody] CreateChequeDepositDto dto)
        {
            if (dto == null)
                return Json(new { success = false, message = "بيانات الإيداع غير صالحة." });

            var result = await _chequeService.DepositChequesAsync(dto);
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
        [HasPermission("Cash.Cheque.Collect,Cash.Cheque.PartialCollect")]
        public async Task<IActionResult> Collect(int? id)
        {
            var cheques = await _chequeService.GetCollectibleChequesAsync();
            await PopulateBankAndCashboxLookupsAsync();
            ViewBag.SelectedChequeId = id ?? 0;
            if (id.HasValue && id.Value > 0)
            {
                ViewBag.SelectedCheque = await _chequeService.GetChequeDetailsAsync(id.Value);
            }
            return View(cheques);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission("Cash.Cheque.Collect,Cash.Cheque.PartialCollect")]
        public async Task<IActionResult> Collect([FromBody] CreateChequeCollectionDto dto)
        {
            if (dto == null)
                return Json(new { success = false, message = "بيانات التحصيل غير صالحة." });

            var cheque = await _chequeService.GetChequeDetailsAsync(dto.ChequeId);
            if (cheque == null)
                return Json(new { success = false, message = "الشيك غير موجود أو غير مصرح لك بالوصول إليه." });

            bool isPartial = dto.AmountForeign < cheque.RemainingAmountForeign;
            if (isPartial && !_currentUser.HasPermission("Cash.Cheque.PartialCollect"))
                return Json(new { success = false, message = "غير مصرح لك بتحصيل جزء من قيمة الشيك (التحصيل الجزئي)." });

            if (!isPartial && !_currentUser.HasPermission("Cash.Cheque.Collect") && !_currentUser.HasPermission("Cash.Cheque.PartialCollect"))
                return Json(new { success = false, message = "غير مصرح لك بتحصيل الشيك." });

            var result = await _chequeService.CollectChequeAsync(dto);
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
        [HasPermission("Cash.Cheque.Return")]
        public async Task<IActionResult> Return(int id)
        {
            var dto = await _chequeService.GetChequeDetailsAsync(id);
            if (dto == null)
            {
                TempData["ErrorMessage"] = "الشيك غير موجود أو غير مصرح لك بالوصول إليه.";
                return RedirectToAction(nameof(Index));
            }
            ViewBag.Banks = await _context.Banks.Where(b => b.IsActive).OrderBy(b => b.Code).AsNoTracking().ToListAsync();
            return View(dto);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission("Cash.Cheque.Return")]
        public async Task<IActionResult> Return([FromBody] CreateChequeReturnDto dto)
        {
            if (dto == null)
                return Json(new { success = false, message = "بيانات المرتجع غير صالحة." });

            var result = await _chequeService.ReturnChequeAsync(dto);
            return Json(new
            {
                success = result.Success,
                message = result.Message,
                operationId = result.OperationId,
                operationNumber = result.OperationNumber,
                journalEntryHeaderId = result.JournalEntryHeaderId
            });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission("Cash.Cheque.Cancel")]
        public async Task<IActionResult> Cancel(int id, string reason)
        {
            var result = await _chequeService.CancelChequeAsync(id, reason);
            return Json(new { success = result.Success, message = result.Message });
        }

        private async Task PopulateFilterLookupsAsync()
        {
            ViewBag.Banks = await _context.Banks.Where(b => b.IsActive).OrderBy(b => b.Code).AsNoTracking().ToListAsync();
            await PopulateBankAndCashboxLookupsAsync();
        }

        private async Task PopulateBankAndCashboxLookupsAsync()
        {
            int branchId = _currentUser.BranchId;
            string userId = _currentUser.UserId;

            var allowedAccountIds = await _context.AccountPermissions
                .AsNoTracking()
                .Where(p => p.UserId == userId && !p.CanPost)
                .Select(p => p.AccountId)
                .ToListAsync();

            var accounts = await _context.GLAccounts
                .AsNoTracking()
                .Where(a => a.IsActive && !a.IsGroup && a.SubLedgerType == SubLedgerType.Bank)
                .Where(a => a.BranchId == null || branchId <= 0 || a.BranchId == branchId)
                .Where(a => !allowedAccountIds.Contains(a.Id))
                .Where(a => !a.Code.StartsWith("110103")) // Exclude portfolio/under-collection accounts
                .OrderBy(a => a.Code)
                .ToListAsync();

            ViewBag.BankAccounts = accounts.Where(a => a.Code.StartsWith("120101") || a.Code.StartsWith("110102") || (!a.Code.StartsWith("120102") && !a.Code.StartsWith("110101"))).ToList();
            ViewBag.CashboxAccounts = accounts.Where(a => a.Code.StartsWith("120102") || a.Code.StartsWith("110101")).ToList();
        }
    }
}
