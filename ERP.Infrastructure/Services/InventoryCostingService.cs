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

            decimal partyAdditionsForeign = (doc.Adjustments != null && doc.Adjustments.Any())
                ? doc.Adjustments.Where(a => a.AdjustmentType == AdjustmentType.Addition && a.AffectsPartyBalance).Sum(a => a.Amount)
                : doc.TotalAdditions;
            decimal totalHeaderAdditionsLocal = Math.Round(partyAdditionsForeign * rate, 4);
            var discountAdjustments = doc.Adjustments?.Where(a => a.AdjustmentType == AdjustmentType.Discount && a.AffectsPartyBalance).ToList();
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
                        var localSrcLine = _context.DocumentLines.Local.FirstOrDefault(sl => sl.Id == srcLineId);
                        if (localSrcLine != null && localSrcLine.UnitCost > 0)
                        {
                            originalCost = localSrcLine.UnitCost;
                        }
                        else
                        {
                            var srcLine = await _context.DocumentLines.IgnoreQueryFilters().AsNoTracking().FirstOrDefaultAsync(sl => sl.Id == srcLineId, cancellationToken);
                            if (srcLine != null && srcLine.UnitCost > 0)
                            {
                                originalCost = srcLine.UnitCost;
                            }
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
                    // Purchase Invoice / Receipt Voucher: always recompute base cost from current line & header values while preserving allocated landed cost
                    decimal baseTotal = Math.Max(0, lineNetLocal + allocatedAdditionsLocal - allocatedDiscountsLocal);
                    line.BaseTotalCost = baseTotal;
                    line.BaseUnitCost = baseQty > 0 ? Math.Round(baseTotal / baseQty, 4) : 0m;
                    lineAcquisitionCostLocal = Math.Max(0, baseTotal + line.LandedCostAllocated);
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

            // P1: Resolve the target warehouse's own branch (inter-branch transfers must not assume doc.BranchId)
            int targetBranchId = await _context.Warehouses
                .IgnoreQueryFilters()
                .Where(w => w.Id == targetWhId)
                .Select(w => w.BranchId)
                .FirstOrDefaultAsync(cancellationToken);
            if (targetBranchId <= 0) targetBranchId = doc.BranchId;

            // P1: Reverse any previously applied transfer cost for this document (edit / re-post) to prevent double adjustment
            await ReverseTransferCostAsync(doc.Id, cancellationToken);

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
                var targetCostRecord = _context.ItemWarehouseCosts.Local
                    .FirstOrDefault(c => c.ItemId == line.ItemId && c.WarehouseId == targetWhId && c.BranchId == targetBranchId)
                    ?? await _context.ItemWarehouseCosts
                    .IgnoreQueryFilters()
                    .FirstOrDefaultAsync(c => c.ItemId == line.ItemId && c.WarehouseId == targetWhId && c.BranchId == targetBranchId, cancellationToken);

                if (targetCostRecord == null)
                {
                    targetCostRecord = new ItemWarehouseCost
                    {
                        BranchId = targetBranchId,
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
                        BranchId = targetBranchId,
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

        /// <summary>
        /// Reverses the warehouse-cost effect of previously recorded TransferOut / TransferIn histories of a document
        /// and removes those histories, so a subsequent ProcessTransferCostAsync never double-applies quantities/costs.
        /// </summary>
        public async Task ReverseTransferCostAsync(int documentId, CancellationToken cancellationToken = default)
        {
            if (documentId <= 0) return;

            var priorHistories = await _context.ItemCostHistories
                .IgnoreQueryFilters()
                .Where(h => h.DocumentHeaderId == documentId &&
                            (h.MovementType == CostMovementType.TransferOut || h.MovementType == CostMovementType.TransferIn))
                .ToListAsync(cancellationToken);
            if (!priorHistories.Any()) return;

            foreach (var h in priorHistories)
            {
                var costRec = _context.ItemWarehouseCosts.Local
                    .FirstOrDefault(c => c.ItemId == h.ItemId && c.WarehouseId == h.WarehouseId && c.BranchId == h.BranchId)
                    ?? await _context.ItemWarehouseCosts
                        .IgnoreQueryFilters()
                        .FirstOrDefaultAsync(c => c.ItemId == h.ItemId && c.WarehouseId == h.WarehouseId && c.BranchId == h.BranchId, cancellationToken);
                if (costRec == null) continue;

                decimal sign = h.MovementType == CostMovementType.TransferOut ? 1m : -1m;
                decimal newQty = costRec.CurrentQuantity + sign * h.Quantity;
                decimal newTotal = costRec.TotalCost + sign * h.TotalCost;
                if (newQty < 0m) newQty = 0m;
                if (newTotal < 0m) newTotal = 0m;

                costRec.CurrentQuantity = newQty;
                costRec.TotalCost = newTotal;
                costRec.MovingAverageCost = newQty > 0 ? Math.Round(newTotal / newQty, 4) : costRec.MovingAverageCost;
                costRec.UpdatedAt = DateTime.UtcNow;
            }

            _context.ItemCostHistories.RemoveRange(priorHistories);
            await _context.SaveChangesAsync(cancellationToken);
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
                .Include(h => h.Lines).ThenInclude(l => l.Serials)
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

            decimal totalCogsDiff = 0m;
            int affectedTransfersCount = 0;
            var affectedSalesDocIds = new HashSet<int>();
            var affectedDocsToSyncJv = new Dictionary<int, DocumentHeader>();

            // Include both current lines and any previously recorded item/warehouse pairs on this document
            var initialPairs = purchaseDoc.Lines
                .Where(l => l.Item == null || !l.Item.IsService)
                .Select(l => (l.ItemId, WarehouseId: l.WarehouseId ?? purchaseDoc.WarehouseId ?? purchaseDoc.TransactionType?.DefaultWarehouseId ?? 0))
                .Concat(staleDocHistories.Select(h => (h.ItemId, h.WarehouseId)))
                .Where(x => x.ItemId > 0 && x.WarehouseId > 0)
                .Distinct()
                .ToList();

            var pairQueue = new Queue<(int ItemId, int WarehouseId)>(initialPairs);
            var processedPairs = new HashSet<(int ItemId, int WarehouseId)>(initialPairs);

            while (pairQueue.Count > 0)
            {
                var pair = pairQueue.Dequeue();
                int itemId = pair.ItemId;
                int whId = pair.WarehouseId;

                // Load all posted documents affecting this item in this warehouse (including inbound transfers to whId) from fromDate onwards
                var candidateDocs = await _context.DocumentHeaders
                    .IgnoreQueryFilters()
                    .Include(h => h.Lines).ThenInclude(l => l.Item)
                    .Include(h => h.Lines).ThenInclude(l => l.Serials)
                    .Include(h => h.Adjustments)
                    .Include(h => h.TransactionType)
                    .Where(h => h.BranchId == purchaseDoc.BranchId &&
                                h.Status == DocumentStatus.Posted &&
                                h.DocumentDate >= fromDate &&
                                h.Lines.Any(l => l.ItemId == itemId))
                    .ToListAsync(cancellationToken);

                var affectedDocs = candidateDocs
                    .Where(h =>
                        h.Lines.Any(l => l.ItemId == itemId && (l.WarehouseId ?? h.WarehouseId ?? h.TransactionType?.DefaultWarehouseId ?? 0) == whId) ||
                        (h.TransactionType?.BaseNature == DocumentBaseNature.Transfer && h.PartyId == whId &&
                         h.Lines.Any(l => l.ItemId == itemId && (l.WarehouseId ?? h.WarehouseId ?? h.TransactionType?.DefaultWarehouseId ?? 0) != whId)))
                    .OrderBy(h => h.DocumentDate.Date)
                    .ThenBy(h => (h.TransactionType?.BaseNature == DocumentBaseNature.Transfer && h.PartyId == whId) ? 0 : GetMovementSortPriority(h))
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
                    bool isTransferDoc = doc.TransactionType?.BaseNature == DocumentBaseNature.Transfer;
                    bool isInboundTransferToThisWh = isTransferDoc && doc.PartyId == whId;

                    var linesForItem = isInboundTransferToThisWh
                        ? doc.Lines.Where(l => l.ItemId == itemId && (l.WarehouseId ?? doc.WarehouseId ?? doc.TransactionType?.DefaultWarehouseId ?? 0) != whId).ToList()
                        : doc.Lines.Where(l => l.ItemId == itemId && (l.WarehouseId ?? doc.WarehouseId ?? doc.TransactionType?.DefaultWarehouseId ?? 0) == whId).ToList();

                    bool isDocClosedPeriod = !(await _fiscalPeriodService.ValidateDatePeriodAsync(doc.DocumentDate)).IsAllowed;
                    var eff = doc.InventoryEffect != InventoryEffect.None
                        ? doc.InventoryEffect
                        : (doc.TransactionType?.InventoryEffect ?? InventoryEffect.None);
                    bool isSalesReturn = doc.TransactionType?.Module == TransactionModule.Sales && doc.TransactionType.BaseNature == DocumentBaseNature.Return;

                    if (isInboundTransferToThisWh)
                    {
                        foreach (var l in linesForItem)
                        {
                            decimal conv = l.ConversionRate > 0 ? l.ConversionRate : 1.0m;
                            decimal qtyBase = l.Quantity * conv;
                            if (qtyBase <= 0) continue;

                            decimal lineCost = l.TotalCost;
                            decimal unitCost = qtyBase > 0 ? Math.Round(lineCost / qtyBase, 4) : l.UnitCost;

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
                                MovementType = CostMovementType.TransferIn,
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
                                Notes = $"تحويل مخزني وارد مستند ({doc.DocumentNumber})",
                                CreatedAt = DateTime.UtcNow
                            });
                        }
                    }
                    else if (eff == InventoryEffect.ReceiveStock || isSalesReturn)
                    {
                        // Refresh Sales Return cost from linked Sales Invoice if its source cost changed during replay
                        var origLineCosts = isSalesReturn
                            ? linesForItem.ToDictionary(l => l, l => (l.UnitCost, l.TotalCost))
                            : null;

                        if (isSalesReturn)
                        {
                            await ComputeReceiptLineAcquisitionCostsAsync(doc, cancellationToken);
                        }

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

                            if (isSalesReturn && origLineCosts != null && origLineCosts.TryGetValue(l, out var origRet))
                            {
                                decimal retDiff = origRet.TotalCost - lineCost; // Increasing return cost reduces net COGS
                                if (Math.Abs(retDiff) > 0.0001m)
                                {
                                    affectedDocsToSyncJv[doc.Id] = doc;
                                    affectedSalesDocIds.Add(doc.Id);
                                    totalCogsDiff += retDiff;

                                    var adjRecord = new CostAdjustmentRecord
                                    {
                                        BatchNumber = batchNumber,
                                        BranchId = doc.BranchId,
                                        WarehouseId = whId,
                                        ItemId = itemId,
                                        SourceDocumentHeaderId = purchaseDoc.Id,
                                        AffectedDocumentHeaderId = doc.Id,
                                        AffectedDocumentLineId = l.Id,
                                        AffectedMovementType = CostMovementType.SalesReturn,
                                        MovementDate = doc.DocumentDate,
                                        OriginalUnitCost = origRet.UnitCost,
                                        RecalculatedUnitCost = unitCost,
                                        OriginalTotalCost = origRet.TotalCost,
                                        RecalculatedTotalCost = lineCost,
                                        CostDifference = retDiff,
                                        EffectiveDate = doc.DocumentDate,
                                        IsClosedPeriod = isDocClosedPeriod,
                                        Reason = $"تحديث تكلفة مرتجع مبيعات مرتبط بعد تعديل فاتورة شراء رقم {purchaseDoc.DocumentNumber}",
                                        CreatedByUserId = userId,
                                        CreatedAt = DateTime.UtcNow
                                    };
                                    _context.CostAdjustmentRecords.Add(adjRecord);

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
                                        AffectedMovementType = CostMovementType.SalesReturn,
                                        MovementDate = doc.DocumentDate,
                                        OriginalUnitCost = origRet.UnitCost,
                                        RecalculatedUnitCost = unitCost,
                                        OriginalTotalCost = origRet.TotalCost,
                                        RecalculatedTotalCost = lineCost,
                                        CostDifference = retDiff,
                                        EffectiveDate = doc.DocumentDate,
                                        IsClosedPeriod = isDocClosedPeriod,
                                        Reason = adjRecord.Reason,
                                        CreatedAt = DateTime.UtcNow
                                    });
                                }
                            }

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
                        // Outbound movement (Sales Invoice, Issue Voucher, or Purchase Return)
                        bool isSales = doc.TransactionType?.Module == TransactionModule.Sales;
                        if (isSales) affectedSalesDocIds.Add(doc.Id);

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
                                affectedDocsToSyncJv[doc.Id] = doc;
                                totalCogsDiff += diff;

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
                                    EffectiveDate = doc.DocumentDate,
                                    IsClosedPeriod = isDocClosedPeriod,
                                    Reason = $"تحديث قيد التكلفة الأصلي للمستند ({doc.DocumentNumber}) بعد تعديل فاتورة شراء رقم {purchaseDoc.DocumentNumber}",
                                    CreatedByUserId = userId,
                                    CreatedAt = DateTime.UtcNow
                                };
                                _context.CostAdjustmentRecords.Add(adjRecord);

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
                                    EffectiveDate = doc.DocumentDate,
                                    IsClosedPeriod = isDocClosedPeriod,
                                    Reason = adjRecord.Reason,
                                    CreatedAt = DateTime.UtcNow
                                });
                            }
                        }
                    }
                    else if (isTransferDoc)
                    {
                        affectedTransfersCount++;
                        bool anyTransferCostChanged = false;
                        // Transfer out from this warehouse
                        foreach (var l in linesForItem)
                        {
                            decimal conv = l.ConversionRate > 0 ? l.ConversionRate : 1.0m;
                            decimal qtyBase = l.Quantity * conv;
                            if (qtyBase <= 0) continue;

                            decimal origTotalCost = l.TotalCost;
                            decimal newUnitCost = runningAvgCost;
                            decimal newTotalCost = Math.Round(qtyBase * newUnitCost, 4);
                            if (Math.Abs(newTotalCost - origTotalCost) > 0.0001m)
                            {
                                anyTransferCostChanged = true;
                            }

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

                        if (anyTransferCostChanged && doc.PartyId.HasValue && doc.PartyId.Value > 0 && processedPairs.Add((itemId, doc.PartyId.Value)))
                        {
                            pairQueue.Enqueue((itemId, doc.PartyId.Value));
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

            // Directly update the original Journal Entries of affected documents (no separate adjustment JVs)
            var updatedJeByDocId = new Dictionary<int, (int? JeId, string? JeNum)>();
            var updatedJeNumbers = new List<string>();
            int? firstUpdatedJeId = null;
            string? firstUpdatedJeNum = null;

            foreach (var affectedDoc in affectedDocsToSyncJv.Values)
            {
                var syncRes = await SyncDocumentCostJournalEntryAsync(affectedDoc, cancellationToken);
                if (syncRes.JournalEntryId.HasValue)
                {
                    updatedJeByDocId[affectedDoc.Id] = (syncRes.JournalEntryId, syncRes.JournalEntryNumber);
                    firstUpdatedJeId ??= syncRes.JournalEntryId;
                    firstUpdatedJeNum ??= syncRes.JournalEntryNumber;
                    if (!string.IsNullOrEmpty(syncRes.JournalEntryNumber) && !updatedJeNumbers.Contains(syncRes.JournalEntryNumber))
                    {
                        updatedJeNumbers.Add(syncRes.JournalEntryNumber);
                    }
                }
            }

            // Link each CostAdjustmentRecord directly to the affected document's updated original Journal Entry
            foreach (var rec in _context.CostAdjustmentRecords.Local.Where(r => r.BatchNumber == batchNumber))
            {
                if (rec.AffectedDocumentHeaderId.HasValue && updatedJeByDocId.TryGetValue(rec.AffectedDocumentHeaderId.Value, out var jeInfo))
                {
                    rec.AdjustmentJournalEntryId = jeInfo.JeId;
                }
            }
            foreach (var dtoRec in summary.Records)
            {
                if (dtoRec.AffectedDocumentHeaderId.HasValue && updatedJeByDocId.TryGetValue(dtoRec.AffectedDocumentHeaderId.Value, out var jeInfo))
                {
                    dtoRec.AdjustmentJournalEntryId = jeInfo.JeId;
                    dtoRec.AdjustmentJournalEntryNumber = jeInfo.JeNum;
                }
            }

            await _context.SaveChangesAsync(cancellationToken);

            summary.AffectedItemsCount = processedPairs.Count;
            summary.AffectedSalesInvoicesCount = affectedSalesDocIds.Count;
            summary.AffectedTransfersCount = affectedTransfersCount;
            summary.TotalCogsDifference = totalCogsDiff;
            summary.OpenPeriodJournalEntryId = firstUpdatedJeId;
            summary.OpenPeriodJournalEntryNumber = firstUpdatedJeNum;
            summary.ClosedPeriodAdjustmentJournalEntryId = null;
            summary.ClosedPeriodAdjustmentJournalEntryNumber = null;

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
                    UpdatedOriginalJournalEntries = updatedJeNumbers
                },
                description: $"تنفيذ إعادة احتساب التكلفة وتحديث قيود التكلفة الأصلية بعد تعديل مستند {purchaseDoc.DocumentNumber} بدفعة {batchNumber}"
            );

            return (true, "تمت إعادة احتساب التكلفة وتحديث قيود التكلفة الأصلية المرتبطة بنجاح.", summary);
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
                .Include(d => d.Adjustments)
                .Include(d => d.Lines).ThenInclude(l => l.Item)
                .Include(d => d.Lines).ThenInclude(l => l.Serials)
                .Where(d => d.BranchId == branchId &&
                            d.Status == DocumentStatus.Posted &&
                            (d.Lines.Any(l => l.ItemId == itemId && (l.WarehouseId ?? d.WarehouseId ?? (d.TransactionType != null ? d.TransactionType.DefaultWarehouseId : null)) == warehouseId) ||
                             (d.TransactionType != null && d.TransactionType.BaseNature == DocumentBaseNature.Transfer && d.PartyId == warehouseId &&
                              d.Lines.Any(l => l.ItemId == itemId && (l.WarehouseId ?? d.WarehouseId ?? d.TransactionType.DefaultWarehouseId) != warehouseId))))
                .ToListAsync(cancellationToken))
                .OrderBy(d => d.DocumentDate.Date)
                .ThenBy(d => (d.TransactionType?.BaseNature == DocumentBaseNature.Transfer && d.PartyId == warehouseId) ? 0 : GetMovementSortPriority(d))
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
            decimal totalCogsDiff = 0m;
            int affectedTransfersCount = 0;
            var affectedSalesDocIds = new HashSet<int>();
            var affectedDocsToSyncJv = new Dictionary<int, DocumentHeader>();

            foreach (var doc in docs)
            {
                bool isTransfer = doc.TransactionType?.BaseNature == DocumentBaseNature.Transfer;
                bool isInboundTransferToThisWh = isTransfer && doc.PartyId == warehouseId;

                var linesForItem = isInboundTransferToThisWh
                    ? doc.Lines.Where(l => l.ItemId == itemId && (l.WarehouseId ?? doc.WarehouseId ?? doc.TransactionType?.DefaultWarehouseId) != warehouseId).ToList()
                    : doc.Lines.Where(l => l.ItemId == itemId && (l.WarehouseId ?? doc.WarehouseId ?? doc.TransactionType?.DefaultWarehouseId) == warehouseId).ToList();

                var eff = doc.InventoryEffect != InventoryEffect.None
                    ? doc.InventoryEffect
                    : (doc.TransactionType?.InventoryEffect ?? InventoryEffect.None);
                bool isSalesReturn = doc.TransactionType?.Module == TransactionModule.Sales && doc.TransactionType.BaseNature == DocumentBaseNature.Return;

                if (isInboundTransferToThisWh)
                {
                    foreach (var l in linesForItem)
                    {
                        decimal conv = l.ConversionRate > 0 ? l.ConversionRate : 1.0m;
                        decimal qtyBase = l.Quantity * conv;
                        if (qtyBase <= 0) continue;

                        decimal lineCost = l.TotalCost;
                        decimal unitCost = qtyBase > 0 ? Math.Round(lineCost / qtyBase, 4) : l.UnitCost;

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
                            MovementType = CostMovementType.TransferIn,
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
                            Notes = $"تحويل مخزني وارد مستند ({doc.DocumentNumber})",
                            CreatedAt = DateTime.UtcNow
                        });
                    }
                }
                else if (eff == InventoryEffect.ReceiveStock || isSalesReturn)
                {
                    var origLineCosts = isSalesReturn
                        ? linesForItem.ToDictionary(l => l, l => (l.UnitCost, l.TotalCost))
                        : null;

                    await ComputeReceiptLineAcquisitionCostsAsync(doc, cancellationToken);

                    bool isDocClosedPeriod = !(await _fiscalPeriodService.ValidateDatePeriodAsync(doc.DocumentDate)).IsAllowed;

                    foreach (var l in linesForItem)
                    {
                        decimal conv = l.ConversionRate > 0 ? l.ConversionRate : 1.0m;
                        decimal qtyBase = l.Quantity * conv;
                        if (qtyBase <= 0) continue;

                        decimal lineCost = l.TotalCost > 0
                            ? l.TotalCost
                            : Math.Round(((l.Quantity * l.UnitPrice) - l.DiscountAmount) * (doc.ExchangeRate > 0 ? doc.ExchangeRate : 1.0m), 4);
                        decimal unitCost = qtyBase > 0 ? Math.Round(lineCost / qtyBase, 4) : 0m;

                        if (isSalesReturn && origLineCosts != null && origLineCosts.TryGetValue(l, out var origRet))
                        {
                            decimal retDiff = origRet.TotalCost - lineCost;
                            if (Math.Abs(retDiff) > 0.0001m)
                            {
                                affectedDocsToSyncJv[doc.Id] = doc;
                                affectedSalesDocIds.Add(doc.Id);
                                totalCogsDiff += retDiff;

                                var adjRecord = new CostAdjustmentRecord
                                {
                                    BatchNumber = batchNumber,
                                    BranchId = doc.BranchId,
                                    WarehouseId = warehouseId,
                                    ItemId = itemId,
                                    SourceDocumentHeaderId = doc.Id,
                                    AffectedDocumentHeaderId = doc.Id,
                                    AffectedDocumentLineId = l.Id,
                                    AffectedMovementType = CostMovementType.SalesReturn,
                                    MovementDate = doc.DocumentDate,
                                    OriginalUnitCost = origRet.UnitCost,
                                    RecalculatedUnitCost = unitCost,
                                    OriginalTotalCost = origRet.TotalCost,
                                    RecalculatedTotalCost = lineCost,
                                    CostDifference = retDiff,
                                    EffectiveDate = doc.DocumentDate,
                                    IsClosedPeriod = isDocClosedPeriod,
                                    Reason = $"إعادة احتساب متوسط التكلفة للصنف ({item.Code}) في المستند {doc.DocumentNumber}",
                                    CreatedByUserId = userId,
                                    CreatedAt = DateTime.UtcNow
                                };
                                _context.CostAdjustmentRecords.Add(adjRecord);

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
                                    AffectedMovementType = CostMovementType.SalesReturn,
                                    MovementDate = doc.DocumentDate,
                                    OriginalUnitCost = origRet.UnitCost,
                                    RecalculatedUnitCost = unitCost,
                                    OriginalTotalCost = origRet.TotalCost,
                                    RecalculatedTotalCost = lineCost,
                                    CostDifference = retDiff,
                                    EffectiveDate = doc.DocumentDate,
                                    IsClosedPeriod = isDocClosedPeriod,
                                    Reason = adjRecord.Reason,
                                    CreatedAt = DateTime.UtcNow
                                });
                            }
                        }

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
                else if (eff == InventoryEffect.IssueStock || isTransfer)
                {
                    bool isSales = doc.TransactionType?.Module == TransactionModule.Sales;
                    if (isSales) affectedSalesDocIds.Add(doc.Id);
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
                            affectedDocsToSyncJv[doc.Id] = doc;
                            totalCogsDiff += diff;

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
                                EffectiveDate = doc.DocumentDate,
                                IsClosedPeriod = isDocClosedPeriod,
                                Reason = $"إعادة احتساب متوسط التكلفة للصنف ({item.Code}) في المستند {doc.DocumentNumber}",
                                CreatedByUserId = userId,
                                CreatedAt = DateTime.UtcNow
                            };
                            _context.CostAdjustmentRecords.Add(adjRecord);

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
                                EffectiveDate = doc.DocumentDate,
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
            else
            {
                _context.ItemWarehouseCosts.Add(new ItemWarehouseCost
                {
                    BranchId = branchId,
                    WarehouseId = warehouseId,
                    ItemId = itemId,
                    CurrentQuantity = runningQty,
                    TotalCost = runningTotalCost,
                    MovingAverageCost = runningAvgCost,
                    LastUpdatedDate = DateTime.UtcNow,
                    LastDocumentId = docs.Last().Id,
                    CreatedAt = DateTime.UtcNow
                });
            }

            // Directly update original Journal Entries of affected documents
            var updatedJeByDocId = new Dictionary<int, (int? JeId, string? JeNum)>();
            var updatedJeNumbers = new List<string>();
            int? firstUpdatedJeId = null;
            string? firstUpdatedJeNum = null;

            foreach (var affectedDoc in affectedDocsToSyncJv.Values)
            {
                var syncRes = await SyncDocumentCostJournalEntryAsync(affectedDoc, cancellationToken);
                if (syncRes.JournalEntryId.HasValue)
                {
                    updatedJeByDocId[affectedDoc.Id] = (syncRes.JournalEntryId, syncRes.JournalEntryNumber);
                    firstUpdatedJeId ??= syncRes.JournalEntryId;
                    firstUpdatedJeNum ??= syncRes.JournalEntryNumber;
                    if (!string.IsNullOrEmpty(syncRes.JournalEntryNumber) && !updatedJeNumbers.Contains(syncRes.JournalEntryNumber))
                    {
                        updatedJeNumbers.Add(syncRes.JournalEntryNumber);
                    }
                }
            }

            foreach (var rec in _context.CostAdjustmentRecords.Local.Where(r => r.BatchNumber == batchNumber))
            {
                if (rec.AffectedDocumentHeaderId.HasValue && updatedJeByDocId.TryGetValue(rec.AffectedDocumentHeaderId.Value, out var jeInfo))
                {
                    rec.AdjustmentJournalEntryId = jeInfo.JeId;
                }
            }
            foreach (var dtoRec in summary.Records)
            {
                if (dtoRec.AffectedDocumentHeaderId.HasValue && updatedJeByDocId.TryGetValue(dtoRec.AffectedDocumentHeaderId.Value, out var jeInfo))
                {
                    dtoRec.AdjustmentJournalEntryId = jeInfo.JeId;
                    dtoRec.AdjustmentJournalEntryNumber = jeInfo.JeNum;
                }
            }

            await _context.SaveChangesAsync(cancellationToken);

            summary.AffectedSalesInvoicesCount = affectedSalesDocIds.Count;
            summary.AffectedTransfersCount = affectedTransfersCount;
            summary.TotalCogsDifference = totalCogsDiff;
            summary.OpenPeriodJournalEntryId = firstUpdatedJeId;
            summary.OpenPeriodJournalEntryNumber = firstUpdatedJeNum;
            summary.ClosedPeriodAdjustmentJournalEntryId = null;
            summary.ClosedPeriodAdjustmentJournalEntryNumber = null;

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
                    UpdatedOriginalJournalEntries = updatedJeNumbers
                },
                description: $"إعادة احتساب متوسط التكلفة للصنف ({item.Code}) وتحديث قيود التكلفة الأصلية، فارق التكلفة: {summary.TotalCogsDifference:N2}");

            string jeInfoMsg = updatedJeNumbers.Any() ? $" — القيود المحدّثة: {string.Join("، ", updatedJeNumbers)}" : "";

            return (true, $"تمت إعادة احتساب متوسط التكلفة للصنف ({item.Code}) بنجاح. المتوسط الجديد: {runningAvgCost:N4}، فارق التكلفة: {summary.TotalCogsDifference:N2}{jeInfoMsg}", summary);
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
                .Include(d => d.Adjustments)
                .Include(d => d.Lines).ThenInclude(l => l.Item)
                .Include(d => d.Lines).ThenInclude(l => l.Serials)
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

            // Recompute acquisition costs on posted purchase/receipt documents first
            foreach (var doc in docs)
            {
                var eff = doc.InventoryEffect != InventoryEffect.None
                    ? doc.InventoryEffect
                    : (doc.TransactionType?.InventoryEffect ?? InventoryEffect.None);
                bool isSalesReturn = doc.TransactionType?.Module == TransactionModule.Sales && doc.TransactionType.BaseNature == DocumentBaseNature.Return;
                if (eff == InventoryEffect.ReceiveStock && !isSalesReturn)
                {
                    await ComputeReceiptLineAcquisitionCostsAsync(doc, cancellationToken);
                }
            }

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
                bool isTransfer = doc.TransactionType?.BaseNature == DocumentBaseNature.Transfer;
                foreach (var l in doc.Lines)
                {
                    if (!itemsMap.ContainsKey(l.ItemId)) continue;
                    int whId = l.WarehouseId ?? doc.WarehouseId ?? doc.TransactionType?.DefaultWarehouseId ?? 0;
                    if (whId > 0)
                    {
                        pairs.Add((l.ItemId, whId, doc.BranchId));
                    }
                    if (isTransfer && doc.PartyId.HasValue && doc.PartyId.Value > 0)
                    {
                        pairs.Add((l.ItemId, doc.PartyId.Value, doc.BranchId));
                    }
                }
            }

            string batchNumber = $"RECALC-ALL-{fy.Year}-{DateTime.UtcNow:yyyyMMddHHmmss}";
            var summary = new CostRecalculationSummaryDto
            {
                BatchNumber = batchNumber,
                AffectedItemsCount = pairs.Count
            };

            decimal totalDiff = 0m;
            int affectedTransfersCount = 0;
            var affectedSalesDocIds = new HashSet<int>();
            var affectedDocsToSyncJv = new Dictionary<int, DocumentHeader>();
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
                                (d.Lines.Any(l => l.ItemId == pair.ItemId && (l.WarehouseId ?? d.WarehouseId ?? d.TransactionType?.DefaultWarehouseId ?? 0) == pair.WarehouseId) ||
                                 (d.TransactionType?.BaseNature == DocumentBaseNature.Transfer && d.PartyId == pair.WarehouseId &&
                                  d.Lines.Any(l => l.ItemId == pair.ItemId && (l.WarehouseId ?? d.WarehouseId ?? d.TransactionType?.DefaultWarehouseId ?? 0) != pair.WarehouseId))))
                    .OrderBy(d => d.DocumentDate.Date)
                    .ThenBy(d => (d.TransactionType?.BaseNature == DocumentBaseNature.Transfer && d.PartyId == pair.WarehouseId) ? 0 : GetMovementSortPriority(d))
                    .ThenBy(d => d.Id)
                    .ToList();

                foreach (var doc in pairDocs)
                {
                    bool isTransfer = doc.TransactionType?.BaseNature == DocumentBaseNature.Transfer;
                    bool isInboundTransferToThisWh = isTransfer && doc.PartyId == pair.WarehouseId;

                    var linesForItem = isInboundTransferToThisWh
                        ? doc.Lines.Where(l => l.ItemId == pair.ItemId && (l.WarehouseId ?? doc.WarehouseId ?? doc.TransactionType?.DefaultWarehouseId ?? 0) != pair.WarehouseId).ToList()
                        : doc.Lines.Where(l => l.ItemId == pair.ItemId && (l.WarehouseId ?? doc.WarehouseId ?? doc.TransactionType?.DefaultWarehouseId ?? 0) == pair.WarehouseId).ToList();

                    var eff = doc.InventoryEffect != InventoryEffect.None
                        ? doc.InventoryEffect
                        : (doc.TransactionType?.InventoryEffect ?? InventoryEffect.None);
                    bool isSalesReturn = doc.TransactionType?.Module == TransactionModule.Sales && doc.TransactionType.BaseNature == DocumentBaseNature.Return;

                    if (isInboundTransferToThisWh)
                    {
                        foreach (var l in linesForItem)
                        {
                            decimal conv = l.ConversionRate > 0 ? l.ConversionRate : 1.0m;
                            decimal qtyBase = l.Quantity * conv;
                            if (qtyBase <= 0) continue;

                            decimal lineCost = l.TotalCost;
                            decimal unitCost = qtyBase > 0 ? Math.Round(lineCost / qtyBase, 4) : l.UnitCost;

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
                                MovementType = CostMovementType.TransferIn,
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
                                Notes = $"تحويل مخزني وارد مستند ({doc.DocumentNumber})",
                                CreatedAt = DateTime.UtcNow
                            });
                        }
                    }
                    else if (eff == InventoryEffect.ReceiveStock || isSalesReturn)
                    {
                        var origLineCosts = isSalesReturn
                            ? linesForItem.ToDictionary(l => l, l => (l.UnitCost, l.TotalCost))
                            : null;

                        if (isSalesReturn)
                        {
                            await ComputeReceiptLineAcquisitionCostsAsync(doc, cancellationToken);
                        }

                        bool isDocClosedPeriod = await IsClosedPeriodDateAsync(doc.DocumentDate);

                        foreach (var l in linesForItem)
                        {
                            decimal conv = l.ConversionRate > 0 ? l.ConversionRate : 1.0m;
                            decimal qtyBase = l.Quantity * conv;
                            if (qtyBase <= 0) continue;

                            decimal lineCost = l.TotalCost > 0
                                ? l.TotalCost
                                : Math.Round(((l.Quantity * l.UnitPrice) - l.DiscountAmount) * (doc.ExchangeRate > 0 ? doc.ExchangeRate : 1.0m), 4);
                            decimal unitCost = qtyBase > 0 ? Math.Round(lineCost / qtyBase, 4) : 0m;

                            if (isSalesReturn && origLineCosts != null && origLineCosts.TryGetValue(l, out var origRet))
                            {
                                decimal retDiff = origRet.TotalCost - lineCost;
                                if (Math.Abs(retDiff) > 0.0001m)
                                {
                                    affectedDocsToSyncJv[doc.Id] = doc;
                                    affectedSalesDocIds.Add(doc.Id);
                                    totalDiff += retDiff;

                                    var adjRecord = new CostAdjustmentRecord
                                    {
                                        BatchNumber = batchNumber,
                                        BranchId = doc.BranchId,
                                        WarehouseId = pair.WarehouseId,
                                        ItemId = pair.ItemId,
                                        SourceDocumentHeaderId = doc.Id,
                                        AffectedDocumentHeaderId = doc.Id,
                                        AffectedDocumentLineId = l.Id,
                                        AffectedMovementType = CostMovementType.SalesReturn,
                                        MovementDate = doc.DocumentDate,
                                        OriginalUnitCost = origRet.UnitCost,
                                        RecalculatedUnitCost = unitCost,
                                        OriginalTotalCost = origRet.TotalCost,
                                        RecalculatedTotalCost = lineCost,
                                        CostDifference = retDiff,
                                        EffectiveDate = doc.DocumentDate,
                                        IsClosedPeriod = isDocClosedPeriod,
                                        Reason = $"إعادة احتساب متوسط التكلفة للشركة - السنة المالية {fy.Name} ({item.Code} / {doc.DocumentNumber})",
                                        CreatedByUserId = userId,
                                        CreatedAt = DateTime.UtcNow
                                    };
                                    _context.CostAdjustmentRecords.Add(adjRecord);
                                }
                            }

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
                    else if (eff == InventoryEffect.IssueStock || isTransfer)
                    {
                        bool isSales = doc.TransactionType?.Module == TransactionModule.Sales;
                        if (isSales) affectedSalesDocIds.Add(doc.Id);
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
                                affectedDocsToSyncJv[doc.Id] = doc;
                                totalDiff += diff;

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
                                    EffectiveDate = doc.DocumentDate,
                                    IsClosedPeriod = isDocClosedPeriod,
                                    Reason = $"إعادة احتساب متوسط التكلفة للشركة - السنة المالية {fy.Name} ({item.Code} / {doc.DocumentNumber})",
                                    CreatedByUserId = userId,
                                    CreatedAt = DateTime.UtcNow
                                };
                                _context.CostAdjustmentRecords.Add(adjRecord);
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
                else
                {
                    var newCostRec = new ItemWarehouseCost
                    {
                        BranchId = pair.BranchId,
                        WarehouseId = pair.WarehouseId,
                        ItemId = pair.ItemId,
                        CurrentQuantity = runningQty,
                        TotalCost = runningTotalCost,
                        MovingAverageCost = runningAvgCost,
                        LastUpdatedDate = DateTime.UtcNow,
                        LastDocumentId = pairDocs.LastOrDefault()?.Id,
                        CreatedAt = DateTime.UtcNow
                    };
                    _context.ItemWarehouseCosts.Add(newCostRec);
                    costRecords.Add(newCostRec);
                }
            }

            var updatedJeNumbers = new List<string>();
            var updatedJeByDocId = new Dictionary<int, (int? JeId, string? JeNum)>();

            foreach (var affectedDoc in affectedDocsToSyncJv.Values)
            {
                var syncRes = await SyncDocumentCostJournalEntryAsync(affectedDoc, cancellationToken);
                if (syncRes.JournalEntryId.HasValue)
                {
                    updatedJeByDocId[affectedDoc.Id] = (syncRes.JournalEntryId, syncRes.JournalEntryNumber);
                    summary.OpenPeriodJournalEntryId ??= syncRes.JournalEntryId;
                    summary.OpenPeriodJournalEntryNumber ??= syncRes.JournalEntryNumber;
                    if (!string.IsNullOrEmpty(syncRes.JournalEntryNumber) && !updatedJeNumbers.Contains(syncRes.JournalEntryNumber))
                    {
                        updatedJeNumbers.Add(syncRes.JournalEntryNumber);
                    }
                }
            }

            foreach (var rec in _context.CostAdjustmentRecords.Local.Where(r => r.BatchNumber == batchNumber))
            {
                if (rec.AffectedDocumentHeaderId.HasValue && updatedJeByDocId.TryGetValue(rec.AffectedDocumentHeaderId.Value, out var jeInfo))
                {
                    rec.AdjustmentJournalEntryId = jeInfo.JeId;
                }
            }

            await _context.SaveChangesAsync(cancellationToken);

            summary.AffectedSalesInvoicesCount = affectedSalesDocIds.Count;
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
                    UpdatedOriginalJournalEntries = updatedJeNumbers
                },
                description: $"إعادة احتساب شاملة لمتوسط التكلفة وتحديث القيود الأصلية للسنة المالية ({fy.Name}) - عدد الأصناف/المخازن: {summary.AffectedItemsCount}، فارق التكلفة: {totalDiff:N2}");

            string jeMsg = updatedJeNumbers.Any() ? $" — القيود المحدّثة: {string.Join("، ", updatedJeNumbers)}" : "";
            return (true, $"تمت إعادة احتساب متوسط التكلفة للسنة المالية ({fy.Name}) لعدد ({summary.AffectedItemsCount}) صنف/مخزن بنجاح. إجمالي فارق التكلفة: {totalDiff:N2}{jeMsg}", summary);
        }

        /// <summary>
        /// Updates the COGS & Inventory lines directly inside the original JournalEntryHeader of an affected document
        /// (Sales Invoice, Sales Return, or Inventory Issue Voucher) without creating any separate adjustment journal entry.
        /// </summary>
        private async Task<(bool Updated, int? JournalEntryId, string? JournalEntryNumber)> SyncDocumentCostJournalEntryAsync(
            DocumentHeader doc,
            CancellationToken cancellationToken)
        {
            if (!doc.JournalEntryHeaderId.HasValue || doc.JournalEntryHeaderId.Value <= 0)
                return (false, null, null);

            var (isPeriodOpen, _) = await _fiscalPeriodService.ValidateDatePeriodAsync(doc.DocumentDate);
            if (!isPeriodOpen)
                return (false, doc.JournalEntryHeaderId, null);

            var tt = doc.TransactionType ?? (doc.TransactionTypeId > 0
                ? await _context.TransactionTypes.IgnoreQueryFilters().AsNoTracking().FirstOrDefaultAsync(t => t.Id == doc.TransactionTypeId, cancellationToken)
                : null);

            if (tt == null || tt.AccountingEffect == AccountingEffect.None || !tt.AffectsInventory)
                return (false, null, null);

            var je = await _context.JournalEntryHeaders
                .IgnoreQueryFilters()
                .Include(j => j.Lines)
                .FirstOrDefaultAsync(j => j.Id == doc.JournalEntryHeaderId.Value, cancellationToken);

            if (je == null)
                return (false, null, null);

            var allDocLines = doc.Lines != null && doc.Lines.Any()
                ? doc.Lines.ToList()
                : await _context.DocumentLines.IgnoreQueryFilters().Include(l => l.Item).Where(l => l.DocumentHeaderId == doc.Id).ToListAsync(cancellationToken);

            foreach (var dl in allDocLines)
            {
                if (dl.Item == null && dl.ItemId > 0)
                {
                    dl.Item = await _context.Items.IgnoreQueryFilters().AsNoTracking().FirstOrDefaultAsync(i => i.Id == dl.ItemId, cancellationToken);
                }
            }

            var inventoryLines = allDocLines
                .Where(l => (l.Item == null || !l.Item.IsService) && l.TotalCost > 0)
                .ToList();

            decimal totalCostLocal = Math.Round(inventoryLines.Sum(l => l.TotalCost), 4);
            decimal rate = doc.ExchangeRate <= 0 ? 1m : doc.ExchangeRate;

            bool isInventoryVoucherOnly = tt.AccountingEffect == AccountingEffect.COGSAndInventoryOnly
                                       || tt.BaseNature == DocumentBaseNature.ReceiptVoucher
                                       || tt.BaseNature == DocumentBaseNature.IssueVoucher;

            if (isInventoryVoucherOnly && tt.InventoryEffect == InventoryEffect.IssueStock)
            {
                if (totalCostLocal <= 0)
                    return (false, je.Id, je.EntryNumber);

                decimal voucherForeign = rate > 0 ? Math.Round(totalCostLocal / rate, 4) : totalCostLocal;
                var debitLines = je.Lines.Where(l => l.DebitLocal > 0 && l.CreditLocal == 0).OrderBy(l => l.LineNumber).ToList();
                var creditLines = je.Lines.Where(l => l.CreditLocal > 0 && l.DebitLocal == 0).OrderBy(l => l.LineNumber).ToList();

                if (debitLines.Count == 1 && creditLines.Count == 1)
                {
                    debitLines[0].DebitLocal = totalCostLocal;
                    debitLines[0].DebitForeign = voucherForeign;
                    debitLines[0].UpdatedAt = DateTime.UtcNow;

                    creditLines[0].CreditLocal = totalCostLocal;
                    creditLines[0].CreditForeign = voucherForeign;
                    creditLines[0].UpdatedAt = DateTime.UtcNow;
                }

                je.TotalDebitLocal = Math.Round(je.Lines.Sum(l => l.DebitLocal), 4);
                je.TotalCreditLocal = Math.Round(je.Lines.Sum(l => l.CreditLocal), 4);
                je.UpdatedAt = DateTime.UtcNow;

                return (true, je.Id, je.EntryNumber);
            }

            if (tt.Module == TransactionModule.Sales)
            {
                int cogsAccId = tt.DefaultCogsAccountId ?? 0;
                if (cogsAccId <= 0)
                {
                    var cogsAcc = await _context.GLAccounts.IgnoreQueryFilters().AsNoTracking().FirstOrDefaultAsync(a => a.Code == "510101" && a.IsActive && !a.IsGroup, cancellationToken)
                               ?? await _context.GLAccounts.IgnoreQueryFilters().AsNoTracking().FirstOrDefaultAsync(a => a.Code.StartsWith("51") && a.IsActive && !a.IsGroup, cancellationToken);
                    cogsAccId = cogsAcc?.Id ?? 0;
                }

                if (cogsAccId <= 0)
                    return (false, je.Id, je.EntryNumber);

                var warehouseCosts = new List<(int AccountId, decimal AmountLocal)>();
                var invGroups = inventoryLines.GroupBy(l => l.WarehouseId ?? doc.WarehouseId ?? tt.DefaultWarehouseId ?? 0);
                foreach (var grp in invGroups)
                {
                    int whId = grp.Key;
                    var wh = whId > 0 ? await _context.Warehouses.IgnoreQueryFilters().AsNoTracking().FirstOrDefaultAsync(w => w.Id == whId, cancellationToken) : null;
                    int invAccId = wh?.InventoryAccountId ?? tt.DefaultInventoryAccountId ?? 0;
                    if (invAccId <= 0)
                    {
                        var invAcc = await _context.GLAccounts.IgnoreQueryFilters().AsNoTracking().FirstOrDefaultAsync(a => a.Code == "110301" && a.IsActive && !a.IsGroup, cancellationToken)
                                  ?? await _context.GLAccounts.IgnoreQueryFilters().AsNoTracking().FirstOrDefaultAsync(a => a.Code.StartsWith("1103") && a.IsActive && !a.IsGroup, cancellationToken)
                                  ?? await _context.GLAccounts.IgnoreQueryFilters().AsNoTracking().FirstOrDefaultAsync(a => a.Code.StartsWith("11") && a.IsActive && !a.IsGroup, cancellationToken);
                        invAccId = invAcc?.Id ?? 0;
                    }

                    if (invAccId <= 0)
                        return (false, je.Id, je.EntryNumber);

                    warehouseCosts.Add((invAccId, Math.Round(grp.Sum(l => l.TotalCost), 4)));
                }

                var invAccSet = warehouseCosts.Select(x => x.AccountId).ToHashSet();
                if (tt.DefaultInventoryAccountId.HasValue && tt.DefaultInventoryAccountId.Value > 0)
                    invAccSet.Add(tt.DefaultInventoryAccountId.Value);

                bool isReturn = tt.BaseNature == DocumentBaseNature.Return;
                var existingCostLines = je.Lines.Where(l =>
                    (l.Description != null && (
                        l.Description.Contains("تكلفة البضاعة المباعة") ||
                        l.Description.Contains("تخفيض المخزون بتكلفة") ||
                        l.Description.Contains("إعادة إثبات المخزون بالتكلفة"))) ||
                    (l.DebitForeign == 0m && l.CreditForeign == 0m && (l.AccountId == cogsAccId || invAccSet.Contains(l.AccountId)))
                ).OrderBy(l => l.LineNumber).ToList();

                var desiredLines = new List<(int AccountId, decimal DebitLocal, decimal CreditLocal, string Description)>();
                if (totalCostLocal > 0)
                {
                    if (!isReturn)
                    {
                        desiredLines.Add((
                            cogsAccId,
                            totalCostLocal,
                            0m,
                            $"{tt.LocalizedName} - {doc.DocumentNumber} (تكلفة البضاعة المباعة COGS)"));

                        foreach (var wc in warehouseCosts)
                        {
                            desiredLines.Add((
                                wc.AccountId,
                                0m,
                                wc.AmountLocal,
                                $"{tt.LocalizedName} - {doc.DocumentNumber} (تخفيض المخزون بتكلفة البضاعة المباعة)"));
                        }
                    }
                    else
                    {
                        foreach (var wc in warehouseCosts)
                        {
                            desiredLines.Add((
                                wc.AccountId,
                                wc.AmountLocal,
                                0m,
                                $"{tt.LocalizedName} - {doc.DocumentNumber} (إعادة إثبات المخزون بالتكلفة التاريخية)"));
                        }

                        desiredLines.Add((
                            cogsAccId,
                            0m,
                            totalCostLocal,
                            $"{tt.LocalizedName} - {doc.DocumentNumber} (تسوية تكلفة البضاعة المباعة COGS)"));
                    }
                }

                if (existingCostLines.Count == desiredLines.Count)
                {
                    for (int i = 0; i < desiredLines.Count; i++)
                    {
                        existingCostLines[i].AccountId = desiredLines[i].AccountId;
                        existingCostLines[i].DebitLocal = desiredLines[i].DebitLocal;
                        existingCostLines[i].CreditLocal = desiredLines[i].CreditLocal;
                        existingCostLines[i].DebitForeign = 0m;
                        existingCostLines[i].CreditForeign = 0m;
                        existingCostLines[i].CurrencyId = doc.CurrencyId;
                        existingCostLines[i].ExchangeRate = doc.ExchangeRate;
                        existingCostLines[i].Description = desiredLines[i].Description;
                        existingCostLines[i].UpdatedAt = DateTime.UtcNow;
                    }
                }
                else
                {
                    if (existingCostLines.Count > 0)
                    {
                        foreach (var oldLine in existingCostLines)
                        {
                            je.Lines.Remove(oldLine);
                        }
                        _context.JournalEntryLines.RemoveRange(existingCostLines);
                        await _context.SaveChangesAsync(cancellationToken);
                    }

                    int nextLineNum = (je.Lines.Any() ? je.Lines.Max(l => l.LineNumber) : 0) + 1;
                    foreach (var dl in desiredLines)
                    {
                        je.Lines.Add(new JournalEntryLine
                        {
                            JournalEntryHeaderId = je.Id,
                            LineNumber = nextLineNum++,
                            AccountId = dl.AccountId,
                            DebitLocal = dl.DebitLocal,
                            CreditLocal = dl.CreditLocal,
                            DebitForeign = 0m,
                            CreditForeign = 0m,
                            CurrencyId = doc.CurrencyId,
                            ExchangeRate = doc.ExchangeRate,
                            Description = dl.Description,
                            CreatedAt = DateTime.UtcNow
                        });
                    }
                }

                je.TotalDebitLocal = Math.Round(je.Lines.Sum(l => l.DebitLocal), 4);
                je.TotalCreditLocal = Math.Round(je.Lines.Sum(l => l.CreditLocal), 4);
                je.UpdatedAt = DateTime.UtcNow;

                return (true, je.Id, je.EntryNumber);
            }

            return (false, je.Id, je.EntryNumber);
        }
    }
}
