using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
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
    [HasPermission("Administration.JournalMaintenance.View,Administration.Permissions.Edit")]
    public class JournalMaintenanceController : Controller
    {
        private readonly ErpDbContext _context;
        private readonly IUniversalDocumentService _docService;
        private readonly ICurrentUserContext _currentUser;
        private readonly IAuditService _audit;

        public JournalMaintenanceController(
            ErpDbContext context,
            IUniversalDocumentService docService,
            ICurrentUserContext currentUser,
            IAuditService audit)
        {
            _context = context;
            _docService = docService;
            _currentUser = currentUser;
            _audit = audit;
        }

        [HttpGet]
        public async Task<IActionResult> Index(
            string scope = "Documents",
            int? fiscalYearId = null,
            int? branchId = null,
            TransactionModule? module = null,
            bool onlyIssues = false)
        {
            var fiscalYears = await _context.FiscalYears.AsNoTracking()
                .Where(f => f.IsActive)
                .OrderByDescending(f => f.StartDate)
                .ToListAsync();

            int? selectedFyId = fiscalYearId ?? (_currentUser.FiscalYearId > 0
                ? _currentUser.FiscalYearId
                : fiscalYears.FirstOrDefault(f => !f.IsClosed)?.Id);

            if (branchId.HasValue && branchId.Value > 0 && !_currentUser.HasAllBranches && !_currentUser.CanAccessBranch(branchId.Value))
                return Forbid();

            int? effectiveBranchId = !_currentUser.HasAllBranches && _currentUser.BranchId > 0
                ? _currentUser.BranchId
                : branchId;

            var branchesQuery = _context.Branches.AsNoTracking().Where(b => b.IsActive);
            if (!_currentUser.HasAllBranches && _currentUser.BranchId > 0)
                branchesQuery = branchesQuery.Where(b => b.Id == _currentUser.BranchId);

            var branches = await branchesQuery
                .OrderBy(b => b.Code)
                .ToListAsync();

            ViewBag.FiscalYears = new SelectList(fiscalYears, "Id", "Name", selectedFyId);
            ViewBag.Branches = new SelectList(branches, "Id", "LocalizedName", effectiveBranchId);
            ViewBag.Scope = scope;
            ViewBag.SelectedFiscalYearId = selectedFyId;
            ViewBag.SelectedBranchId = effectiveBranchId;
            ViewBag.SelectedModule = module;
            ViewBag.OnlyIssues = onlyIssues;

            bool isScanned = Request.Query.ContainsKey("submitted");
            ViewBag.IsScanned = isScanned;

            var model = new JournalMaintenanceViewModel
            {
                Scope = scope
            };

            if (!isScanned)
                return View(model);

            if (scope == "Documents")
            {
                var docQuery = _context.DocumentHeaders
                    .IgnoreQueryFilters()
                    .AsNoTracking()
                    .Include(d => d.TransactionType)
                    .Include(d => d.Branch)
                    .Include(d => d.JournalEntryHeader)
                    .Where(d => d.Status == DocumentStatus.Posted &&
                                d.TransactionType != null &&
                                d.TransactionType.AccountingEffect != AccountingEffect.None);

                if (selectedFyId.HasValue && selectedFyId.Value > 0)
                    docQuery = docQuery.Where(d => d.FiscalYearId == selectedFyId.Value);

                if (effectiveBranchId.HasValue && effectiveBranchId.Value > 0)
                    docQuery = docQuery.Where(d => d.BranchId == effectiveBranchId.Value);

                if (module.HasValue)
                    docQuery = docQuery.Where(d => d.TransactionType!.Module == module.Value);

                var docs = await docQuery
                    .OrderByDescending(d => d.DocumentDate)
                    .ThenByDescending(d => d.Id)
                    .Take(500)
                    .ToListAsync();

                foreach (var d in docs)
                {
                    decimal rate = d.ExchangeRate > 0 ? d.ExchangeRate : 1m;
                    decimal expectedLocal = Math.Round(d.TotalAmountNet * rate, 2);
                    bool missingJv = !d.JournalEntryHeaderId.HasValue || d.JournalEntryHeader == null;
                    decimal jvDebit = d.JournalEntryHeader?.TotalDebitLocal ?? 0m;
                    decimal jvCredit = d.JournalEntryHeader?.TotalCreditLocal ?? 0m;
                    bool unbalanced = !missingJv && Math.Abs(jvDebit - jvCredit) > 0.01m;

                    if (onlyIssues && !missingJv && !unbalanced)
                        continue;

                    model.Items.Add(new JournalMaintenanceRowDto
                    {
                        SourceId = d.Id,
                        SourceType = "Document",
                        DocumentNumber = d.DocumentNumber,
                        DocumentDate = d.DocumentDate,
                        TypeName = d.TransactionType?.LocalizedName ?? "",
                        BranchName = d.Branch?.LocalizedName ?? "",
                        ExpectedAmountLocal = expectedLocal,
                        JournalEntryId = d.JournalEntryHeaderId,
                        JournalEntryNumber = d.JournalEntryHeader?.EntryNumber,
                        JournalDebit = jvDebit,
                        JournalCredit = jvCredit,
                        StatusLabel = missingJv ? "بدون قيد" : (unbalanced ? "قيد غير متزن" : "سليم / قابل للتحديث"),
                        HasIssue = missingJv || unbalanced,
                        CanRebuild = true
                    });
                }
            }
            else if (scope == "Vouchers")
            {
                var vQuery = _context.VoucherHeaders
                    .IgnoreQueryFilters()
                    .AsNoTracking()
                    .Include(v => v.Branch)
                    .Include(v => v.JournalEntryHeader)
                    .Where(v => v.Status == VoucherStatus.Posted);

                if (selectedFyId.HasValue && selectedFyId.Value > 0)
                    vQuery = vQuery.Where(v => v.FiscalYearId == selectedFyId.Value);

                if (effectiveBranchId.HasValue && effectiveBranchId.Value > 0)
                    vQuery = vQuery.Where(v => v.BranchId == effectiveBranchId.Value);

                var vouchers = await vQuery
                    .OrderByDescending(v => v.VoucherDate)
                    .ThenByDescending(v => v.Id)
                    .Take(500)
                    .ToListAsync();

                foreach (var v in vouchers)
                {
                    bool missingJv = !v.JournalEntryHeaderId.HasValue || v.JournalEntryHeader == null;
                    decimal jvDebit = v.JournalEntryHeader?.TotalDebitLocal ?? 0m;
                    decimal jvCredit = v.JournalEntryHeader?.TotalCreditLocal ?? 0m;
                    bool unbalanced = !missingJv && Math.Abs(jvDebit - jvCredit) > 0.01m;

                    if (onlyIssues && !missingJv && !unbalanced)
                        continue;

                    model.Items.Add(new JournalMaintenanceRowDto
                    {
                        SourceId = v.Id,
                        SourceType = "Voucher",
                        DocumentNumber = v.VoucherNumber,
                        DocumentDate = v.VoucherDate,
                        TypeName = v.VoucherType.ToString(),
                        BranchName = v.Branch?.LocalizedName ?? "",
                        ExpectedAmountLocal = v.TotalAmountLocal,
                        JournalEntryId = v.JournalEntryHeaderId,
                        JournalEntryNumber = v.JournalEntryHeader?.EntryNumber,
                        JournalDebit = jvDebit,
                        JournalCredit = jvCredit,
                        StatusLabel = missingJv ? "بدون قيد" : (unbalanced ? "قيد غير متزن" : "سليم"),
                        HasIssue = missingJv || unbalanced,
                        CanRebuild = false
                    });
                }
            }
            else if (scope == "Unbalanced")
            {
                var jvQuery = _context.JournalEntryHeaders
                    .IgnoreQueryFilters()
                    .AsNoTracking()
                    .Where(j => j.Status == JournalEntryStatus.Posted);

                if (selectedFyId.HasValue && selectedFyId.Value > 0)
                    jvQuery = jvQuery.Where(j => j.FiscalYearId == selectedFyId.Value);

                if (effectiveBranchId.HasValue && effectiveBranchId.Value > 0)
                    jvQuery = jvQuery.Where(j => j.BranchId == effectiveBranchId.Value);

                // Compute line sums in SQL instead of loading all JournalEntryLines into memory
                var jvs = await jvQuery
                    .Select(j => new
                    {
                        j.Id,
                        j.EntryNumber,
                        j.ReferenceNumber,
                        j.EntryDate,
                        j.SourceDocumentType,
                        j.SourceDocumentId,
                        j.TotalDebitLocal,
                        j.TotalCreditLocal,
                        BranchNameAr = j.Branch != null ? j.Branch.NameAr : "",
                        BranchNameEn = j.Branch != null ? j.Branch.NameEn : "",
                        LinesDebit = j.Lines.Sum(l => (decimal?)l.DebitLocal) ?? 0m,
                        LinesCredit = j.Lines.Sum(l => (decimal?)l.CreditLocal) ?? 0m
                    })
                    .Where(x => Math.Abs(x.TotalDebitLocal - x.TotalCreditLocal) > 0.01m ||
                                Math.Abs(x.LinesDebit - x.LinesCredit) > 0.01m ||
                                Math.Abs(x.TotalDebitLocal - x.LinesDebit) > 0.01m)
                    .OrderByDescending(x => x.EntryDate)
                    .Take(500)
                    .ToListAsync();

                bool isRtl = System.Globalization.CultureInfo.CurrentUICulture.TextInfo.IsRightToLeft;
                foreach (var j in jvs)
                {
                    bool canRebuildDoc = (j.SourceDocumentType == SourceDocumentType.SalesInvoice || j.SourceDocumentType == SourceDocumentType.PurchaseInvoice)
                                         && j.SourceDocumentId.HasValue;

                    model.Items.Add(new JournalMaintenanceRowDto
                    {
                        SourceId = j.SourceDocumentId ?? j.Id,
                        SourceType = canRebuildDoc ? "Document" : "Journal",
                        DocumentNumber = j.ReferenceNumber ?? j.EntryNumber,
                        DocumentDate = j.EntryDate,
                        TypeName = j.SourceDocumentType.ToString(),
                        BranchName = isRtl ? (!string.IsNullOrWhiteSpace(j.BranchNameAr) ? j.BranchNameAr : j.BranchNameEn) : (!string.IsNullOrWhiteSpace(j.BranchNameEn) ? j.BranchNameEn : j.BranchNameAr),
                        ExpectedAmountLocal = j.LinesDebit,
                        JournalEntryId = j.Id,
                        JournalEntryNumber = j.EntryNumber,
                        JournalDebit = j.LinesDebit,
                        JournalCredit = j.LinesCredit,
                        StatusLabel = "غير متزن",
                        HasIssue = true,
                        CanRebuild = canRebuildDoc
                    });
                }
            }

            return View(model);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission("Administration.JournalMaintenance.Rebuild,Administration.Permissions.Edit")]
        public async Task<IActionResult> RebuildDocuments([FromBody] RebuildDocumentsRequest request)
        {
            if (request == null || request.DocumentIds == null || !request.DocumentIds.Any())
                return Json(new { success = false, message = "يرجى تحديد مستند واحد على الأقل." });

            var docIds = request.DocumentIds.Distinct().ToList();
            if (!_currentUser.HasAllBranches)
            {
                var unauthorizedCount = await _context.DocumentHeaders
                    .IgnoreQueryFilters()
                    .AsNoTracking()
                    .Where(d => docIds.Contains(d.Id) && d.BranchId != _currentUser.BranchId)
                    .CountAsync();
                if (unauthorizedCount > 0)
                    return Forbid();
            }

            bool allowClosedPeriod = request.AllowClosedPeriod;
            if (allowClosedPeriod && !_currentUser.HasPermission("Organization.FiscalYear.Close"))
            {
                return Json(new { success = false, message = "غير مصرح لك بإعادة بناء قيود داخل فترات مالية مغلقة." });
            }

            string userId = _currentUser.UserId ?? "admin";
            int successCount = 0;
            int failCount = 0;
            var messages = new List<string>();

            foreach (var docId in docIds)
            {
                try
                {
                    var res = await _docService.RebuildDocumentJournalEntryAsync(docId, userId, allowClosedPeriod);
                    if (res.Success)
                    {
                        successCount++;
                    }
                    else
                    {
                        failCount++;
                        messages.Add(res.Message);
                    }
                }
                catch (Exception ex)
                {
                    failCount++;
                    messages.Add($"المستند #{docId}: {ex.InnerException?.Message ?? ex.Message}");
                }
                finally
                {
                    // Prevent EF Core ChangeTracker accumulation (O(N^2) slowdown) across batch iterations
                    _context.ChangeTracker.Clear();
                }
            }

            await _audit.LogCreateAsync(
                screenCode: "MAINTENANCE_JV_REBUILD",
                screenName: "صيانة وإعادة توليد القيود المحاسبية",
                moduleName: "إدارة النظام",
                entityName: "JournalEntryHeader",
                entityId: $"BATCH-{DateTime.UtcNow:yyyyMMddHHmmss}",
                newValues: new
                {
                    request.DocumentIds,
                    request.AllowClosedPeriod,
                    successCount,
                    failCount
                },
                description: $"إعادة توليد قيود لعدد ({successCount}) مستند بنجاح، وفشل ({failCount}) مستند.");

            string detailMsg = messages.Any() ? $"\nأخطاء: {string.Join(" | ", messages.Take(5))}" : "";
            return Json(new
            {
                success = successCount > 0,
                message = $"تم تحديث/إنشاء القيود لعدد ({successCount}) مستند، وفشل ({failCount}) مستند.{detailMsg}",
                successCount,
                failCount,
                errors = messages.Take(10).ToList()
            });
        }
    }

    public class RebuildDocumentsRequest
    {
        public List<int> DocumentIds { get; set; } = new();
        public bool AllowClosedPeriod { get; set; }
    }

    public class JournalMaintenanceViewModel
    {
        public string Scope { get; set; } = "Documents";
        public List<JournalMaintenanceRowDto> Items { get; set; } = new();
    }

    public class JournalMaintenanceRowDto
    {
        public int SourceId { get; set; }
        public string SourceType { get; set; } = string.Empty;
        public string DocumentNumber { get; set; } = string.Empty;
        public DateTime DocumentDate { get; set; }
        public string TypeName { get; set; } = string.Empty;
        public string BranchName { get; set; } = string.Empty;
        public decimal ExpectedAmountLocal { get; set; }
        public int? JournalEntryId { get; set; }
        public string? JournalEntryNumber { get; set; }
        public decimal JournalDebit { get; set; }
        public decimal JournalCredit { get; set; }
        public string StatusLabel { get; set; } = string.Empty;
        public bool HasIssue { get; set; }
        public bool CanRebuild { get; set; }
    }
}
