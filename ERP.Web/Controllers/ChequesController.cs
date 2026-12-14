using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using ERP.Application.DTOs;
using ERP.Application.Interfaces;
using ERP.Domain.Enums;
using ERP.Infrastructure.Data;
using ERP.Web.Authorization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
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
        private readonly IWebHostEnvironment _env;

        public ChequesController(
            IChequeService chequeService,
            ErpDbContext context,
            ICurrentUserContext currentUser,
            IWebHostEnvironment env)
        {
            _chequeService = chequeService;
            _context = context;
            _currentUser = currentUser;
            _env = env;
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
        [ValidateAntiForgeryToken]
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
                        c.IncomingChequeReceiptId,
                        c.ReceiptNumber,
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
        [HasPermission("Cash.Cheque.Receive")]
        public async Task<IActionResult> Receive()
        {
            ViewBag.Banks = await _context.Banks.Where(b => b.IsActive).OrderBy(b => b.Code).AsNoTracking().ToListAsync();
            var currencies = await _context.Currencies.Where(c => c.IsActive).OrderByDescending(c => c.IsBaseCurrency).ThenBy(c => c.Code).AsNoTracking().ToListAsync();
            ViewBag.Currencies = currencies;
            ViewBag.BaseCurrencyId = currencies.FirstOrDefault(c => c.IsBaseCurrency)?.Id ?? 1;
            ViewBag.CurrentBranchName = _currentUser.BranchName;

            var receivedSetting = await _context.SystemSettings.AsNoTracking()
                .FirstOrDefaultAsync(s => s.SettingKey == "Cheques.ReceivedAccountCode");
            string defaultCode = !string.IsNullOrWhiteSpace(receivedSetting?.SettingValue) ? receivedSetting.SettingValue : "11010301";
            var defaultAcc = await _context.GLAccounts.IgnoreQueryFilters().AsNoTracking()
                .FirstOrDefaultAsync(a => a.Code == defaultCode && a.IsActive && !a.IsGroup)
                ?? await _context.GLAccounts.IgnoreQueryFilters().AsNoTracking()
                    .Where(a => a.IsActive && !a.IsGroup && (a.Code == "12050301" || a.Code == "12050101001"))
                    .OrderByDescending(a => a.Code == "12050301")
                    .FirstOrDefaultAsync();

            ViewBag.DefaultReceivedAccountId = defaultAcc?.Id ?? 0;
            ViewBag.DefaultReceivedAccountText = defaultAcc != null ? $"{defaultAcc.Code} - {defaultAcc.NameAr}" : "";
            return View();
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission("Cash.Cheque.Receive")]
        public async Task<IActionResult> Receive([FromBody] CreateIncomingChequeReceiptDto dto)
        {
            if (dto == null)
                return Json(new { success = false, message = "بيانات استلام الشيكات غير صالحة." });

            var result = await _chequeService.ReceiveIncomingChequesAsync(dto);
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
        [HasPermission("Cash.Cheque.View")]
        public async Task<IActionResult> ReceiptDetails(int id)
        {
            var dto = await _chequeService.GetIncomingReceiptDetailsAsync(id);
            if (dto == null)
            {
                TempData["ErrorMessage"] = "حركة استلام الشيكات غير موجودة أو غير مصرح لك بالوصول إليها.";
                return RedirectToAction(nameof(Index));
            }
            return View(dto);
        }

        [HttpGet]
        [HasPermission("Cash.Cheque.Print")]
        public async Task<IActionResult> PrintReceipt(int id)
        {
            var dto = await _chequeService.GetIncomingReceiptDetailsAsync(id);
            if (dto == null)
            {
                TempData["ErrorMessage"] = "حركة استلام الشيكات غير موجودة أو غير مصرح لك بالوصول إليها.";
                return RedirectToAction(nameof(Index));
            }
            return View(dto);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission("Cash.Cheque.Receive,Cash.Cheque.Deposit,Cash.Cheque.Return")]
        public async Task<IActionResult> UploadAttachment(IFormFile? file)
        {
            if (file == null || file.Length == 0)
                return Json(new { success = false, message = "يرجى اختيار ملف." });

            if (file.Length > 10 * 1024 * 1024)
                return Json(new { success = false, message = "حجم الملف يتجاوز الحد المسموح (10 ميجابايت)." });

            var allowedExt = new[] { ".jpg", ".jpeg", ".png", ".pdf", ".webp" };
            var ext = Path.GetExtension(file.FileName)?.ToLowerInvariant() ?? "";
            if (!allowedExt.Contains(ext))
                return Json(new { success = false, message = "صيغة الملف غير مدعومة (المسموح: JPG, PNG, PDF, WEBP)." });

            var folder = Path.Combine(_env.WebRootPath, "uploads", "cheques");
            Directory.CreateDirectory(folder);
            var fileName = $"{Guid.NewGuid():N}{ext}";
            var fullPath = Path.Combine(folder, fileName);
            await using (var stream = new FileStream(fullPath, FileMode.Create))
            {
                await file.CopyToAsync(stream);
            }

            return Json(new { success = true, path = $"/uploads/cheques/{fileName}" });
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

            var chequeInfo = await _context.Cheques
                .AsNoTracking()
                .Where(c => c.Id == dto.ChequeId)
                .Select(c => new { c.BranchId, c.RemainingAmountForeign })
                .FirstOrDefaultAsync();
            if (chequeInfo == null || (_currentUser.BranchId > 0 && chequeInfo.BranchId != _currentUser.BranchId))
                return Json(new { success = false, message = "الشيك غير موجود أو غير مصرح لك بالوصول إليه." });

            bool isPartial = dto.AmountForeign < chequeInfo.RemainingAmountForeign;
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
        [HasPermission("Cash.Cheque.Collect,Cash.Cheque.PartialCollect")]
        public async Task<IActionResult> BatchCollect()
        {
            var cheques = await _chequeService.GetCollectibleChequesAsync();
            await PopulateFilterLookupsAsync();
            return View(cheques);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission("Cash.Cheque.Collect,Cash.Cheque.PartialCollect")]
        public async Task<IActionResult> LoadCollectibleCheques([FromBody] ChequeListFilterDto? filter)
        {
            var cheques = await _chequeService.GetCollectibleChequesAsync(filter);
            return Json(new { success = true, data = cheques });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission("Cash.Cheque.Collect,Cash.Cheque.PartialCollect")]
        public async Task<IActionResult> BatchCollect([FromBody] BatchCollectChequesDto dto)
        {
            if (dto == null || dto.Items == null || !dto.Items.Any())
                return Json(new { success = false, message = "يرجى اختيار شيك واحد على الأقل للتحصيل." });

            bool canPartial = _currentUser.HasPermission("Cash.Cheque.PartialCollect");
            bool canFull = _currentUser.HasPermission("Cash.Cheque.Collect");

            if (!canPartial)
            {
                var ids = dto.Items.Select(i => i.ChequeId).Distinct().ToList();
                var remainingMap = await _context.Cheques
                    .AsNoTracking()
                    .Where(c => ids.Contains(c.Id))
                    .ToDictionaryAsync(c => c.Id, c => c.RemainingAmountForeign);

                foreach (var item in dto.Items)
                {
                    if (remainingMap.TryGetValue(item.ChequeId, out var rem) && item.AmountForeign < rem)
                        return Json(new { success = false, message = "غير مصرح لك بتحصيل جزء من قيمة الشيك (التحصيل الجزئي)." });
                }
            }

            if (!canFull && !canPartial)
                return Json(new { success = false, message = "غير مصرح لك بتحصيل الشيكات." });

            var result = await _chequeService.BatchCollectChequesAsync(dto);
            return Json(new
            {
                success = result.Success,
                message = result.Message,
                collectedCount = result.CollectedCount,
                totalCollectedForeign = result.TotalCollectedForeign,
                collectionNumbers = result.CollectionNumbers,
                journalEntryIds = result.JournalEntryIds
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

        [HttpGet]
        [HasPermission("Cash.Cheque.Receive")]
        public async Task<IActionResult> Edit(int id)
        {
            var model = await _chequeService.GetChequeDetailsAsync(id);
            if (model == null) return NotFound();

            if (model.Status != ChequeStatus.Received && model.Status != ChequeStatus.InPortfolio)
            {
                TempData["ErrorMessage"] = $"لا يمكن تعديل الشيك في حالته الحالية ({model.StatusText}).";
                return RedirectToAction(nameof(Details), new { id });
            }

            await PopulateFilterLookupsAsync();
            return View(model);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission("Cash.Cheque.Receive")]
        public async Task<IActionResult> Edit([FromBody] EditChequeDto dto)
        {
            if (dto == null)
                return Json(new { success = false, message = "بيانات التعديل غير صالحة." });

            var result = await _chequeService.EditChequeAsync(dto);
            return Json(new { success = result.Success, message = result.Message, operationId = result.OperationId });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission("Cash.Cheque.Cancel")]
        public async Task<IActionResult> Cancel(int id, string reason)
        {
            var result = await _chequeService.CancelChequeAsync(id, reason);
            return Json(new { success = result.Success, message = result.Message });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission("Cash.Cheque.Cancel")]
        public async Task<IActionResult> CancelReceipt(int id, string reason)
        {
            var result = await _chequeService.CancelIncomingReceiptAsync(id, reason);
            return Json(new { success = result.Success, message = result.Message, journalEntryHeaderId = result.JournalEntryHeaderId });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission("Cash.Cheque.Cancel")]
        public async Task<IActionResult> Delete(int id)
        {
            var result = await _chequeService.DeleteChequeAsync(id);
            return Json(new { success = result.Success, message = result.Message });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission("Cash.Cheque.Cancel")]
        public async Task<IActionResult> DeleteReceipt(int id)
        {
            var result = await _chequeService.DeleteIncomingReceiptAsync(id);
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
