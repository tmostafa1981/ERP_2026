using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using ERP.Application.DTOs.InventoryCosting;
using ERP.Application.Interfaces;
using ERP.Domain.Entities;
using ERP.Domain.Enums;
using ERP.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace ERP.Infrastructure.Services
{
    public class InventoryCostingService : IInventoryCostingService
    {
        private readonly ErpDbContext _context;
        private readonly IAuditService _audit;
        private readonly IFiscalPeriodService _fiscalPeriodService;

        public InventoryCostingService(
            ErpDbContext context,
            IAuditService audit,
            IFiscalPeriodService fiscalPeriodService)
        {
            _context = context;
            _audit = audit;
            _fiscalPeriodService = fiscalPeriodService;
        }

        public async Task<decimal> GetCurrentUnitCostAsync(int itemId, int warehouseId, int branchId, CancellationToken cancellationToken = default)
        {
            var cost = await _context.ItemWarehouseCosts
                .IgnoreQueryFilters()
                .AsNoTracking()
                .FirstOrDefaultAsync(c => c.ItemId == itemId && c.WarehouseId == warehouseId && c.BranchId == branchId, cancellationToken);

            if (cost != null && cost.MovingAverageCost > 0)
            {
                return cost.MovingAverageCost;
            }

            // Fallback: check other warehouses in same branch
            var branchCost = await _context.ItemWarehouseCosts
                .IgnoreQueryFilters()
                .AsNoTracking()
                .Where(c => c.ItemId == itemId && c.BranchId == branchId && c.MovingAverageCost > 0)
                .OrderByDescending(c => c.LastUpdatedDate)
                .Select(c => c.MovingAverageCost)
                .FirstOrDefaultAsync(cancellationToken);

            if (branchCost > 0)
            {
                return branchCost;
            }

            // Fallback: check item purchase price
            var defaultUnit = await _context.ItemUnits
                .IgnoreQueryFilters()
                .AsNoTracking()
                .Where(u => u.ItemId == itemId && u.IsActive && u.PurchasePrice > 0)
                .OrderByDescending(u => u.IsDefaultPurchase)
                .FirstOrDefaultAsync(cancellationToken);

            return defaultUnit?.PurchasePrice ?? 0m;
        }

        public async Task<ItemWarehouseCostDto?> GetCostDetailsAsync(int itemId, int warehouseId, int branchId, CancellationToken cancellationToken = default)
        {
            var cost = await _context.ItemWarehouseCosts
                .IgnoreQueryFilters()
                .AsNoTracking()
                .Include(c => c.Item)
                .Include(c => c.Warehouse)
                .Include(c => c.Branch)
                .FirstOrDefaultAsync(c => c.ItemId == itemId && c.WarehouseId == warehouseId && c.BranchId == branchId, cancellationToken);

            if (cost == null) return null;

            return new ItemWarehouseCostDto
            {
                Id = cost.Id,
                BranchId = cost.BranchId,
                BranchName = cost.Branch?.LocalizedName,
                WarehouseId = cost.WarehouseId,
                WarehouseName = cost.Warehouse?.LocalizedName,
                ItemId = cost.ItemId,
                ItemCode = cost.Item?.Code,
                ItemName = cost.Item?.LocalizedName,
                CurrentQuantity = cost.CurrentQuantity,
                TotalCost = cost.TotalCost,
                MovingAverageCost = cost.MovingAverageCost,
                LastUpdatedDate = cost.LastUpdatedDate,
                LastDocumentId = cost.LastDocumentId
            };
        }

        /// <summary>
        /// Canonical same-day ordering: Inbound/Additions (0) always precede Outbound/Issues (1).
        /// </summary>
        private static int GetMovementSortPriority(DocumentHeader doc)
        {
            var eff = doc.InventoryEffect != InventoryEffect.None
                ? doc.InventoryEffect
                : (doc.TransactionType?.InventoryEffect ?? InventoryEffect.None);
            bool isSalesReturn = doc.TransactionType?.Module == TransactionModule.Sales &&
                                 doc.TransactionType.BaseNature == DocumentBaseNature.Return;
            return (eff == InventoryEffect.ReceiveStock || isSalesReturn) ? 0 : 1;
        }

        private static int GetHistorySortPriority(ItemCostHistory h)
        {
            return h.MovementType switch
            {
                CostMovementType.OpeningBalance => 0,
                CostMovementType.Purchase => 0,
                CostMovementType.SalesReturn => 0,
                CostMovementType.TransferIn => 0,
                CostMovementType.AdjustmentPlus => 0,
                _ => 1
            };
        }

        private async Task ComputeReceiptLineAcquisitionCostsAsync(DocumentHeader doc, CancellationToken cancellationToken)
        {
            if (doc.Lines == null || !doc.Lines.Any())
                return;

            decimal rate = doc.ExchangeRate <= 0 ? 1.0m : doc.ExchangeRate;
            var tt = doc.TransactionType ?? (doc.TransactionTypeId > 0 ? await _context.TransactionTypes.FindAsync(new object[] { doc.TransactionTypeId }, cancellationToken) : null);
            bool isSalesReturn = tt != null &&
                                tt.Module == TransactionModule.Sales &&
                                tt.BaseNature == DocumentBaseNature.Return;

            // Calculate total net line values for non-service items to distribute header adjustments
            decimal totalLinesNet = doc.Lines
                .Where(l => l.Item == null || !l.Item.IsService)
                .Sum(l => Math.Max(0, l.UnitPrice * l.Quantity - l.DiscountAmount));

            decimal totalHeaderAdditionsLocal = Math.Round(doc.TotalAdditions * rate, 4);
            var discountAdjustments = doc.Adjustments?.Where(a => a.AdjustmentType == AdjustmentType.Discount).ToList();
            decimal totalHeaderDiscountsLocal = discountAdjustments != null ? Math.Round(discountAdjustments.Sum(a => a.Amount) * rate, 4) : 0m;

            foreach (var line in doc.Lines)
            {
                var item = line.Item ?? await _context.Items.FindAsync(new object[] { line.ItemId }, cancellationToken);
                if (item == null || item.IsService)
                    continue;

                int whId = line.WarehouseId ?? doc.WarehouseId ?? doc.TransactionType?.DefaultWarehouseId ?? 0;
                if (whId <= 0) continue;

                decimal conv = line.ConversionRate > 0 ? line.ConversionRate : 1.0m;
                decimal baseQty = line.Quantity * conv;
                if (baseQty <= 0) continue;

                decimal lineNetLocal = Math.Round(Math.Max(0, line.UnitPrice * line.Quantity - line.DiscountAmount) * rate, 4);

                decimal allocatedAdditionsLocal = 0m;
                decimal allocatedDiscountsLocal = 0m;
                if (totalLinesNet > 0)
                {
                    decimal lineRatio = (line.UnitPrice * line.Quantity - line.DiscountAmount) / totalLinesNet;
                    allocatedAdditionsLocal = Math.Round(totalHeaderAdditionsLocal * lineRatio, 4);
                    allocatedDiscountsLocal = Math.Round(totalHeaderDiscountsLocal * lineRatio, 4);
                }

                decimal lineAcquisitionCostLocal;
                decimal unitCostLocal;

                if (isSalesReturn)
                {
                    // Sales Return: Recover historical original unit cost if linked
                    decimal originalCost = 0m;
                    int srcLineId = 0;
                    if (line.SourceLineLinks != null && line.SourceLineLinks.Any())
                    {
                        srcLineId = line.SourceLineLinks.First().SourceDocumentLineId;
                    }
                    else if (line.Id > 0)
                    {
                        var link = await _context.DocumentLineLinks.AsNoTracking()
                            .FirstOrDefaultAsync(l => l.TargetDocumentLineId == line.Id, cancellationToken);
                        srcLineId = link?.SourceDocumentLineId ?? 0;
                    }

                    if (srcLineId > 0)
                    {
                        var srcLine = await _context.DocumentLines.IgnoreQueryFilters().AsNoTracking().FirstOrDefaultAsync(sl => sl.Id == srcLineId, cancellationToken);
                        if (srcLine != null && srcLine.UnitCost > 0)
                        {
                            originalCost = srcLine.UnitCost;
                        }
                    }

                    if (originalCost <= 0)
                    {
                        // Fallback to current average cost
                        originalCost = await GetCurrentUnitCostAsync(line.ItemId, whId, doc.BranchId, cancellationToken);
                    }

                    unitCostLocal = originalCost;
                    lineAcquisitionCostLocal = Math.Round(baseQty * unitCostLocal, 4);
                }
                else
                {
                    // Purchase Invoice / Receipt Voucher
                    decimal baseTotal = Math.Max(0, lineNetLocal + allocatedAdditionsLocal - allocatedDiscountsLocal);
                    if (line.BaseTotalCost == null)
                    {
                        line.BaseTotalCost = baseTotal;
                        line.BaseUnitCost = baseQty > 0 ? Math.Round(baseTotal / baseQty, 4) : 0m;
                    }
                    lineAcquisitionCostLocal = Math.Max(0, (line.BaseTotalCost ?? baseTotal) + line.LandedCostAllocated);
                    unitCostLocal = baseQty > 0 ? Math.Round(lineAcquisitionCostLocal / baseQty, 4) : 0m;
                }

                line.UnitCost = unitCostLocal;
                line.TotalCost = lineAcquisitionCostLocal;

                // If serialized items exist, assign unit cost to individual serials
                if (line.Serials != null && line.Serials.Any())
                {
                    var serialStrings = line.Serials.Select(s => s.SerialNumber.Trim()).ToList();
                    var serialEntities = await _context.ItemSerialNumbers
                        .Where(s => s.ItemId == line.ItemId && serialStrings.Contains(s.SerialNumber))
                        .ToListAsync(cancellationToken);

                    foreach (var s in serialEntities)
                    {
                        s.UnitCost = unitCostLocal;
                    }
                }
            }
        }

        public async Task<(bool Success, string Message)> ProcessReceiptCostAsync(DocumentHeader doc, CancellationToken cancellationToken = default)
        {
            if (doc.Lines == null || !doc.Lines.Any())
                return (true, "لا توجد سطور للمعالجة.");

            var tt = doc.TransactionType ?? (doc.TransactionTypeId > 0 ? await _context.TransactionTypes.FindAsync(new object[] { doc.TransactionTypeId }, cancellationToken) : null);
            bool isSalesReturn = tt != null &&
                                tt.Module == TransactionModule.Sales &&
                                tt.BaseNature == DocumentBaseNature.Return;

            await ComputeReceiptLineAcquisitionCostsAsync(doc, cancellationToken);

            // Prevent duplicate history entries for the same document
            if (doc.Id > 0)
            {
                var existingDocHistories = await _context.ItemCostHistories
                    .IgnoreQueryFilters()
                    .Where(h => h.DocumentHeaderId == doc.Id)
                    .ToListAsync(cancellationToken);
                if (existingDocHistories.Count > 0)
                    _context.ItemCostHistories.RemoveRange(existingDocHistories);
            }

            foreach (var line in doc.Lines)
            {
                var item = line.Item ?? await _context.Items.FindAsync(new object[] { line.ItemId }, cancellationToken);
                if (item == null || item.IsService)
                    continue;

                int whId = line.WarehouseId ?? doc.WarehouseId ?? doc.TransactionType?.DefaultWarehouseId ?? 0;
                if (whId <= 0) continue;

                decimal conv = line.ConversionRate > 0 ? line.ConversionRate : 1.0m;
                decimal baseQty = line.Quantity * conv;
                if (baseQty <= 0) continue;

                decimal unitCostLocal = line.UnitCost;
                decimal lineAcquisitionCostLocal = line.TotalCost;

                // Load or create ItemWarehouseCost
                var costRecord = await _context.ItemWarehouseCosts
                    .FirstOrDefaultAsync(c => c.ItemId == line.ItemId && c.WarehouseId == whId && c.BranchId == doc.BranchId, cancellationToken);

                if (costRecord == null)
                {
                    costRecord = new ItemWarehouseCost
                    {
                        BranchId = doc.BranchId,
                        WarehouseId = whId,
                        ItemId = line.ItemId,
                        CurrentQuantity = 0m,
                        TotalCost = 0m,
                        MovingAverageCost = unitCostLocal,
                        LastUpdatedDate = doc.DocumentDate,
                        LastDocumentId = doc.Id,
                        CreatedAt = DateTime.UtcNow
                    };
                    _context.ItemWarehouseCosts.Add(costRecord);
                }

                decimal preQty = costRecord.CurrentQuantity;
                decimal preTotal = costRecord.TotalCost;
                decimal preAvg = costRecord.MovingAverageCost;

                decimal postQty = preQty + baseQty;
                decimal postTotal = preTotal + lineAcquisitionCostLocal;
                decimal postAvg = postQty > 0 ? Math.Round(postTotal / postQty, 4) : unitCostLocal;

                costRecord.CurrentQuantity = postQty;
                costRecord.TotalCost = postTotal;
                costRecord.MovingAverageCost = postAvg;
                costRecord.LastUpdatedDate = doc.DocumentDate;
                costRecord.LastDocumentId = doc.Id;
                costRecord.UpdatedAt = DateTime.UtcNow;

                // Log into ItemCostHistories
                var history = new ItemCostHistory
                {
                    BranchId = doc.BranchId,
                    WarehouseId = whId,
                    ItemId = line.ItemId,
                    DocumentHeaderId = doc.Id,
                    DocumentLineId = line.Id > 0 ? line.Id : null,
                    MovementType = isSalesReturn ? CostMovementType.SalesReturn : CostMovementType.Purchase,
                    MovementDate = doc.DocumentDate,
                    Quantity = baseQty,
                    UnitCost = unitCostLocal,
                    TotalCost = lineAcquisitionCostLocal,
                    PreQuantity = preQty,
                    PreTotalCost = preTotal,
                    PreAverageCost = preAvg,
                    PostQuantity = postQty,
                    PostTotalCost = postTotal,
                    PostAverageCost = postAvg,
                    Notes = $"استلام مخزني مستند ({doc.DocumentNumber})",
                    CreatedAt = DateTime.UtcNow
                };
                _context.ItemCostHistories.Add(history);
            }

            await _context.SaveChangesAsync(cancellationToken);
            return (true, "تم تحديث التكلفة بنجاح.");
        }

        public async Task<(bool Success, string Message, decimal TotalCogs)> ProcessIssueCostAsync(DocumentHeader doc, CancellationToken cancellationToken = default)
        {
            if (doc.Lines == null || !doc.Lines.Any())
                return (true, "لا توجد سطور للمعالجة.", 0m);

            bool isPurchaseReturn = doc.TransactionType != null &&
                                    doc.TransactionType.Module == TransactionModule.Purchase &&
                                    doc.TransactionType.BaseNature == DocumentBaseNature.Return;

            // Prevent duplicate history entries for the same document
            if (doc.Id > 0)
            {
                var existingDocHistories = await _context.ItemCostHistories
                    .IgnoreQueryFilters()
                    .Where(h => h.DocumentHeaderId == doc.Id)
                    .ToListAsync(cancellationToken);
                if (existingDocHistories.Count > 0)
                    _context.ItemCostHistories.RemoveRange(existingDocHistories);
            }

            decimal totalCogs = 0m;

            foreach (var line in doc.Lines)
            {
                var item = line.Item ?? await _context.Items.FindAsync(new object[] { line.ItemId }, cancellationToken);
                if (item == null || item.IsService)
                    continue;

                int whId = line.WarehouseId ?? doc.WarehouseId ?? doc.TransactionType?.DefaultWarehouseId ?? 0;
                if (whId <= 0) continue;

                decimal conv = line.ConversionRate > 0 ? line.ConversionRate : 1.0m;
                decimal baseQty = line.Quantity * conv;
                if (baseQty <= 0) continue;

                var costRecord = await _context.ItemWarehouseCosts
                    .FirstOrDefaultAsync(c => c.ItemId == line.ItemId && c.WarehouseId == whId && c.BranchId == doc.BranchId, cancellationToken);

                decimal unitCost = costRecord?.MovingAverageCost ?? 0m;

                // Fallback to specific serial unit costs only when warehouse moving average cost is not yet established
                if (unitCost <= 0 && line.Serials != null && line.Serials.Any())
                {
                    var serialStrings = line.Serials.Select(s => s.SerialNumber.Trim()).ToList();
                    var serialCosts = await _context.ItemSerialNumbers
                        .AsNoTracking()
                        .Where(s => s.ItemId == line.ItemId && serialStrings.Contains(s.SerialNumber) && s.UnitCost > 0)
                        .Select(s => s.UnitCost)
                        .ToListAsync(cancellationToken);

                    if (serialCosts.Any())
                    {
                        unitCost = Math.Round(serialCosts.Average(), 4);
                    }
                }

                if (unitCost <= 0)
                {
                    // Fallback to purchase price from catalog
                    unitCost = await GetCurrentUnitCostAsync(line.ItemId, whId, doc.BranchId, cancellationToken);
                }

                decimal lineTotalCost = Math.Round(baseQty * unitCost, 4);
                line.UnitCost = unitCost;
                line.TotalCost = lineTotalCost;
                totalCogs += lineTotalCost;

                if (costRecord != null)
                {
                    decimal preQty = costRecord.CurrentQuantity;
                    decimal preTotal = costRecord.TotalCost;
                    decimal preAvg = costRecord.MovingAverageCost;

                    decimal postQty = Math.Max(0m, preQty - baseQty);
                    decimal postTotal = Math.Max(0m, preTotal - lineTotalCost);
                    decimal postAvg = preAvg > 0 ? preAvg : (postQty > 0 ? Math.Round(postTotal / postQty, 4) : unitCost);

                    costRecord.CurrentQuantity = postQty;
                    costRecord.TotalCost = postTotal;
                    costRecord.MovingAverageCost = postAvg;
                    costRecord.LastUpdatedDate = doc.DocumentDate;
                    costRecord.LastDocumentId = doc.Id;
                    costRecord.UpdatedAt = DateTime.UtcNow;

                    var history = new ItemCostHistory
                    {
                        BranchId = doc.BranchId,
                        WarehouseId = whId,
                        ItemId = line.ItemId,
                        DocumentHeaderId = doc.Id,
                        DocumentLineId = line.Id > 0 ? line.Id : null,
                        MovementType = isPurchaseReturn ? CostMovementType.PurchaseReturn : CostMovementType.SalesIssue,
                        MovementDate = doc.DocumentDate,
                        Quantity = baseQty,
                        UnitCost = unitCost,
                        TotalCost = lineTotalCost,
                        PreQuantity = preQty,
                        PreTotalCost = preTotal,
                        PreAverageCost = preAvg,
                        PostQuantity = postQty,
                        PostTotalCost = postTotal,
                        PostAverageCost = postAvg,
                        Notes = $"صرف مخزني مستند ({doc.DocumentNumber})",
                        CreatedAt = DateTime.UtcNow
                    };
                    _context.ItemCostHistories.Add(history);
                }
            }

            await _context.SaveChangesAsync(cancellationToken);
            return (true, "تم احتساب تكلفة الصرف بنجاح.", totalCogs);
        }

        public async Task<(bool Success, string Message)> ProcessTransferCostAsync(DocumentHeader doc, CancellationToken cancellationToken = default)
        {
            if (doc.Lines == null || !doc.Lines.Any())
                return (true, "لا توجد سطور للمعالجة.");

            int targetWhId = doc.PartyId ?? 0;
            if (targetWhId <= 0)
                return (false, "لم يتم تحديد المستودع المستلم في حركة التحويل.");

            foreach (var line in doc.Lines)
            {
                var item = line.Item ?? await _context.Items.FindAsync(new object[] { line.ItemId }, cancellationToken);
                if (item == null || item.IsService)
                    continue;

                int sourceWhId = line.WarehouseId ?? doc.WarehouseId ?? doc.TransactionType?.DefaultWarehouseId ?? 0;
                if (sourceWhId <= 0 || sourceWhId == targetWhId)
                    continue;

                decimal conv = line.ConversionRate > 0 ? line.ConversionRate : 1.0m;
                decimal baseQty = line.Quantity * conv;
                if (baseQty <= 0) continue;

                // Cost from source warehouse
                decimal unitCost = await GetCurrentUnitCostAsync(line.ItemId, sourceWhId, doc.BranchId, cancellationToken);
                decimal transferTotalCost = Math.Round(baseQty * unitCost, 4);

                line.UnitCost = unitCost;
                line.TotalCost = transferTotalCost;

                // 1. Deduct from Source Warehouse
                var sourceCostRecord = await _context.ItemWarehouseCosts
                    .FirstOrDefaultAsync(c => c.ItemId == line.ItemId && c.WarehouseId == sourceWhId && c.BranchId == doc.BranchId, cancellationToken);

                if (sourceCostRecord != null)
                {
                    decimal preQty = sourceCostRecord.CurrentQuantity;
                    decimal preTotal = sourceCostRecord.TotalCost;
                    decimal preAvg = sourceCostRecord.MovingAverageCost;

                    decimal postQty = Math.Max(0m, preQty - baseQty);
                    decimal postTotal = Math.Max(0m, preTotal - transferTotalCost);
                    decimal postAvg = postQty > 0 ? Math.Round(postTotal / postQty, 4) : preAvg;

                    sourceCostRecord.CurrentQuantity = postQty;
                    sourceCostRecord.TotalCost = postTotal;
                    sourceCostRecord.MovingAverageCost = postAvg;
                    sourceCostRecord.LastUpdatedDate = doc.DocumentDate;
                    sourceCostRecord.LastDocumentId = doc.Id;
                    sourceCostRecord.UpdatedAt = DateTime.UtcNow;

                    _context.ItemCostHistories.Add(new ItemCostHistory
                    {
                        BranchId = doc.BranchId,
                        WarehouseId = sourceWhId,
                        ItemId = line.ItemId,
                        DocumentHeaderId = doc.Id,
                        DocumentLineId = line.Id > 0 ? line.Id : null,
                        MovementType = CostMovementType.TransferOut,
                        MovementDate = doc.DocumentDate,
                        Quantity = baseQty,
                        UnitCost = unitCost,
                        TotalCost = transferTotalCost,
                        PreQuantity = preQty,
                        PreTotalCost = preTotal,
                        PreAverageCost = preAvg,
                        PostQuantity = postQty,
                        PostTotalCost = postTotal,
                        PostAverageCost = postAvg,
                        Notes = $"تحويل صادر إلى مستودع رقم ({targetWhId})",
                        CreatedAt = DateTime.UtcNow
                    });
                }

                // 2. Add to Target Warehouse
                var targetCostRecord = await _context.ItemWarehouseCosts
                    .FirstOrDefaultAsync(c => c.ItemId == line.ItemId && c.WarehouseId == targetWhId && c.BranchId == doc.BranchId, cancellationToken);

                if (targetCostRecord == null)
                {
                    targetCostRecord = new ItemWarehouseCost
                    {
                        BranchId = doc.BranchId,
                        WarehouseId = targetWhId,
                        ItemId = line.ItemId,
                        CurrentQuantity = 0m,
                        TotalCost = 0m,
                        MovingAverageCost = unitCost,
                        LastUpdatedDate = doc.DocumentDate,
                        LastDocumentId = doc.Id,
                        CreatedAt = DateTime.UtcNow
                    };
                    _context.ItemWarehouseCosts.Add(targetCostRecord);
                }

                {
                    decimal preQty = targetCostRecord.CurrentQuantity;
                    decimal preTotal = targetCostRecord.TotalCost;
                    decimal preAvg = targetCostRecord.MovingAverageCost;

                    decimal postQty = preQty + baseQty;
                    decimal postTotal = preTotal + transferTotalCost;
                    decimal postAvg = postQty > 0 ? Math.Round(postTotal / postQty, 4) : unitCost;

                    targetCostRecord.CurrentQuantity = postQty;
                    targetCostRecord.TotalCost = postTotal;
                    targetCostRecord.MovingAverageCost = postAvg;
                    targetCostRecord.LastUpdatedDate = doc.DocumentDate;
                    targetCostRecord.LastDocumentId = doc.Id;
                    targetCostRecord.UpdatedAt = DateTime.UtcNow;

                    _context.ItemCostHistories.Add(new ItemCostHistory
                    {
                        BranchId = doc.BranchId,
                        WarehouseId = targetWhId,
                        ItemId = line.ItemId,
                        DocumentHeaderId = doc.Id,
                        DocumentLineId = line.Id > 0 ? line.Id : null,
                        MovementType = CostMovementType.TransferIn,
                        MovementDate = doc.DocumentDate,
                        Quantity = baseQty,
                        UnitCost = unitCost,
                        TotalCost = transferTotalCost,
                        PreQuantity = preQty,
                        PreTotalCost = preTotal,
                        PreAverageCost = preAvg,
                        PostQuantity = postQty,
                        PostTotalCost = postTotal,
                        PostAverageCost = postAvg,
                        Notes = $"تحويل وارد من مستودع رقم ({sourceWhId})",
                        CreatedAt = DateTime.UtcNow
                    });
                }
            }

            await _context.SaveChangesAsync(cancellationToken);
            return (true, "تم ترحيل تكلفة التحويل المخزني بنجاح.");
        }

        public async Task<(bool CanModify, string? ErrorMessage)> ValidatePurchaseQuantityReductionAsync(
            int purchaseInvoiceId,
            int itemId,
            int warehouseId,
            decimal newQuantityBase,
            CancellationToken cancellationToken = default)
        {
            var invoice = await _context.DocumentHeaders
                .Include(h => h.Lines)
                .FirstOrDefaultAsync(h => h.Id == purchaseInvoiceId, cancellationToken);

            if (invoice == null)
                return (false, "فاتورة الشراء غير موجودة.");

            var line = invoice.Lines.FirstOrDefault(l => l.ItemId == itemId && (l.WarehouseId ?? invoice.WarehouseId) == warehouseId);
            if (line == null)
                return (true, null);

            decimal currentLineQtyBase = line.Quantity * (line.ConversionRate > 0 ? line.ConversionRate : 1.0m);
            if (newQuantityBase >= currentLineQtyBase)
            {
                return (true, null); // Increasing quantity is fine
            }

            decimal reductionAmount = currentLineQtyBase - newQuantityBase;

            // Check current on-hand stock for this item in this warehouse
            var costRecord = await _context.ItemWarehouseCosts
                .AsNoTracking()
                .FirstOrDefaultAsync(c => c.ItemId == itemId && c.WarehouseId == warehouseId && c.BranchId == invoice.BranchId, cancellationToken);

            decimal currentOnHand = costRecord?.CurrentQuantity ?? 0m;

            if (currentOnHand < reductionAmount)
            {
                return (false, $"لا يمكن تقليل كمية الصنف بمقدار ({reductionAmount}) لأن الرصيد الحالي المتوفر في المخزن هو ({currentOnHand}) فقط، وتقليل الكمية سيؤدي إلى رصيد سالب بسبب صرف أو بيع أجزاء من هذه الشحنة.");
            }

            return (true, null);
        }

        public async Task<(bool Success, string Message, CostRecalculationSummaryDto? Summary)> RecalculateCostsAfterPurchaseModificationAsync(
            int purchaseInvoiceId,
            string userId,
            CancellationToken cancellationToken = default)
        {
            var purchaseDoc = await _context.DocumentHeaders
                .Include(h => h.Lines).ThenInclude(l => l.Item)
                .Include(h => h.Adjustments)
                .Include(h => h.TransactionType)
                .FirstOrDefaultAsync(h => h.Id == purchaseInvoiceId, cancellationToken);

            if (purchaseDoc == null)
                return (false, "فاتورة الشراء غير موجودة.", null);

            // Recompute acquisition cost of the modified document itself only if it is a posted inbound document
            if (purchaseDoc.Status == DocumentStatus.Posted && GetMovementSortPriority(purchaseDoc) == 0)
            {
                await ComputeReceiptLineAcquisitionCostsAsync(purchaseDoc, cancellationToken);
            }

            // Determine earliest affected date (handles document date edits)
            var earliestExistingDate = await _context.ItemCostHistories
                .IgnoreQueryFilters()
                .Where(h => h.DocumentHeaderId == purchaseDoc.Id)
                .Select(h => (DateTime?)h.MovementDate)
                .MinAsync(cancellationToken);

            DateTime fromDate = purchaseDoc.DocumentDate.Date;
            if (earliestExistingDate.HasValue && earliestExistingDate.Value.Date < fromDate)
            {
                fromDate = earliestExistingDate.Value.Date;
            }

            // Remove any stale histories directly tied to this document (e.g., if unposted or lines removed)
            var staleDocHistories = await _context.ItemCostHistories
                .IgnoreQueryFilters()
                .Where(h => h.DocumentHeaderId == purchaseDoc.Id)
                .ToListAsync(cancellationToken);
            if (staleDocHistories.Count > 0)
            {
                _context.ItemCostHistories.RemoveRange(staleDocHistories);
            }

            string batchNumber = $"RECALC-{DateTime.UtcNow:yyyyMMddHHmmss}-{purchaseDoc.Id}";
            var summary = new CostRecalculationSummaryDto
            {
                BatchNumber = batchNumber,
                SourcePurchaseInvoiceId = purchaseDoc.Id,
                SourcePurchaseInvoiceNumber = purchaseDoc.DocumentNumber
            };

            decimal totalOpenCogsDiff = 0m;
            decimal totalClosedCogsDiff = 0m;
            int affectedSalesCount = 0;
            int affectedTransfersCount = 0;

            // For each item in the modified document
            var distinctItemWhPairs = purchaseDoc.Lines
                .Where(l => l.Item == null || !l.Item.IsService)
                .Select(l => new { l.ItemId, WarehouseId = l.WarehouseId ?? purchaseDoc.WarehouseId ?? purchaseDoc.TransactionType?.DefaultWarehouseId ?? 0 })
                .Where(x => x.WarehouseId > 0)
                .Distinct()
                .ToList();

            foreach (var pair in distinctItemWhPairs)
            {
                int itemId = pair.ItemId;
                int whId = pair.WarehouseId;

                // Load all posted documents affecting this item in this warehouse from fromDate onwards
                var candidateDocs = await _context.DocumentHeaders
                    .IgnoreQueryFilters()
                    .Include(h => h.Lines).ThenInclude(l => l.Item)
                    .Include(h => h.TransactionType)
                    .Where(h => h.BranchId == purchaseDoc.BranchId &&
                                h.Status == DocumentStatus.Posted &&
                                h.DocumentDate >= fromDate &&
                                h.Lines.Any(l => l.ItemId == itemId))
                    .ToListAsync(cancellationToken);

                var affectedDocs = candidateDocs
                    .Where(h => h.Lines.Any(l => l.ItemId == itemId && (l.WarehouseId ?? h.WarehouseId ?? h.TransactionType?.DefaultWarehouseId ?? 0) == whId))
                    .OrderBy(h => h.DocumentDate.Date)
                    .ThenBy(GetMovementSortPriority)
                    .ThenBy(h => h.Id)
                    .ToList();

                // Load initial state before fromDate
                var priorHistories = await _context.ItemCostHistories
                    .IgnoreQueryFilters()
                    .AsNoTracking()
                    .Where(h => h.ItemId == itemId && h.WarehouseId == whId && h.BranchId == purchaseDoc.BranchId && h.MovementDate < fromDate)
                    .ToListAsync(cancellationToken);

                var lastHistoryBefore = priorHistories
                    .OrderByDescending(h => h.MovementDate.Date)
                    .ThenByDescending(GetHistorySortPriority)
                    .ThenByDescending(h => h.DocumentHeaderId)
                    .ThenByDescending(h => h.Id)
                    .FirstOrDefault();

                // Remove all existing histories for this item/warehouse from fromDate onwards so they are rebuilt cleanly without duplicates
                var historiesToRebuild = await _context.ItemCostHistories
                    .IgnoreQueryFilters()
                    .Where(h => h.ItemId == itemId && h.WarehouseId == whId && h.BranchId == purchaseDoc.BranchId && h.MovementDate >= fromDate)
                    .ToListAsync(cancellationToken);
                if (historiesToRebuild.Count > 0)
                {
                    _context.ItemCostHistories.RemoveRange(historiesToRebuild);
                }

                decimal runningQty = lastHistoryBefore?.PostQuantity ?? 0m;
                decimal runningTotalCost = lastHistoryBefore?.PostTotalCost ?? 0m;
                decimal runningAvgCost = lastHistoryBefore?.PostAverageCost ?? 0m;

                foreach (var doc in affectedDocs)
                {
                    var linesForItem = doc.Lines.Where(l => l.ItemId == itemId && (l.WarehouseId ?? doc.WarehouseId ?? doc.TransactionType?.DefaultWarehouseId) == whId).ToList();

                    bool isDocClosedPeriod = !(await _fiscalPeriodService.ValidateDatePeriodAsync(doc.DocumentDate)).IsAllowed;
                    var eff = doc.InventoryEffect != InventoryEffect.None
                        ? doc.InventoryEffect
                        : (doc.TransactionType?.InventoryEffect ?? InventoryEffect.None);
                    bool isSalesReturn = doc.TransactionType?.Module == TransactionModule.Sales && doc.TransactionType.BaseNature == DocumentBaseNature.Return;

                    if (eff == InventoryEffect.ReceiveStock || isSalesReturn)
                    {
                        // Inbound movement
                        foreach (var l in linesForItem)
                        {
                            decimal conv = l.ConversionRate > 0 ? l.ConversionRate : 1.0m;
                            decimal qtyBase = l.Quantity * conv;
                            if (qtyBase <= 0) continue;

                            decimal lineCost = l.TotalCost > 0
                                ? l.TotalCost
                                : Math.Round(((l.Quantity * l.UnitPrice) - l.DiscountAmount) * (doc.ExchangeRate > 0 ? doc.ExchangeRate : 1.0m), 4);
                            decimal unitCost = qtyBase > 0 ? Math.Round(lineCost / qtyBase, 4) : 0m;

                            decimal preQty = runningQty;
                            decimal preTotal = runningTotalCost;
                            decimal preAvg = runningAvgCost;

                            runningQty += qtyBase;
                            runningTotalCost += lineCost;
                            runningAvgCost = runningQty > 0 ? Math.Round(runningTotalCost / runningQty, 4) : unitCost;

                            _context.ItemCostHistories.Add(new ItemCostHistory
                            {
                                BranchId = doc.BranchId,
                                WarehouseId = whId,
                                ItemId = itemId,
                                DocumentHeaderId = doc.Id,
                                DocumentLineId = l.Id > 0 ? l.Id : null,
                                MovementType = isSalesReturn ? CostMovementType.SalesReturn : CostMovementType.Purchase,
                                MovementDate = doc.DocumentDate,
                                Quantity = qtyBase,
                                UnitCost = unitCost,
                                TotalCost = lineCost,
                                PreQuantity = preQty,
                                PreTotalCost = preTotal,
                                PreAverageCost = preAvg,
                                PostQuantity = runningQty,
                                PostTotalCost = runningTotalCost,
                                PostAverageCost = runningAvgCost,
                                Notes = $"استلام مخزني مستند ({doc.DocumentNumber})",
                                CreatedAt = DateTime.UtcNow
                            });
                        }
                    }
                    else if (eff == InventoryEffect.IssueStock)
                    {
                        // Outbound movement (Sales Invoice or Purchase Return)
                        bool isSales = doc.TransactionType?.Module == TransactionModule.Sales;
                        if (isSales) affectedSalesCount++;

                        foreach (var l in linesForItem)
                        {
                            decimal conv = l.ConversionRate > 0 ? l.ConversionRate : 1.0m;
                            decimal qtyBase = l.Quantity * conv;
                            if (qtyBase <= 0) continue;

                            decimal origUnitCost = l.UnitCost;
                            decimal origTotalCost = l.TotalCost;

                            decimal newUnitCost = runningAvgCost;
                            decimal newTotalCost = Math.Round(qtyBase * newUnitCost, 4);
                            decimal diff = newTotalCost - origTotalCost;

                            decimal preQty = runningQty;
                            decimal preTotal = runningTotalCost;
                            decimal preAvg = runningAvgCost;

                            l.UnitCost = newUnitCost;
                            l.TotalCost = newTotalCost;

                            runningQty = Math.Max(0m, runningQty - qtyBase);
                            runningTotalCost = Math.Max(0m, runningTotalCost - newTotalCost);

                            _context.ItemCostHistories.Add(new ItemCostHistory
                            {
                                BranchId = doc.BranchId,
                                WarehouseId = whId,
                                ItemId = itemId,
                                DocumentHeaderId = doc.Id,
                                DocumentLineId = l.Id > 0 ? l.Id : null,
                                MovementType = isSales ? CostMovementType.SalesIssue : CostMovementType.PurchaseReturn,
                                MovementDate = doc.DocumentDate,
                                Quantity = qtyBase,
                                UnitCost = newUnitCost,
                                TotalCost = newTotalCost,
                                PreQuantity = preQty,
                                PreTotalCost = preTotal,
                                PreAverageCost = preAvg,
                                PostQuantity = runningQty,
                                PostTotalCost = runningTotalCost,
                                PostAverageCost = runningAvgCost,
                                Notes = $"صرف مخزني مستند ({doc.DocumentNumber})",
                                CreatedAt = DateTime.UtcNow
                            });

                            if (Math.Abs(diff) > 0.0001m)
                            {
                                var adjRecord = new CostAdjustmentRecord
                                {
                                    BatchNumber = batchNumber,
                                    BranchId = doc.BranchId,
                                    WarehouseId = whId,
                                    ItemId = itemId,
                                    SourceDocumentHeaderId = purchaseDoc.Id,
                                    AffectedDocumentHeaderId = doc.Id,
                                    AffectedDocumentLineId = l.Id,
                                    AffectedMovementType = isSales ? CostMovementType.SalesIssue : CostMovementType.PurchaseReturn,
                                    MovementDate = doc.DocumentDate,
                                    OriginalUnitCost = origUnitCost,
                                    RecalculatedUnitCost = newUnitCost,
                                    OriginalTotalCost = origTotalCost,
                                    RecalculatedTotalCost = newTotalCost,
                                    CostDifference = diff,
                                    EffectiveDate = DateTime.Today,
                                    IsClosedPeriod = isDocClosedPeriod,
                                    Reason = $"إعادة احتساب تكلفة بعد تعديل فاتورة شراء رقم {purchaseDoc.DocumentNumber}",
                                    CreatedByUserId = userId,
                                    CreatedAt = DateTime.UtcNow
                                };
                                _context.CostAdjustmentRecords.Add(adjRecord);

                                if (isDocClosedPeriod)
                                {
                                    totalClosedCogsDiff += diff;
                                }
                                else
                                {
                                    totalOpenCogsDiff += diff;
                                }

                                summary.Records.Add(new CostAdjustmentRecordDto
                                {
                                    BatchNumber = batchNumber,
                                    BranchId = doc.BranchId,
                                    WarehouseId = whId,
                                    ItemId = itemId,
                                    SourceDocumentHeaderId = purchaseDoc.Id,
                                    SourceDocumentNumber = purchaseDoc.DocumentNumber,
                                    AffectedDocumentHeaderId = doc.Id,
                                    AffectedDocumentNumber = doc.DocumentNumber,
                                    AffectedMovementType = adjRecord.AffectedMovementType,
                                    MovementDate = doc.DocumentDate,
                                    OriginalUnitCost = origUnitCost,
                                    RecalculatedUnitCost = newUnitCost,
                                    OriginalTotalCost = origTotalCost,
                                    RecalculatedTotalCost = newTotalCost,
                                    CostDifference = diff,
                                    EffectiveDate = DateTime.Today,
                                    IsClosedPeriod = isDocClosedPeriod,
                                    Reason = adjRecord.Reason,
                                    CreatedAt = DateTime.UtcNow
                                });
                            }
                        }
                    }
                    else if (doc.TransactionType?.BaseNature == DocumentBaseNature.Transfer)
                    {
                        affectedTransfersCount++;
                        // Transfer out from this warehouse
                        foreach (var l in linesForItem)
                        {
                            decimal conv = l.ConversionRate > 0 ? l.ConversionRate : 1.0m;
                            decimal qtyBase = l.Quantity * conv;
                            if (qtyBase <= 0) continue;

                            decimal newUnitCost = runningAvgCost;
                            decimal newTotalCost = Math.Round(qtyBase * newUnitCost, 4);

                            decimal preQty = runningQty;
                            decimal preTotal = runningTotalCost;
                            decimal preAvg = runningAvgCost;

                            l.UnitCost = newUnitCost;
                            l.TotalCost = newTotalCost;

                            runningQty = Math.Max(0m, runningQty - qtyBase);
                            runningTotalCost = Math.Max(0m, runningTotalCost - newTotalCost);

                            _context.ItemCostHistories.Add(new ItemCostHistory
                            {
                                BranchId = doc.BranchId,
                                WarehouseId = whId,
                                ItemId = itemId,
                                DocumentHeaderId = doc.Id,
                                DocumentLineId = l.Id > 0 ? l.Id : null,
                                MovementType = CostMovementType.TransferOut,
                                MovementDate = doc.DocumentDate,
                                Quantity = qtyBase,
                                UnitCost = newUnitCost,
                                TotalCost = newTotalCost,
                                PreQuantity = preQty,
                                PreTotalCost = preTotal,
                                PreAverageCost = preAvg,
                                PostQuantity = runningQty,
                                PostTotalCost = runningTotalCost,
                                PostAverageCost = runningAvgCost,
                                Notes = $"تحويل مخزني صادر مستند ({doc.DocumentNumber})",
                                CreatedAt = DateTime.UtcNow
                            });
                        }
                    }
                }

                // Update or create final ItemWarehouseCost
                var costRecord = await _context.ItemWarehouseCosts
                    .FirstOrDefaultAsync(c => c.ItemId == itemId && c.WarehouseId == whId && c.BranchId == purchaseDoc.BranchId, cancellationToken);

                if (costRecord == null)
                {
                    costRecord = new ItemWarehouseCost
                    {
                        BranchId = purchaseDoc.BranchId,
                        WarehouseId = whId,
                        ItemId = itemId,
                        CurrentQuantity = runningQty,
                        TotalCost = runningTotalCost,
                        MovingAverageCost = runningAvgCost,
                        LastUpdatedDate = DateTime.UtcNow,
                        LastDocumentId = affectedDocs.LastOrDefault()?.Id ?? purchaseDoc.Id,
                        CreatedAt = DateTime.UtcNow
                    };
                    _context.ItemWarehouseCosts.Add(costRecord);
                }
                else
                {
                    costRecord.CurrentQuantity = runningQty;
                    costRecord.TotalCost = runningTotalCost;
                    costRecord.MovingAverageCost = runningAvgCost;
                    costRecord.LastUpdatedDate = DateTime.UtcNow;
                    costRecord.UpdatedAt = DateTime.UtcNow;
                }
            }

            // Post Accounting Adjustments
            int? openJeId = null;
            string? openJeNum = null;
            if (Math.Abs(totalOpenCogsDiff) > 0.0001m)
            {
                var jeRes = await CreateCostAdjustmentJournalEntryAsync(
                    purchaseDoc.BranchId, purchaseDoc.FiscalYearId, DateTime.Today,
                    totalOpenCogsDiff, $"تسوية فروق تكلفة بضاعة مباعة ناتجة عن تعديل فاتورة شراء رقم {purchaseDoc.DocumentNumber}",
                    userId, cancellationToken);

                if (jeRes.Success)
                {
                    openJeId = jeRes.JournalEntryId;
                    openJeNum = jeRes.JournalEntryNumber;
                }
            }

            int? closedJeId = null;
            string? closedJeNum = null;
            if (Math.Abs(totalClosedCogsDiff) > 0.0001m)
            {
                // Must be applied in the first open date
                DateTime adjustmentDate = DateTime.Today;
                var (isTodayAllowed, _) = await _fiscalPeriodService.ValidateDatePeriodAsync(adjustmentDate);
                if (!isTodayAllowed)
                {
                    var firstOpenPeriod = await _context.FiscalPeriods
                        .Where(p => p.FiscalYearId == purchaseDoc.FiscalYearId && !p.IsClosed && p.StartDate > purchaseDoc.DocumentDate)
                        .OrderBy(p => p.StartDate)
                        .FirstOrDefaultAsync(cancellationToken);

                    if (firstOpenPeriod != null)
                    {
                        adjustmentDate = firstOpenPeriod.StartDate;
                    }
                    else
                    {
                        adjustmentDate = purchaseDoc.DocumentDate;
                    }
                }

                var jeRes = await CreateCostAdjustmentJournalEntryAsync(
                    purchaseDoc.BranchId, purchaseDoc.FiscalYearId, adjustmentDate,
                    totalClosedCogsDiff, $"تسوية فروق تكلفة فترات سابقة مغلقة ناتجة عن تعديل فاتورة شراء رقم {purchaseDoc.DocumentNumber}",
                    userId, cancellationToken);

                if (jeRes.Success)
                {
                    closedJeId = jeRes.JournalEntryId;
                    closedJeNum = jeRes.JournalEntryNumber;
                }
            }

            // Link created JVs to adjustment records
            foreach (var rec in _context.CostAdjustmentRecords.Local.Where(r => r.BatchNumber == batchNumber))
            {
                rec.AdjustmentJournalEntryId = rec.IsClosedPeriod ? closedJeId : openJeId;
            }

            await _context.SaveChangesAsync(cancellationToken);

            summary.AffectedItemsCount = distinctItemWhPairs.Count;
            summary.AffectedSalesInvoicesCount = affectedSalesCount;
            summary.AffectedTransfersCount = affectedTransfersCount;
            summary.TotalCogsDifference = totalOpenCogsDiff + totalClosedCogsDiff;
            summary.OpenPeriodJournalEntryId = openJeId;
            summary.OpenPeriodJournalEntryNumber = openJeNum;
            summary.ClosedPeriodAdjustmentJournalEntryId = closedJeId;
            summary.ClosedPeriodAdjustmentJournalEntryNumber = closedJeNum;

            await _audit.LogCreateAsync(
                screenCode: "COST_RECALC",
                screenName: "إعادة احتساب تكلفة المخزون",
                moduleName: "المخازن",
                entityName: "CostAdjustmentRecord",
                entityId: batchNumber,
                newValues: new
                {
                    batchNumber,
                    SourcePurchaseInvoice = purchaseDoc.DocumentNumber,
                    summary.AffectedItemsCount,
                    summary.TotalCogsDifference,
                    openJeNum,
                    closedJeNum
                },
                description: $"تنفيذ إعادة احتساب التكلفة بعد تعديل فاتورة شراء {purchaseDoc.DocumentNumber} بدفعة {batchNumber}"
            );

            return (true, "تمت إعادة احتساب التكلفة بنجاح وتوليد قيود التسوية المطلوبة.", summary);
        }

        public async Task<(bool Success, string Message, CostRecalculationSummaryDto? Summary)> RecalculateItemMovingAverageAsync(
            int itemId,
            int warehouseId,
            int branchId,
            string userId,
            CancellationToken cancellationToken = default)
        {
            if (itemId <= 0 || warehouseId <= 0 || branchId <= 0)
                return (false, "يرجى تحديد الصنف والمخزن والفرع بشكل صحيح.", null);

            var item = await _context.Items.AsNoTracking().FirstOrDefaultAsync(i => i.Id == itemId, cancellationToken);
            if (item == null || item.IsService)
                return (false, "الصنف غير موجود أو صنف خدمي لا يخضع لتكلفة المخزون.", null);

            var docs = (await _context.DocumentHeaders
                .IgnoreQueryFilters()
                .Include(d => d.TransactionType)
                .Include(d => d.Lines)
                .Where(d => d.BranchId == branchId &&
                            d.Status == DocumentStatus.Posted &&
                            d.Lines.Any(l => l.ItemId == itemId && (l.WarehouseId ?? d.WarehouseId ?? (d.TransactionType != null ? d.TransactionType.DefaultWarehouseId : null)) == warehouseId))
                .ToListAsync(cancellationToken))
                .OrderBy(d => d.DocumentDate.Date)
                .ThenBy(GetMovementSortPriority)
                .ThenBy(d => d.Id)
                .ToList();

            if (!docs.Any())
                return (false, "لا توجد حركات مرحلة لهذا الصنف في المخزن المحدد.", null);

            // Rebuild ItemCostHistories cleanly from scratch for this item/warehouse/branch to eliminate any duplicate/out-of-order entries
            var existingHistories = await _context.ItemCostHistories
                .IgnoreQueryFilters()
                .Where(h => h.ItemId == itemId && h.WarehouseId == warehouseId && h.BranchId == branchId)
                .ToListAsync(cancellationToken);
            if (existingHistories.Count > 0)
            {
                _context.ItemCostHistories.RemoveRange(existingHistories);
            }

            string batchNumber = $"RECALC-ITEM-{DateTime.UtcNow:yyyyMMddHHmmss}-{Guid.NewGuid().ToString("N")[..4].ToUpper()}";
            var summary = new CostRecalculationSummaryDto
            {
                BatchNumber = batchNumber,
                AffectedItemsCount = 1
            };

            decimal runningQty = 0m;
            decimal runningTotalCost = 0m;
            decimal runningAvgCost = 0m;
            decimal totalOpenCogsDiff = 0m;
            decimal totalClosedCogsDiff = 0m;
            int affectedSalesCount = 0;
            int affectedTransfersCount = 0;
            int? lastFiscalYearId = docs.Last().FiscalYearId;

            foreach (var doc in docs)
            {
                var linesForItem = doc.Lines
                    .Where(l => l.ItemId == itemId && (l.WarehouseId ?? doc.WarehouseId ?? doc.TransactionType?.DefaultWarehouseId) == warehouseId)
                    .ToList();

                var eff = doc.InventoryEffect != InventoryEffect.None
                    ? doc.InventoryEffect
                    : (doc.TransactionType?.InventoryEffect ?? InventoryEffect.None);
                bool isSalesReturn = doc.TransactionType?.Module == TransactionModule.Sales && doc.TransactionType.BaseNature == DocumentBaseNature.Return;
                bool isTransfer = doc.TransactionType?.BaseNature == DocumentBaseNature.Transfer;

                if (eff == InventoryEffect.ReceiveStock || isSalesReturn)
                {
                    foreach (var l in linesForItem)
                    {
                        decimal conv = l.ConversionRate > 0 ? l.ConversionRate : 1.0m;
                        decimal qtyBase = l.Quantity * conv;
                        if (qtyBase <= 0) continue;

                        decimal lineCost = l.TotalCost > 0
                            ? l.TotalCost
                            : Math.Round(((l.Quantity * l.UnitPrice) - l.DiscountAmount) * (doc.ExchangeRate > 0 ? doc.ExchangeRate : 1.0m), 4);
                        decimal unitCost = qtyBase > 0 ? Math.Round(lineCost / qtyBase, 4) : 0m;

                        decimal preQty = runningQty;
                        decimal preTotal = runningTotalCost;
                        decimal preAvg = runningAvgCost;

                        runningQty += qtyBase;
                        runningTotalCost += lineCost;
                        runningAvgCost = runningQty > 0 ? Math.Round(runningTotalCost / runningQty, 4) : unitCost;

                        _context.ItemCostHistories.Add(new ItemCostHistory
                        {
                            BranchId = doc.BranchId,
                            WarehouseId = warehouseId,
                            ItemId = itemId,
                            DocumentHeaderId = doc.Id,
                            DocumentLineId = l.Id > 0 ? l.Id : null,
                            MovementType = isSalesReturn ? CostMovementType.SalesReturn : CostMovementType.Purchase,
                            MovementDate = doc.DocumentDate,
                            Quantity = qtyBase,
                            UnitCost = unitCost,
                            TotalCost = lineCost,
                            PreQuantity = preQty,
                            PreTotalCost = preTotal,
                            PreAverageCost = preAvg,
                            PostQuantity = runningQty,
                            PostTotalCost = runningTotalCost,
                            PostAverageCost = runningAvgCost,
                            Notes = $"استلام مخزني مستند ({doc.DocumentNumber})",
                            CreatedAt = DateTime.UtcNow
                        });
                    }
                }
                else if (eff == InventoryEffect.IssueStock)
                {
                    bool isSales = doc.TransactionType?.Module == TransactionModule.Sales;
                    if (isSales) affectedSalesCount++;
                    if (isTransfer) affectedTransfersCount++;

                    bool isDocClosedPeriod = !(await _fiscalPeriodService.ValidateDatePeriodAsync(doc.DocumentDate)).IsAllowed;

                    foreach (var l in linesForItem)
                    {
                        decimal conv = l.ConversionRate > 0 ? l.ConversionRate : 1.0m;
                        decimal qtyBase = l.Quantity * conv;
                        if (qtyBase <= 0) continue;

                        decimal origUnitCost = l.UnitCost;
                        decimal origTotalCost = l.TotalCost;

                        decimal newUnitCost = runningAvgCost;
                        decimal newTotalCost = Math.Round(qtyBase * newUnitCost, 4);
                        decimal diff = newTotalCost - origTotalCost;

                        decimal preQty = runningQty;
                        decimal preTotal = runningTotalCost;
                        decimal preAvg = runningAvgCost;

                        l.UnitCost = newUnitCost;
                        l.TotalCost = newTotalCost;

                        runningQty = Math.Max(0m, runningQty - qtyBase);
                        runningTotalCost = Math.Max(0m, runningTotalCost - newTotalCost);

                        _context.ItemCostHistories.Add(new ItemCostHistory
                        {
                            BranchId = doc.BranchId,
                            WarehouseId = warehouseId,
                            ItemId = itemId,
                            DocumentHeaderId = doc.Id,
                            DocumentLineId = l.Id > 0 ? l.Id : null,
                            MovementType = isTransfer ? CostMovementType.TransferOut : (isSales ? CostMovementType.SalesIssue : CostMovementType.PurchaseReturn),
                            MovementDate = doc.DocumentDate,
                            Quantity = qtyBase,
                            UnitCost = newUnitCost,
                            TotalCost = newTotalCost,
                            PreQuantity = preQty,
                            PreTotalCost = preTotal,
                            PreAverageCost = preAvg,
                            PostQuantity = runningQty,
                            PostTotalCost = runningTotalCost,
                            PostAverageCost = runningAvgCost,
                            Notes = isTransfer ? $"تحويل مخزني صادر مستند ({doc.DocumentNumber})" : $"صرف مخزني مستند ({doc.DocumentNumber})",
                            CreatedAt = DateTime.UtcNow
                        });

                        if (!isTransfer && Math.Abs(diff) > 0.0001m)
                        {
                            var adjRecord = new CostAdjustmentRecord
                            {
                                BatchNumber = batchNumber,
                                BranchId = doc.BranchId,
                                WarehouseId = warehouseId,
                                ItemId = itemId,
                                SourceDocumentHeaderId = doc.Id,
                                AffectedDocumentHeaderId = doc.Id,
                                AffectedDocumentLineId = l.Id,
                                AffectedMovementType = isSales ? CostMovementType.SalesIssue : CostMovementType.PurchaseReturn,
                                MovementDate = doc.DocumentDate,
                                OriginalUnitCost = origUnitCost,
                                RecalculatedUnitCost = newUnitCost,
                                OriginalTotalCost = origTotalCost,
                                RecalculatedTotalCost = newTotalCost,
                                CostDifference = diff,
                                EffectiveDate = DateTime.Today,
                                IsClosedPeriod = isDocClosedPeriod,
                                Reason = $"إعادة احتساب متوسط التكلفة للصنف ({item.Code}) في المستند {doc.DocumentNumber}",
                                CreatedByUserId = userId,
                                CreatedAt = DateTime.UtcNow
                            };
                            _context.CostAdjustmentRecords.Add(adjRecord);

                            if (isDocClosedPeriod)
                                totalClosedCogsDiff += diff;
                            else
                                totalOpenCogsDiff += diff;

                            summary.Records.Add(new CostAdjustmentRecordDto
                            {
                                BatchNumber = batchNumber,
                                BranchId = doc.BranchId,
                                WarehouseId = warehouseId,
                                ItemId = itemId,
                                SourceDocumentHeaderId = doc.Id,
                                SourceDocumentNumber = doc.DocumentNumber,
                                AffectedDocumentHeaderId = doc.Id,
                                AffectedDocumentNumber = doc.DocumentNumber,
                                AffectedMovementType = adjRecord.AffectedMovementType,
                                MovementDate = doc.DocumentDate,
                                OriginalUnitCost = origUnitCost,
                                RecalculatedUnitCost = newUnitCost,
                                OriginalTotalCost = origTotalCost,
                                RecalculatedTotalCost = newTotalCost,
                                CostDifference = diff,
                                EffectiveDate = DateTime.Today,
                                IsClosedPeriod = isDocClosedPeriod,
                                Reason = adjRecord.Reason,
                                CreatedAt = DateTime.UtcNow
                            });
                        }
                    }
                }
            }

            var costRecord = await _context.ItemWarehouseCosts
                .FirstOrDefaultAsync(c => c.ItemId == itemId && c.WarehouseId == warehouseId && c.BranchId == branchId, cancellationToken);
            if (costRecord != null)
            {
                costRecord.CurrentQuantity = runningQty;
                costRecord.TotalCost = runningTotalCost;
                costRecord.MovingAverageCost = runningAvgCost;
                costRecord.LastUpdatedDate = DateTime.UtcNow;
                costRecord.UpdatedAt = DateTime.UtcNow;
            }

            int fyId = lastFiscalYearId ?? await _context.FiscalYears.Where(f => f.IsActive && !f.IsClosed).Select(f => f.Id).FirstOrDefaultAsync(cancellationToken);

            int? openJeId = null;
            string? openJeNum = null;
            if (Math.Abs(totalOpenCogsDiff) > 0.0001m && fyId > 0)
            {
                var jeRes = await CreateCostAdjustmentJournalEntryAsync(
                    branchId, fyId, DateTime.Today,
                    totalOpenCogsDiff, $"قيد تسوية فروق تكلفة بضاعة مباعة بعد إعادة احتساب متوسط تكلفة الصنف ({item.Code})",
                    userId, cancellationToken);
                if (jeRes.Success)
                {
                    openJeId = jeRes.JournalEntryId;
                    openJeNum = jeRes.JournalEntryNumber;
                }
            }

            int? closedJeId = null;
            string? closedJeNum = null;
            if (Math.Abs(totalClosedCogsDiff) > 0.0001m && fyId > 0)
            {
                DateTime adjustmentDate = DateTime.Today;
                var (isTodayAllowed, _) = await _fiscalPeriodService.ValidateDatePeriodAsync(adjustmentDate);
                if (!isTodayAllowed)
                {
                    var firstOpenPeriod = await _context.FiscalPeriods
                        .Where(p => p.FiscalYearId == fyId && !p.IsClosed)
                        .OrderBy(p => p.StartDate)
                        .FirstOrDefaultAsync(cancellationToken);
                    if (firstOpenPeriod != null)
                        adjustmentDate = firstOpenPeriod.StartDate;
                }

                var jeRes = await CreateCostAdjustmentJournalEntryAsync(
                    branchId, fyId, adjustmentDate,
                    totalClosedCogsDiff, $"قيد تسوية فروق تكلفة فترات سابقة بعد إعادة احتساب متوسط تكلفة الصنف ({item.Code})",
                    userId, cancellationToken);
                if (jeRes.Success)
                {
                    closedJeId = jeRes.JournalEntryId;
                    closedJeNum = jeRes.JournalEntryNumber;
                }
            }

            foreach (var rec in _context.CostAdjustmentRecords.Local.Where(r => r.BatchNumber == batchNumber))
            {
                rec.AdjustmentJournalEntryId = rec.IsClosedPeriod ? closedJeId : openJeId;
            }

            await _context.SaveChangesAsync(cancellationToken);

            summary.AffectedSalesInvoicesCount = affectedSalesCount;
            summary.AffectedTransfersCount = affectedTransfersCount;
            summary.TotalCogsDifference = totalOpenCogsDiff + totalClosedCogsDiff;
            summary.OpenPeriodJournalEntryId = openJeId;
            summary.OpenPeriodJournalEntryNumber = openJeNum;
            summary.ClosedPeriodAdjustmentJournalEntryId = closedJeId;
            summary.ClosedPeriodAdjustmentJournalEntryNumber = closedJeNum;

            await _audit.LogCreateAsync(
                screenCode: "COST_RECALC",
                screenName: "إعادة احتساب متوسط التكلفة للصنف",
                moduleName: "المخازن",
                entityName: "CostAdjustmentRecord",
                entityId: batchNumber,
                newValues: new
                {
                    batchNumber,
                    ItemCode = item.Code,
                    summary.AffectedSalesInvoicesCount,
                    summary.TotalCogsDifference,
                    openJeNum,
                    closedJeNum
                },
                description: $"إعادة احتساب متوسط التكلفة للصنف ({item.Code})، فارق التكلفة: {summary.TotalCogsDifference:N2}");

            string jeInfo = !string.IsNullOrEmpty(openJeNum) ? $" — قيد تسوية: {openJeNum}" : "";
            if (!string.IsNullOrEmpty(closedJeNum)) jeInfo += $" — قيد فترة سابقة: {closedJeNum}";

            return (true, $"تمت إعادة احتساب متوسط التكلفة للصنف ({item.Code}) بنجاح. المتوسط الجديد: {runningAvgCost:N4}، فارق التكلفة: {summary.TotalCogsDifference:N2}{jeInfo}", summary);
        }

        public async Task<(bool Success, string Message, CostRecalculationSummaryDto? Summary)> RecalculateCompanyMovingAverageAsync(
            int? fiscalYearId,
            int? branchId,
            string userId,
            CancellationToken cancellationToken = default)
        {
            var fy = fiscalYearId.HasValue && fiscalYearId.Value > 0
                ? await _context.FiscalYears.AsNoTracking().FirstOrDefaultAsync(f => f.Id == fiscalYearId.Value, cancellationToken)
                : await _context.FiscalYears.AsNoTracking().Where(f => f.IsActive && !f.IsClosed).OrderByDescending(f => f.StartDate).FirstOrDefaultAsync(cancellationToken);

            if (fy == null)
                return (false, "لم يتم العثور على سنة مالية صالحة.", null);

            if (fy.IsClosed)
                return (false, $"السنة المالية ({fy.Name}) مغلقة ولا يمكن تعديل تكلفتها.", null);

            var branchQuery = _context.Branches.AsNoTracking().Where(b => b.IsActive);
            if (branchId.HasValue && branchId.Value > 0)
            {
                branchQuery = branchQuery.Where(b => b.Id == branchId.Value);
            }
            var targetBranchIds = await branchQuery.Select(b => b.Id).ToListAsync(cancellationToken);
            if (!targetBranchIds.Any())
                return (false, "لا توجد فروع نشطة مطابقة.", null);

            var docs = (await _context.DocumentHeaders
                .IgnoreQueryFilters()
                .Include(d => d.TransactionType)
                .Include(d => d.Lines)
                .Where(d => d.FiscalYearId == fy.Id &&
                            targetBranchIds.Contains(d.BranchId) &&
                            d.Status == DocumentStatus.Posted)
                .ToListAsync(cancellationToken))
                .OrderBy(d => d.DocumentDate.Date)
                .ThenBy(GetMovementSortPriority)
                .ThenBy(d => d.Id)
                .ToList();

            if (!docs.Any())
                return (false, $"لا توجد مستندات مرحلة في السنة المالية ({fy.Name}).", null);

            var itemIds = docs.SelectMany(d => d.Lines).Select(l => l.ItemId).Distinct().ToList();
            var itemsMap = await _context.Items.AsNoTracking()
                .Where(i => itemIds.Contains(i.Id) && !i.IsService)
                .ToDictionaryAsync(i => i.Id, cancellationToken);

            var histories = await _context.ItemCostHistories
                .IgnoreQueryFilters()
                .Where(h => targetBranchIds.Contains(h.BranchId) && itemsMap.Keys.Contains(h.ItemId))
                .OrderBy(h => h.MovementDate)
                .ThenBy(h => h.Id)
                .ToListAsync(cancellationToken);

            var costRecords = await _context.ItemWarehouseCosts
                .Where(c => targetBranchIds.Contains(c.BranchId) && itemsMap.Keys.Contains(c.ItemId))
                .ToListAsync(cancellationToken);

            // Build distinct (ItemId, WarehouseId, BranchId) pairs from documents in this FY
            var pairs = new HashSet<(int ItemId, int WarehouseId, int BranchId)>();
            foreach (var doc in docs)
            {
                foreach (var l in doc.Lines)
                {
                    if (!itemsMap.ContainsKey(l.ItemId)) continue;
                    int whId = l.WarehouseId ?? doc.WarehouseId ?? doc.TransactionType?.DefaultWarehouseId ?? 0;
                    if (whId > 0)
                    {
                        pairs.Add((l.ItemId, whId, doc.BranchId));
                    }
                }
            }

            string batchNumber = $"RECALC-ALL-{fy.Year}-{DateTime.UtcNow:yyyyMMddHHmmss}";
            var summary = new CostRecalculationSummaryDto
            {
                BatchNumber = batchNumber,
                AffectedItemsCount = pairs.Count
            };

            var branchOpenDiff = new Dictionary<int, decimal>();
            var branchClosedDiff = new Dictionary<int, decimal>();
            int affectedSalesCount = 0;
            int affectedTransfersCount = 0;
            var periodCache = new Dictionary<DateTime, bool>();

            async Task<bool> IsClosedPeriodDateAsync(DateTime dt)
            {
                var dateOnly = dt.Date;
                if (periodCache.TryGetValue(dateOnly, out var closed)) return closed;
                var (allowed, _) = await _fiscalPeriodService.ValidateDatePeriodAsync(dateOnly);
                periodCache[dateOnly] = !allowed;
                return !allowed;
            }

            foreach (var pair in pairs)
            {
                var item = itemsMap[pair.ItemId];

                // Starting balance from the end of prior fiscal years (before fy.StartDate)
                var priorHist = histories
                    .Where(h => h.ItemId == pair.ItemId && h.WarehouseId == pair.WarehouseId && h.BranchId == pair.BranchId && h.MovementDate < fy.StartDate.Date)
                    .OrderByDescending(h => h.MovementDate.Date)
                    .ThenByDescending(GetHistorySortPriority)
                    .ThenByDescending(h => h.DocumentHeaderId)
                    .ThenByDescending(h => h.Id)
                    .FirstOrDefault();

                // Remove existing histories for this pair in the current fiscal year so they are rebuilt cleanly without duplicates
                var fyHistoriesForPair = histories
                    .Where(h => h.ItemId == pair.ItemId && h.WarehouseId == pair.WarehouseId && h.BranchId == pair.BranchId && h.MovementDate >= fy.StartDate.Date)
                    .ToList();
                if (fyHistoriesForPair.Count > 0)
                {
                    _context.ItemCostHistories.RemoveRange(fyHistoriesForPair);
                }

                decimal runningQty = priorHist?.PostQuantity ?? 0m;
                decimal runningTotalCost = priorHist?.PostTotalCost ?? 0m;
                decimal runningAvgCost = priorHist?.PostAverageCost ?? 0m;

                var pairDocs = docs
                    .Where(d => d.BranchId == pair.BranchId &&
                                d.Lines.Any(l => l.ItemId == pair.ItemId && (l.WarehouseId ?? d.WarehouseId ?? d.TransactionType?.DefaultWarehouseId ?? 0) == pair.WarehouseId))
                    .ToList();

                foreach (var doc in pairDocs)
                {
                    var linesForItem = doc.Lines
                        .Where(l => l.ItemId == pair.ItemId && (l.WarehouseId ?? doc.WarehouseId ?? doc.TransactionType?.DefaultWarehouseId ?? 0) == pair.WarehouseId)
                        .ToList();

                    var eff = doc.InventoryEffect != InventoryEffect.None
                        ? doc.InventoryEffect
                        : (doc.TransactionType?.InventoryEffect ?? InventoryEffect.None);
                    bool isSalesReturn = doc.TransactionType?.Module == TransactionModule.Sales && doc.TransactionType.BaseNature == DocumentBaseNature.Return;
                    bool isTransfer = doc.TransactionType?.BaseNature == DocumentBaseNature.Transfer;

                    if (eff == InventoryEffect.ReceiveStock || isSalesReturn)
                    {
                        foreach (var l in linesForItem)
                        {
                            decimal conv = l.ConversionRate > 0 ? l.ConversionRate : 1.0m;
                            decimal qtyBase = l.Quantity * conv;
                            if (qtyBase <= 0) continue;

                            decimal lineCost = l.TotalCost > 0
                                ? l.TotalCost
                                : Math.Round(((l.Quantity * l.UnitPrice) - l.DiscountAmount) * (doc.ExchangeRate > 0 ? doc.ExchangeRate : 1.0m), 4);
                            decimal unitCost = qtyBase > 0 ? Math.Round(lineCost / qtyBase, 4) : 0m;

                            decimal preQty = runningQty;
                            decimal preTotal = runningTotalCost;
                            decimal preAvg = runningAvgCost;

                            runningQty += qtyBase;
                            runningTotalCost += lineCost;
                            runningAvgCost = runningQty > 0 ? Math.Round(runningTotalCost / runningQty, 4) : unitCost;

                            _context.ItemCostHistories.Add(new ItemCostHistory
                            {
                                BranchId = doc.BranchId,
                                WarehouseId = pair.WarehouseId,
                                ItemId = pair.ItemId,
                                DocumentHeaderId = doc.Id,
                                DocumentLineId = l.Id > 0 ? l.Id : null,
                                MovementType = isSalesReturn ? CostMovementType.SalesReturn : CostMovementType.Purchase,
                                MovementDate = doc.DocumentDate,
                                Quantity = qtyBase,
                                UnitCost = unitCost,
                                TotalCost = lineCost,
                                PreQuantity = preQty,
                                PreTotalCost = preTotal,
                                PreAverageCost = preAvg,
                                PostQuantity = runningQty,
                                PostTotalCost = runningTotalCost,
                                PostAverageCost = runningAvgCost,
                                Notes = $"استلام مخزني مستند ({doc.DocumentNumber})",
                                CreatedAt = DateTime.UtcNow
                            });
                        }
                    }
                    else if (eff == InventoryEffect.IssueStock)
                    {
                        bool isSales = doc.TransactionType?.Module == TransactionModule.Sales;
                        if (isSales) affectedSalesCount++;
                        if (isTransfer) affectedTransfersCount++;

                        bool isDocClosedPeriod = await IsClosedPeriodDateAsync(doc.DocumentDate);

                        foreach (var l in linesForItem)
                        {
                            decimal conv = l.ConversionRate > 0 ? l.ConversionRate : 1.0m;
                            decimal qtyBase = l.Quantity * conv;
                            if (qtyBase <= 0) continue;

                            decimal origUnitCost = l.UnitCost;
                            decimal origTotalCost = l.TotalCost;

                            decimal newUnitCost = runningAvgCost;
                            decimal newTotalCost = Math.Round(qtyBase * newUnitCost, 4);
                            decimal diff = newTotalCost - origTotalCost;

                            decimal preQty = runningQty;
                            decimal preTotal = runningTotalCost;
                            decimal preAvg = runningAvgCost;

                            l.UnitCost = newUnitCost;
                            l.TotalCost = newTotalCost;

                            runningQty = Math.Max(0m, runningQty - qtyBase);
                            runningTotalCost = Math.Max(0m, runningTotalCost - newTotalCost);

                            _context.ItemCostHistories.Add(new ItemCostHistory
                            {
                                BranchId = doc.BranchId,
                                WarehouseId = pair.WarehouseId,
                                ItemId = pair.ItemId,
                                DocumentHeaderId = doc.Id,
                                DocumentLineId = l.Id > 0 ? l.Id : null,
                                MovementType = isTransfer ? CostMovementType.TransferOut : (isSales ? CostMovementType.SalesIssue : CostMovementType.PurchaseReturn),
                                MovementDate = doc.DocumentDate,
                                Quantity = qtyBase,
                                UnitCost = newUnitCost,
                                TotalCost = newTotalCost,
                                PreQuantity = preQty,
                                PreTotalCost = preTotal,
                                PreAverageCost = preAvg,
                                PostQuantity = runningQty,
                                PostTotalCost = runningTotalCost,
                                PostAverageCost = runningAvgCost,
                                Notes = isTransfer ? $"تحويل مخزني صادر مستند ({doc.DocumentNumber})" : $"صرف مخزني مستند ({doc.DocumentNumber})",
                                CreatedAt = DateTime.UtcNow
                            });

                            if (!isTransfer && Math.Abs(diff) > 0.0001m)
                            {
                                var adjRecord = new CostAdjustmentRecord
                                {
                                    BatchNumber = batchNumber,
                                    BranchId = doc.BranchId,
                                    WarehouseId = pair.WarehouseId,
                                    ItemId = pair.ItemId,
                                    SourceDocumentHeaderId = doc.Id,
                                    AffectedDocumentHeaderId = doc.Id,
                                    AffectedDocumentLineId = l.Id,
                                    AffectedMovementType = isSales ? CostMovementType.SalesIssue : CostMovementType.PurchaseReturn,
                                    MovementDate = doc.DocumentDate,
                                    OriginalUnitCost = origUnitCost,
                                    RecalculatedUnitCost = newUnitCost,
                                    OriginalTotalCost = origTotalCost,
                                    RecalculatedTotalCost = newTotalCost,
                                    CostDifference = diff,
                                    EffectiveDate = DateTime.Today,
                                    IsClosedPeriod = isDocClosedPeriod,
                                    Reason = $"إعادة احتساب متوسط التكلفة للشركة - السنة المالية {fy.Name} ({item.Code} / {doc.DocumentNumber})",
                                    CreatedByUserId = userId,
                                    CreatedAt = DateTime.UtcNow
                                };
                                _context.CostAdjustmentRecords.Add(adjRecord);

                                if (isDocClosedPeriod)
                                    branchClosedDiff[doc.BranchId] = branchClosedDiff.GetValueOrDefault(doc.BranchId) + diff;
                                else
                                    branchOpenDiff[doc.BranchId] = branchOpenDiff.GetValueOrDefault(doc.BranchId) + diff;
                            }
                        }
                    }
                }

                var costRecord = costRecords.FirstOrDefault(c => c.ItemId == pair.ItemId && c.WarehouseId == pair.WarehouseId && c.BranchId == pair.BranchId);
                if (costRecord != null)
                {
                    costRecord.CurrentQuantity = runningQty;
                    costRecord.TotalCost = runningTotalCost;
                    costRecord.MovingAverageCost = runningAvgCost;
                    costRecord.LastUpdatedDate = DateTime.UtcNow;
                    costRecord.UpdatedAt = DateTime.UtcNow;
                }
            }

            var createdJeNumbers = new List<string>();
            var branchOpenJe = new Dictionary<int, int>();
            var branchClosedJe = new Dictionary<int, int>();

            foreach (var bId in targetBranchIds)
            {
                decimal openDiff = branchOpenDiff.GetValueOrDefault(bId);
                if (Math.Abs(openDiff) > 0.0001m)
                {
                    var jeRes = await CreateCostAdjustmentJournalEntryAsync(
                        bId, fy.Id, DateTime.Today,
                        openDiff, $"قيد تسوية فروق تكلفة بضاعة مباعة (إعادة احتساب شاملة للسنة المالية {fy.Name})",
                        userId, cancellationToken);
                    if (jeRes.Success && jeRes.JournalEntryId.HasValue)
                    {
                        branchOpenJe[bId] = jeRes.JournalEntryId.Value;
                        if (!string.IsNullOrEmpty(jeRes.JournalEntryNumber)) createdJeNumbers.Add(jeRes.JournalEntryNumber);
                        summary.OpenPeriodJournalEntryId ??= jeRes.JournalEntryId;
                        summary.OpenPeriodJournalEntryNumber ??= jeRes.JournalEntryNumber;
                    }
                }

                decimal closedDiff = branchClosedDiff.GetValueOrDefault(bId);
                if (Math.Abs(closedDiff) > 0.0001m)
                {
                    DateTime adjustmentDate = DateTime.Today;
                    if (await IsClosedPeriodDateAsync(adjustmentDate))
                    {
                        var firstOpenPeriod = await _context.FiscalPeriods
                            .Where(p => p.FiscalYearId == fy.Id && !p.IsClosed)
                            .OrderBy(p => p.StartDate)
                            .FirstOrDefaultAsync(cancellationToken);
                        if (firstOpenPeriod != null)
                            adjustmentDate = firstOpenPeriod.StartDate;
                    }

                    var jeRes = await CreateCostAdjustmentJournalEntryAsync(
                        bId, fy.Id, adjustmentDate,
                        closedDiff, $"قيد تسوية فروق تكلفة فترات سابقة (إعادة احتساب شاملة للسنة المالية {fy.Name})",
                        userId, cancellationToken);
                    if (jeRes.Success && jeRes.JournalEntryId.HasValue)
                    {
                        branchClosedJe[bId] = jeRes.JournalEntryId.Value;
                        if (!string.IsNullOrEmpty(jeRes.JournalEntryNumber)) createdJeNumbers.Add(jeRes.JournalEntryNumber);
                        summary.ClosedPeriodAdjustmentJournalEntryId ??= jeRes.JournalEntryId;
                        summary.ClosedPeriodAdjustmentJournalEntryNumber ??= jeRes.JournalEntryNumber;
                    }
                }
            }

            foreach (var rec in _context.CostAdjustmentRecords.Local.Where(r => r.BatchNumber == batchNumber))
            {
                if (rec.IsClosedPeriod && branchClosedJe.TryGetValue(rec.BranchId, out var cJe))
                    rec.AdjustmentJournalEntryId = cJe;
                else if (!rec.IsClosedPeriod && branchOpenJe.TryGetValue(rec.BranchId, out var oJe))
                    rec.AdjustmentJournalEntryId = oJe;
            }

            await _context.SaveChangesAsync(cancellationToken);

            decimal totalDiff = branchOpenDiff.Values.Sum() + branchClosedDiff.Values.Sum();
            summary.AffectedSalesInvoicesCount = affectedSalesCount;
            summary.AffectedTransfersCount = affectedTransfersCount;
            summary.TotalCogsDifference = totalDiff;

            await _audit.LogCreateAsync(
                screenCode: "COST_RECALC_ALL",
                screenName: "إعادة احتساب متوسط التكلفة لكل الشركة",
                moduleName: "المخازن",
                entityName: "CostAdjustmentRecord",
                entityId: batchNumber,
                newValues: new
                {
                    batchNumber,
                    FiscalYear = fy.Name,
                    summary.AffectedItemsCount,
                    summary.AffectedSalesInvoicesCount,
                    summary.TotalCogsDifference,
                    JournalEntries = createdJeNumbers
                },
                description: $"إعادة احتساب شاملة لمتوسط التكلفة للسنة المالية ({fy.Name}) - عدد الأصناف/المخازن: {summary.AffectedItemsCount}، فارق التكلفة: {totalDiff:N2}");

            string jeMsg = createdJeNumbers.Any() ? $" — قيود التسوية: {string.Join("، ", createdJeNumbers)}" : "";
            return (true, $"تمت إعادة احتساب متوسط التكلفة للسنة المالية ({fy.Name}) لعدد ({summary.AffectedItemsCount}) صنف/مخزن بنجاح. إجمالي فارق التكلفة: {totalDiff:N2}{jeMsg}", summary);
        }

        private async Task<(bool Success, string Message, int? JournalEntryId, string? JournalEntryNumber)> CreateCostAdjustmentJournalEntryAsync(
            int branchId, int fiscalYearId, DateTime entryDate, decimal cogsDiff, string description, string userId, CancellationToken cancellationToken)
        {
            var fy = await _context.FiscalYears.FindAsync(new object[] { fiscalYearId }, cancellationToken);
            string fyYear = fy?.Year ?? DateTime.Today.Year.ToString();
            string jvPrefix = $"JV-{branchId}-{fyYear}-";

            var existingJVNumbers = await _context.JournalEntryHeaders
                .IgnoreQueryFilters()
                .Where(h => h.BranchId == branchId && h.FiscalYearId == fiscalYearId && h.EntryNumber.StartsWith(jvPrefix))
                .OrderByDescending(h => h.Id)
                .Select(h => h.EntryNumber)
                .Take(200)
                .ToListAsync(cancellationToken);

            long maxJV = 0;
            foreach (var num in existingJVNumbers)
            {
                if (num.Length > jvPrefix.Length)
                {
                    var suffix = num.Substring(jvPrefix.Length);
                    if (long.TryParse(suffix, out long n) && n > maxJV)
                    {
                        maxJV = n;
                    }
                }
            }

            int totalInFY = await _context.JournalEntryHeaders
                .IgnoreQueryFilters()
                .Where(h => h.BranchId == branchId && h.FiscalYearId == fiscalYearId)
                .CountAsync(cancellationToken);

            if (totalInFY > maxJV) maxJV = totalInFY;

            long candidateJV = maxJV + 1;
            string entryNumber = $"{jvPrefix}{candidateJV:D5}";

            while (await _context.JournalEntryHeaders.IgnoreQueryFilters().AnyAsync(h => h.BranchId == branchId && h.EntryNumber == entryNumber, cancellationToken))
            {
                candidateJV++;
                entryNumber = $"{jvPrefix}{candidateJV:D5}";
            }

            // Accounts: COGS (510101 or Sales TransactionType DefaultCogsAccount) & Inventory (110301 or Warehouse InventoryAccount)
            var cogsAccount = await _context.GLAccounts.FirstOrDefaultAsync(a => a.Code == "510101" && a.IsActive && !a.IsGroup, cancellationToken);
            if (cogsAccount == null)
            {
                int? cogsId = await _context.TransactionTypes.AsNoTracking()
                    .Where(t => t.Module == TransactionModule.Sales && t.IsActive && t.DefaultCogsAccountId != null)
                    .OrderByDescending(t => t.BranchId == branchId)
                    .Select(t => t.DefaultCogsAccountId)
                    .FirstOrDefaultAsync(cancellationToken);
                if (cogsId > 0)
                    cogsAccount = await _context.GLAccounts.FirstOrDefaultAsync(a => a.Id == cogsId.Value && a.IsActive && !a.IsGroup, cancellationToken);
            }

            var invAccount = await _context.GLAccounts.FirstOrDefaultAsync(a => a.Code == "110301" && a.IsActive && !a.IsGroup, cancellationToken);
            if (invAccount == null)
            {
                int? invId = await _context.Warehouses.AsNoTracking()
                    .Where(w => w.BranchId == branchId && w.IsActive && w.InventoryAccountId != null)
                    .Select(w => w.InventoryAccountId)
                    .FirstOrDefaultAsync(cancellationToken)
                    ?? await _context.TransactionTypes.AsNoTracking()
                        .Where(t => t.Module == TransactionModule.Purchase && t.IsActive && t.DefaultInventoryAccountId != null)
                        .Select(t => t.DefaultInventoryAccountId)
                        .FirstOrDefaultAsync(cancellationToken);
                if (invId > 0)
                    invAccount = await _context.GLAccounts.FirstOrDefaultAsync(a => a.Id == invId.Value && a.IsActive && !a.IsGroup, cancellationToken);
            }

            if (cogsAccount == null || invAccount == null)
            {
                return (false, "لم يتم العثور على حساب تكلفة البضاعة المباعة (510101) أو حساب المخزون (110301) في شجرة الحسابات.", null, null);
            }

            decimal absDiff = Math.Abs(cogsDiff);

            var je = new JournalEntryHeader
            {
                BranchId = branchId,
                FiscalYearId = fiscalYearId,
                EntryNumber = entryNumber,
                EntryDate = entryDate,
                SourceDocumentType = SourceDocumentType.ManualJV,
                Status = JournalEntryStatus.Posted,
                PostedAt = DateTime.UtcNow,
                PostedByUserId = userId,
                Description = description,
                TotalDebitLocal = absDiff,
                TotalCreditLocal = absDiff,
                CreatedAt = DateTime.UtcNow
            };

            if (cogsDiff > 0)
            {
                // COGS increased: Debit COGS, Credit Inventory
                je.Lines.Add(new JournalEntryLine
                {
                    LineNumber = 1,
                    AccountId = cogsAccount.Id,
                    DebitLocal = absDiff,
                    CreditLocal = 0m,
                    Description = description + " (فروق زيادة تكلفة مبيعات)",
                    CreatedAt = DateTime.UtcNow
                });
                je.Lines.Add(new JournalEntryLine
                {
                    LineNumber = 2,
                    AccountId = invAccount.Id,
                    DebitLocal = 0m,
                    CreditLocal = absDiff,
                    Description = description + " (تخفيض قيمة المخزون)",
                    CreatedAt = DateTime.UtcNow
                });
            }
            else
            {
                // COGS decreased: Debit Inventory, Credit COGS
                je.Lines.Add(new JournalEntryLine
                {
                    LineNumber = 1,
                    AccountId = invAccount.Id,
                    DebitLocal = absDiff,
                    CreditLocal = 0m,
                    Description = description + " (زيادة قيمة المخزون)",
                    CreatedAt = DateTime.UtcNow
                });
                je.Lines.Add(new JournalEntryLine
                {
                    LineNumber = 2,
                    AccountId = cogsAccount.Id,
                    DebitLocal = 0m,
                    CreditLocal = absDiff,
                    Description = description + " (تخفيض تكلفة المبيعات)",
                    CreatedAt = DateTime.UtcNow
                });
            }

            _context.JournalEntryHeaders.Add(je);
            await _context.SaveChangesAsync(cancellationToken);

            return (true, "تم إنشاء قيد التسوية بنجاح.", je.Id, je.EntryNumber);
        }
    }
}
