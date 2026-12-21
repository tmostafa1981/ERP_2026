using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using ERP.Application.DTOs.LandedCost;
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
    public class LandedCostController : Controller
    {
        private readonly ILandedCostService _landedCostService;
        private readonly ICurrencyRateService _currencyRateService;
        private readonly ICurrentUserContext _currentUser;
        private readonly ErpDbContext _context;

        public LandedCostController(
            ILandedCostService landedCostService,
            ICurrencyRateService currencyRateService,
            ICurrentUserContext currentUser,
            ErpDbContext context)
        {
            _landedCostService = landedCostService;
            _currencyRateService = currencyRateService;
            _currentUser = currentUser;
            _context = context;
        }

        [HasPermission("Purchases.LandedCost.View")]
        public IActionResult Index()
        {
            return View();
        }

        [HasPermission("Purchases.LandedCost.View")]
        [HttpGet]
        public async Task<IActionResult> LoadShipments(
            string? search,
            int? status,
            DateTime? fromDate,
            DateTime? toDate,
            int page = 1,
            int pageSize = 20,
            CancellationToken ct = default)
        {
            var (items, totalCount) = await _landedCostService.GetShipmentsPagedAsync(
                _currentUser.BranchId, search, status, fromDate, toDate, page, pageSize, ct);

            return Json(new { items, totalCount, page, pageSize });
        }

        [HasPermission("Purchases.LandedCost.View")]
        public async Task<IActionResult> Manage(int? id, CancellationToken ct = default)
        {
            int branchId = _currentUser.BranchId;

            ViewBag.Vendors = await _context.Vendors.AsNoTracking()
                .Where(v => v.IsActive && v.BranchId == branchId)
                .OrderBy(v => v.NameAr)
                .Select(v => new { v.Id, Name = v.Code + " - " + v.NameAr })
                .ToListAsync(ct);

            ViewBag.Currencies = await _context.Currencies.AsNoTracking()
                .Where(c => c.IsActive)
                .OrderBy(c => c.Id)
                .Select(c => new { c.Id, c.Code, c.NameAr, c.IsBaseCurrency })
                .ToListAsync(ct);

            ViewBag.GLAccounts = await _context.GLAccounts.AsNoTracking()
                .Where(a => a.IsActive && !a.IsGroup && (a.BranchId == null || a.BranchId == branchId))
                .OrderBy(a => a.Code)
                .Select(a => new { a.Id, Name = a.Code + " - " + a.NameAr })
                .ToListAsync(ct);

            ImportShipmentDto model;
            if (id.HasValue && id.Value > 0)
            {
                model = await _landedCostService.GetShipmentByIdAsync(id.Value, ct) ?? new ImportShipmentDto
                {
                    BranchId = branchId,
                    FiscalYearId = _currentUser.FiscalYearId,
                    ShipmentDate = DateTime.Today
                };
            }
            else
            {
                model = new ImportShipmentDto
                {
                    BranchId = branchId,
                    FiscalYearId = _currentUser.FiscalYearId,
                    ShipmentDate = DateTime.Today,
                    CurrencyId = 1
                };
            }

            return View(model);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission("Purchases.LandedCost.Add,Purchases.LandedCost.Edit")]
        public async Task<IActionResult> SaveShipment([FromBody] ImportShipmentDto? dto, CancellationToken ct)
        {
            if (dto == null)
                return Json(new { success = false, message = "بيانات الشحنة غير صالحة." });

            if (dto.Id <= 0 && !_currentUser.HasPermission("Purchases.LandedCost.Add"))
                return Forbid();
            if (dto.Id > 0 && !_currentUser.HasPermission("Purchases.LandedCost.Edit"))
                return Forbid();

            try
            {
                var res = await _landedCostService.SaveShipmentAsync(dto, _currentUser.UserId ?? "system", ct);
                return Json(new { success = res.Success, message = res.Message, shipmentId = res.ShipmentId });
            }
            catch (Exception ex)
            {
                return Json(new { success = false, message = ex.InnerException?.Message ?? ex.Message });
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission("Purchases.LandedCost.Edit")]
        public async Task<IActionResult> DeleteShipment(int shipmentId, CancellationToken ct)
        {
            var res = await _landedCostService.DeleteShipmentAsync(shipmentId, _currentUser.UserId ?? "system", ct);
            return Json(new { success = res.Success, message = res.Message });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission("Purchases.LandedCost.Edit")]
        public async Task<IActionResult> LinkPurchaseOrder(int shipmentId, int purchaseOrderId, CancellationToken ct)
        {
            var res = await _landedCostService.LinkPurchaseOrderAsync(shipmentId, purchaseOrderId, _currentUser.UserId ?? "system", ct);
            return Json(new { success = res.Success, message = res.Message });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission("Purchases.LandedCost.Edit")]
        public async Task<IActionResult> UnlinkPurchaseOrder(int shipmentId, int purchaseOrderId, CancellationToken ct)
        {
            var res = await _landedCostService.UnlinkPurchaseOrderAsync(shipmentId, purchaseOrderId, _currentUser.UserId ?? "system", ct);
            return Json(new { success = res.Success, message = res.Message });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission("Purchases.LandedCost.Edit")]
        public async Task<IActionResult> LinkReceipt(int shipmentId, int receiptDocumentId, CancellationToken ct)
        {
            var res = await _landedCostService.LinkReceiptAsync(shipmentId, receiptDocumentId, _currentUser.UserId ?? "system", ct);
            return Json(new { success = res.Success, message = res.Message });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission("Purchases.LandedCost.Edit")]
        public async Task<IActionResult> UnlinkReceipt(int shipmentId, int receiptDocumentId, CancellationToken ct)
        {
            var res = await _landedCostService.UnlinkReceiptAsync(shipmentId, receiptDocumentId, _currentUser.UserId ?? "system", ct);
            return Json(new { success = res.Success, message = res.Message });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission("Purchases.LandedCost.AddExpense,Purchases.LandedCost.EditExpense")]
        public async Task<IActionResult> SaveExpense([FromBody] ImportShipmentExpenseDto dto, CancellationToken ct)
        {
            var res = await _landedCostService.SaveExpenseAsync(dto, _currentUser.UserId ?? "system", ct);
            return Json(new { success = res.Success, message = res.Message, expenseId = res.ExpenseId });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission("Purchases.LandedCost.EditExpense")]
        public async Task<IActionResult> DeleteExpense(int expenseId, CancellationToken ct)
        {
            var res = await _landedCostService.DeleteExpenseAsync(expenseId, _currentUser.UserId ?? "system", ct);
            return Json(new { success = res.Success, message = res.Message });
        }

        [HttpGet]
        [HasPermission("Purchases.LandedCost.View")]
        public async Task<IActionResult> ResolveExchangeRate(int currencyId, DateTime date)
        {
            var res = await _currencyRateService.ResolveExchangeRateAsync(currencyId, date);
            return Json(new { success = res.Success, rate = res.Rate, message = res.Message });
        }

        [HttpGet]
        [HasPermission("Purchases.LandedCost.View")]
        public async Task<IActionResult> SearchReceipts(int shipmentId, string? q, CancellationToken ct)
        {
            var list = await _landedCostService.SearchAvailableReceiptsAsync(_currentUser.BranchId, shipmentId, q, ct);
            return Json(list);
        }

        [HttpGet]
        [HasPermission("Purchases.LandedCost.View")]
        public async Task<IActionResult> SearchPurchaseOrders(int? shipmentId, int? vendorId, string? q, CancellationToken ct)
        {
            var list = await _landedCostService.SearchAvailablePurchaseOrdersAsync(_currentUser.BranchId, shipmentId, vendorId, q, ct);
            return Json(list);
        }

        [HttpGet]
        [HasPermission("Purchases.LandedCost.View")]
        public async Task<IActionResult> SearchVendorInvoices(string? q, CancellationToken ct)
        {
            int branchId = _currentUser.BranchId;
            var query = _context.DocumentHeaders
                .AsNoTracking()
                .Include(d => d.TransactionType)
                .Include(d => d.Currency)
                .Where(d => d.BranchId == branchId &&
                            d.Status == DocumentStatus.Posted &&
                            d.TransactionType != null &&
                            d.TransactionType.Module == TransactionModule.Purchase &&
                            d.TransactionType.BaseNature == DocumentBaseNature.Invoice);

            if (!string.IsNullOrWhiteSpace(q))
            {
                var term = q.Trim();
                query = query.Where(d => d.DocumentNumber.Contains(term) || (d.ReferenceNumber != null && d.ReferenceNumber.Contains(term)));
            }

            var docs = await query.OrderByDescending(d => d.DocumentDate).Take(25)
                .Select(d => new
                {
                    d.Id,
                    d.DocumentNumber,
                    d.DocumentDate,
                    d.PartyId,
                    d.CurrencyId,
                    CurrencyCode = d.Currency != null ? d.Currency.Code : "EGP",
                    d.ExchangeRate,
                    d.TotalAmountBeforeTax,
                    d.TaxAmount,
                    d.TotalAmountNet
                })
                .ToListAsync(ct);

            return Json(docs);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission("Purchases.LandedCost.Allocate")]
        public async Task<IActionResult> PreviewAllocation(int shipmentId, [FromBody] List<ManualAllocationOverrideDto>? manualOverrides, CancellationToken ct)
        {
            var res = await _landedCostService.CalculatePreviewAsync(shipmentId, manualOverrides, ct);
            return Json(new { success = res.Success, message = res.Message, preview = res.Preview });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission("Purchases.LandedCost.Approve,Purchases.LandedCost.Reallocate")]
        public async Task<IActionResult> ApproveAllocation([FromBody] ApproveLandedCostRequestDto request, CancellationToken ct)
        {
            var shipment = await _landedCostService.GetShipmentByIdAsync(request.ImportShipmentId, ct);
            bool isReallocation = shipment != null && shipment.Allocations.Any(a => a.IsApproved);
            if (isReallocation && !_currentUser.HasPermission("Purchases.LandedCost.Reallocate"))
                return Forbid();
            if (!isReallocation && !_currentUser.HasPermission("Purchases.LandedCost.Approve"))
                return Forbid();

            try
            {
                var res = await _landedCostService.ApproveAllocationAsync(request, _currentUser.UserId ?? "system", ct);
                return Json(res);
            }
            catch (Exception ex)
            {
                return Json(new LandedCostApproveResultDto
                {
                    Success = false,
                    Message = ex.InnerException?.Message ?? ex.Message
                });
            }
        }

        [HasPermission("Purchases.LandedCost.Reports")]
        public async Task<IActionResult> Reports(
            string reportType = "ByShipment",
            string? search = null,
            DateTime? fromDate = null,
            DateTime? toDate = null,
            int? vendorId = null,
            int? warehouseId = null,
            CancellationToken ct = default)
        {
            int branchId = _currentUser.BranchId;
            ViewBag.ReportType = reportType;
            ViewBag.Search = search;
            ViewBag.FromDate = fromDate?.ToString("yyyy-MM-dd");
            ViewBag.ToDate = toDate?.ToString("yyyy-MM-dd");
            ViewBag.VendorId = vendorId;
            ViewBag.WarehouseId = warehouseId;

            ViewBag.Vendors = await _context.Vendors.AsNoTracking().Where(v => v.BranchId == branchId).OrderBy(v => v.NameAr).ToListAsync(ct);
            ViewBag.Warehouses = await _context.Warehouses.AsNoTracking().Where(w => w.BranchId == branchId).OrderBy(w => w.NameAr).ToListAsync(ct);

            var shipmentsQuery = _context.ImportShipments
                .AsNoTracking()
                .AsSplitQuery()
                .Include(s => s.MainVendor)
                .Include(s => s.Currency)
                .Include(s => s.Receipts).ThenInclude(r => r.ReceiptDocument!).ThenInclude(d => d.Warehouse)
                .Include(s => s.PurchaseOrders).ThenInclude(p => p.PurchaseOrder)
                .Include(s => s.Expenses).ThenInclude(e => e.Vendor)
                .Include(s => s.Expenses).ThenInclude(e => e.Currency)
                .Include(s => s.Allocations).ThenInclude(a => a.Lines).ThenInclude(l => l.Item)
                .Include(s => s.Allocations).ThenInclude(a => a.Lines).ThenInclude(l => l.ReceiptDocument)
                .Include(s => s.Allocations).ThenInclude(a => a.Lines).ThenInclude(l => l.Warehouse)
                .Where(s => s.BranchId == branchId);

            if (fromDate.HasValue)
                shipmentsQuery = shipmentsQuery.Where(s => s.ShipmentDate >= fromDate.Value.Date);
            if (toDate.HasValue)
                shipmentsQuery = shipmentsQuery.Where(s => s.ShipmentDate <= toDate.Value.Date);
            if (vendorId.HasValue && vendorId.Value > 0)
                shipmentsQuery = shipmentsQuery.Where(s => s.MainVendorId == vendorId.Value || s.Expenses.Any(e => e.VendorId == vendorId.Value));
            if (warehouseId.HasValue && warehouseId.Value > 0)
                shipmentsQuery = shipmentsQuery.Where(s => s.Receipts.Any(r => r.ReceiptDocument!.WarehouseId == warehouseId.Value));
            if (!string.IsNullOrWhiteSpace(search))
            {
                var term = search.Trim();
                shipmentsQuery = shipmentsQuery.Where(s =>
                    s.ShipmentNumber.Contains(term) ||
                    s.Receipts.Any(r => r.ReceiptDocument!.DocumentNumber.Contains(term)) ||
                    s.PurchaseOrders.Any(p => p.PurchaseOrder!.DocumentNumber.Contains(term)) ||
                    s.Allocations.Any(a => a.Lines.Any(l => l.Item != null && (l.Item.Code.Contains(term) || l.Item.NameAr.Contains(term)))));
            }

            var shipments = await shipmentsQuery.OrderByDescending(s => s.ShipmentDate).Take(200).ToListAsync(ct);

            var receiptIds = shipments.SelectMany(s => s.Receipts.Select(r => r.ReceiptDocumentId)).Distinct().ToList();
            ViewBag.CostAdjustments = receiptIds.Any()
                ? await _context.CostAdjustmentRecords.AsNoTracking()
                    .Include(c => c.Item)
                    .Include(c => c.Warehouse)
                    .Include(c => c.SourceDocumentHeader)
                    .Include(c => c.AffectedDocumentHeader)
                    .Where(c => receiptIds.Contains(c.SourceDocumentHeaderId))
                    .OrderByDescending(c => c.Id)
                    .Take(200)
                    .ToListAsync(ct)
                : new List<Domain.Entities.CostAdjustmentRecord>();

            return View(shipments);
        }
    }
}
