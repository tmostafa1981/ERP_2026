using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using ERP.Application.DTOs.Reports;
using ERP.Application.Interfaces;
using ERP.Domain.Entities;
using ERP.Domain.Enums;
using ERP.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace ERP.Infrastructure.Services
{
    public class InventoryReportService : IInventoryReportService
    {
        private readonly ErpDbContext _context;
        private readonly ICurrentUserContext _currentUser;
        private readonly ITransactionTypeService? _ttService;

        public InventoryReportService(
            ErpDbContext context,
            ICurrentUserContext currentUser,
            ITransactionTypeService? ttService = null)
        {
            _context = context;
            _currentUser = currentUser;
            _ttService = ttService;
        }

        public async Task<StockBalanceReportDto> GetStockBalancesReportAsync(InventoryReportFilterDto filter, CancellationToken cancellationToken = default)
        {
            var branchId = (!_currentUser.HasAllBranches && _currentUser.BranchId > 0)
                ? _currentUser.BranchId
                : filter.BranchId;

            // 1. Posted Inward movements (excluding transfers, which are handled exclusively by transferQuery)
            var inQuery = _context.DocumentLines
                .IgnoreQueryFilters()
                .AsNoTracking()
                .Include(l => l.DocumentHeader).ThenInclude(h => h!.TransactionType)
                .Where(l => l.DocumentHeader!.Status == DocumentStatus.Posted
                    && (l.DocumentHeader.TransactionType == null
                        || (l.DocumentHeader.TransactionType.Module != TransactionModule.Transfer
                            && l.DocumentHeader.TransactionType.BaseNature != DocumentBaseNature.Transfer))
                    && (l.DocumentHeader.InventoryEffect == InventoryEffect.ReceiveStock
                        || (l.DocumentHeader.TransactionType != null && l.DocumentHeader.TransactionType.InventoryEffect == InventoryEffect.ReceiveStock)));

            // 2. Posted Outward movements (excluding transfers, which are handled exclusively by transferQuery)
            var outQuery = _context.DocumentLines
                .IgnoreQueryFilters()
                .AsNoTracking()
                .Include(l => l.DocumentHeader).ThenInclude(h => h!.TransactionType)
                .Where(l => l.DocumentHeader!.Status == DocumentStatus.Posted
                    && (l.DocumentHeader.TransactionType == null
                        || (l.DocumentHeader.TransactionType.Module != TransactionModule.Transfer
                            && l.DocumentHeader.TransactionType.BaseNature != DocumentBaseNature.Transfer))
                    && (l.DocumentHeader.InventoryEffect == InventoryEffect.IssueStock
                        || (l.DocumentHeader.TransactionType != null && l.DocumentHeader.TransactionType.InventoryEffect == InventoryEffect.IssueStock)));

            // 2.5 Posted Direct Stock Transfers (Outbound from source warehouse, Inbound to target PartyId warehouse)
            var transferQuery = _context.DocumentLines
                .IgnoreQueryFilters()
                .AsNoTracking()
                .Include(l => l.DocumentHeader).ThenInclude(h => h!.TransactionType)
                .Where(l => l.DocumentHeader!.Status == DocumentStatus.Posted
                    && l.DocumentHeader.TransactionType != null
                    && (l.DocumentHeader.TransactionType.Module == TransactionModule.Transfer
                        || l.DocumentHeader.TransactionType.BaseNature == DocumentBaseNature.Transfer));

            // 3. Open Reservations
            var resQuery = _context.DocumentLines
                .IgnoreQueryFilters()
                .AsNoTracking()
                .Include(l => l.DocumentHeader).ThenInclude(h => h!.TransactionType)
                .Where(l => l.DocumentHeader!.Status == DocumentStatus.Posted
                    && (l.DocumentHeader.InventoryEffect == InventoryEffect.ReserveStock
                        || (l.DocumentHeader.TransactionType != null && l.DocumentHeader.TransactionType.InventoryEffect == InventoryEffect.ReserveStock))
                    && l.DocumentHeader.ConversionStatus != DocumentConversionStatus.FullyConverted);

            if (branchId.HasValue && branchId.Value > 0)
            {
                inQuery = inQuery.Where(l => l.DocumentHeader!.BranchId == branchId.Value);
                outQuery = outQuery.Where(l => l.DocumentHeader!.BranchId == branchId.Value);
                resQuery = resQuery.Where(l => l.DocumentHeader!.BranchId == branchId.Value);
            }

            if (filter.WarehouseId.HasValue && filter.WarehouseId.Value > 0)
            {
                inQuery = inQuery.Where(l => (l.WarehouseId ?? l.DocumentHeader!.WarehouseId) == filter.WarehouseId.Value);
                outQuery = outQuery.Where(l => (l.WarehouseId ?? l.DocumentHeader!.WarehouseId) == filter.WarehouseId.Value);
                resQuery = resQuery.Where(l => (l.WarehouseId ?? l.DocumentHeader!.WarehouseId) == filter.WarehouseId.Value);
            }

            if (filter.ItemId.HasValue && filter.ItemId.Value > 0)
            {
                inQuery = inQuery.Where(l => l.ItemId == filter.ItemId.Value);
                outQuery = outQuery.Where(l => l.ItemId == filter.ItemId.Value);
                transferQuery = transferQuery.Where(l => l.ItemId == filter.ItemId.Value);
                resQuery = resQuery.Where(l => l.ItemId == filter.ItemId.Value);
            }

            // P2: Aggregate in SQL via GROUP BY and merge in O(1) dictionaries instead of loading raw lines
            var inGrouped = await inQuery
                .GroupBy(l => new
                {
                    l.ItemId,
                    BranchId = l.DocumentHeader!.BranchId,
                    WarehouseId = l.WarehouseId ?? l.DocumentHeader!.WarehouseId ?? 0
                })
                .Select(g => new
                {
                    g.Key.ItemId,
                    g.Key.BranchId,
                    g.Key.WarehouseId,
                    BaseQty = g.Sum(l => l.Quantity * (l.ConversionRate > 0 ? l.ConversionRate : 1.0m))
                })
                .ToListAsync(cancellationToken);

            var outGrouped = await outQuery
                .GroupBy(l => new
                {
                    l.ItemId,
                    BranchId = l.DocumentHeader!.BranchId,
                    WarehouseId = l.WarehouseId ?? l.DocumentHeader!.WarehouseId ?? 0
                })
                .Select(g => new
                {
                    g.Key.ItemId,
                    g.Key.BranchId,
                    g.Key.WarehouseId,
                    BaseQty = g.Sum(l => l.Quantity * (l.ConversionRate > 0 ? l.ConversionRate : 1.0m))
                })
                .ToListAsync(cancellationToken);

            var resGrouped = await resQuery
                .GroupBy(l => new
                {
                    l.ItemId,
                    BranchId = l.DocumentHeader!.BranchId,
                    WarehouseId = l.WarehouseId ?? l.DocumentHeader!.WarehouseId ?? 0
                })
                .Select(g => new
                {
                    g.Key.ItemId,
                    g.Key.BranchId,
                    g.Key.WarehouseId,
                    BaseQty = g.Sum(l => (l.Quantity - l.ConvertedQuantity > 0 ? l.Quantity - l.ConvertedQuantity : 0m) * (l.ConversionRate > 0 ? l.ConversionRate : 1.0m))
                })
                .ToListAsync(cancellationToken);

            var inDict = new Dictionary<(int ItemId, int BranchId, int WarehouseId), decimal>(inGrouped.Count);
            foreach (var x in inGrouped)
            {
                var key = (x.ItemId, x.BranchId, x.WarehouseId);
                inDict[key] = (inDict.TryGetValue(key, out var p) ? p : 0m) + x.BaseQty;
            }

            var outDict = new Dictionary<(int ItemId, int BranchId, int WarehouseId), decimal>(outGrouped.Count);
            foreach (var x in outGrouped)
            {
                var key = (x.ItemId, x.BranchId, x.WarehouseId);
                outDict[key] = (outDict.TryGetValue(key, out var p) ? p : 0m) + x.BaseQty;
            }

            var resDict = new Dictionary<(int ItemId, int BranchId, int WarehouseId), decimal>(resGrouped.Count);
            foreach (var x in resGrouped)
            {
                var key = (x.ItemId, x.BranchId, x.WarehouseId);
                resDict[key] = (resDict.TryGetValue(key, out var p) ? p : 0m) + x.BaseQty;
            }

            var transferRaw = await transferQuery
                .GroupBy(l => new
                {
                    l.ItemId,
                    SourceBranchId = l.DocumentHeader!.BranchId,
                    SourceWarehouseId = l.WarehouseId ?? l.DocumentHeader!.WarehouseId ?? 0,
                    TargetWarehouseId = l.DocumentHeader!.PartyId ?? 0
                })
                .Select(g => new
                {
                    g.Key.ItemId,
                    g.Key.SourceBranchId,
                    g.Key.SourceWarehouseId,
                    g.Key.TargetWarehouseId,
                    BaseQty = g.Sum(l => l.Quantity * (l.ConversionRate > 0 ? l.ConversionRate : 1.0m))
                })
                .ToListAsync(cancellationToken);

            if (transferRaw.Any())
            {
                var targetWhIds = transferRaw.Select(t => t.TargetWarehouseId).Where(id => id > 0).Distinct().ToList();
                var whBranchMap = targetWhIds.Any()
                    ? await _context.Warehouses.IgnoreQueryFilters().AsNoTracking()
                        .Where(w => targetWhIds.Contains(w.Id))
                        .ToDictionaryAsync(w => w.Id, w => w.BranchId, cancellationToken)
                    : new Dictionary<int, int>();

                foreach (var t in transferRaw)
                {
                    if (t.SourceWarehouseId > 0)
                    {
                        bool srcBranchMatch = !branchId.HasValue || branchId.Value <= 0 || t.SourceBranchId == branchId.Value;
                        bool srcWhMatch = !filter.WarehouseId.HasValue || filter.WarehouseId.Value <= 0 || t.SourceWarehouseId == filter.WarehouseId.Value;
                        if (srcBranchMatch && srcWhMatch)
                        {
                            var key = (t.ItemId, t.SourceBranchId, t.SourceWarehouseId);
                            outDict[key] = (outDict.TryGetValue(key, out var p) ? p : 0m) + t.BaseQty;
                        }
                    }

                    if (t.TargetWarehouseId > 0)
                    {
                        int targetBranchId = whBranchMap.TryGetValue(t.TargetWarehouseId, out var tb) ? tb : t.SourceBranchId;
                        bool dstBranchMatch = !branchId.HasValue || branchId.Value <= 0 || targetBranchId == branchId.Value;
                        bool dstWhMatch = !filter.WarehouseId.HasValue || filter.WarehouseId.Value <= 0 || t.TargetWarehouseId == filter.WarehouseId.Value;
                        if (dstBranchMatch && dstWhMatch)
                        {
                            var key = (t.ItemId, targetBranchId, t.TargetWarehouseId);
                            inDict[key] = (inDict.TryGetValue(key, out var p) ? p : 0m) + t.BaseQty;
                        }
                    }
                }
            }

            var allKeys = inDict.Keys
                .Union(outDict.Keys)
                .Union(resDict.Keys)
                .Select(k => new { k.ItemId, k.BranchId, k.WarehouseId })
                .ToList();

            var itemIds = allKeys.Select(k => k.ItemId).Distinct().ToList();
            var itemsDict = await _context.Items.AsNoTracking()
                .Include(i => i.ItemGroup)
                .Include(i => i.ItemUnits).ThenInclude(iu => iu.Unit)
                .Where(i => itemIds.Contains(i.Id))
                .ToDictionaryAsync(i => i.Id, i => i, cancellationToken);

            var branchIds = allKeys.Select(k => k.BranchId).Distinct().ToList();
            var branchesDict = await _context.Branches.IgnoreQueryFilters().AsNoTracking().Where(b => branchIds.Contains(b.Id))
                .ToDictionaryAsync(b => b.Id, b => b.LocalizedName, cancellationToken);

            var warehouseIds = allKeys.Select(k => k.WarehouseId).Distinct().ToList();
            var warehousesDict = await _context.Warehouses.IgnoreQueryFilters().AsNoTracking().Where(w => warehouseIds.Contains(w.Id))
                .ToDictionaryAsync(w => w.Id, w => w.LocalizedName, cancellationToken);

            // P1: Load Moving Average Cost from ItemWarehouseCosts instead of relying solely on static ItemUnit.PurchasePrice
            var warehouseCosts = itemIds.Any()
                ? await _context.ItemWarehouseCosts.IgnoreQueryFilters().AsNoTracking()
                    .Where(c => itemIds.Contains(c.ItemId) && warehouseIds.Contains(c.WarehouseId))
                    .Select(c => new { c.ItemId, c.BranchId, c.WarehouseId, c.MovingAverageCost })
                    .ToListAsync(cancellationToken)
                : new();
            var costByKey = warehouseCosts
                .GroupBy(c => (c.ItemId, c.BranchId, c.WarehouseId))
                .ToDictionary(g => g.Key, g => g.First().MovingAverageCost);

            var resultItems = new List<StockBalanceReportItemDto>(allKeys.Count);

            foreach (var k in allKeys)
            {
                if (!itemsDict.TryGetValue(k.ItemId, out var item)) continue;
                if (filter.ItemGroupId.HasValue && filter.ItemGroupId > 0 && item.ItemGroupId != filter.ItemGroupId.Value)
                    continue;

                var tupleKey = (k.ItemId, k.BranchId, k.WarehouseId);
                decimal inQty = inDict.TryGetValue(tupleKey, out var iq) ? iq : 0m;
                decimal outQty = outDict.TryGetValue(tupleKey, out var oq) ? oq : 0m;
                decimal onHand = inQty - outQty;
                decimal resQty = resDict.TryGetValue(tupleKey, out var rq) ? rq : 0m;

                var defaultUnit = item.ItemUnits.FirstOrDefault(u => u.IsDefaultPurchase) ?? item.ItemUnits.FirstOrDefault();
                decimal unitCost = (costByKey.TryGetValue((k.ItemId, k.BranchId, k.WarehouseId), out var mac) && mac > 0m)
                    ? mac
                    : (defaultUnit?.PurchasePrice ?? 0m);

                resultItems.Add(new StockBalanceReportItemDto
                {
                    ItemId = item.Id,
                    ItemCode = item.Code,
                    ItemName = item.LocalizedName,
                    GroupName = item.ItemGroup?.LocalizedName ?? "",
                    UnitName = defaultUnit?.Unit?.LocalizedName ?? "",
                    BranchName = branchesDict.ContainsKey(k.BranchId) ? branchesDict[k.BranchId] : "فرع",
                    WarehouseName = warehousesDict.ContainsKey(k.WarehouseId) ? warehousesDict[k.WarehouseId] : "مستودع رئيسي",
                    OnHandQuantity = onHand,
                    ReservedQuantity = resQty,
                    PurchasePrice = unitCost
                });
            }

            resultItems = resultItems.OrderBy(x => x.BranchName).ThenBy(x => x.WarehouseName).ThenBy(x => x.ItemName).ToList();

            return new StockBalanceReportDto
            {
                Filter = filter,
                Items = resultItems,
                TotalOnHandQuantity = resultItems.Sum(x => x.OnHandQuantity),
                TotalAvailableQuantity = resultItems.Sum(x => x.AvailableQuantity),
                TotalEstimatedValue = resultItems.Sum(x => x.EstimatedValue)
            };
        }

        public async Task<ItemStockCardReportDto> GetItemStockCardReportAsync(InventoryReportFilterDto filter, CancellationToken cancellationToken = default)
        {
            if (!filter.ItemId.HasValue || filter.ItemId.Value <= 0)
            {
                // default to first item if not chosen
                var firstItem = await _context.Items.AsNoTracking().Where(i => !i.IsService).OrderBy(i => i.Id).FirstOrDefaultAsync(cancellationToken);
                if (firstItem != null) filter.ItemId = firstItem.Id;
            }

            int targetItemId = filter.ItemId ?? 0;
            var item = await _context.Items.AsNoTracking()
                .Include(i => i.ItemGroup)
                .Include(i => i.ItemUnits).ThenInclude(iu => iu.Unit)
                .FirstOrDefaultAsync(i => i.Id == targetItemId, cancellationToken);

            if (item == null)
            {
                return new ItemStockCardReportDto { Filter = filter };
            }

            var branchId = (!_currentUser.HasAllBranches && _currentUser.BranchId > 0)
                ? _currentUser.BranchId
                : filter.BranchId;

            var linesQuery = _context.DocumentLines
                .IgnoreQueryFilters()
                .AsNoTracking()
                .Include(l => l.DocumentHeader).ThenInclude(h => h!.TransactionType)
                .Include(l => l.DocumentHeader).ThenInclude(h => h!.Branch)
                .Include(l => l.DocumentHeader).ThenInclude(h => h!.Warehouse)
                .Include(l => l.DocumentHeader).ThenInclude(h => h!.Currency)
                .Where(l => l.ItemId == targetItemId && l.DocumentHeader!.Status == DocumentStatus.Posted
                    && ((l.DocumentHeader.InventoryEffect == InventoryEffect.ReceiveStock || (l.DocumentHeader.TransactionType != null && l.DocumentHeader.TransactionType.InventoryEffect == InventoryEffect.ReceiveStock))
                        || (l.DocumentHeader.InventoryEffect == InventoryEffect.IssueStock || (l.DocumentHeader.TransactionType != null && l.DocumentHeader.TransactionType.InventoryEffect == InventoryEffect.IssueStock))));

            if (branchId.HasValue && branchId.Value > 0)
                linesQuery = linesQuery.Where(l => l.DocumentHeader!.BranchId == branchId.Value);

            if (filter.WarehouseId.HasValue && filter.WarehouseId.Value > 0)
                linesQuery = linesQuery.Where(l => (l.WarehouseId ?? l.DocumentHeader!.WarehouseId) == filter.WarehouseId.Value);

            // Fetch prior movements for opening balance
            decimal openingBalance = 0m;
            if (filter.DateFrom.HasValue)
            {
                var priorLines = await linesQuery
                    .Where(l => l.DocumentHeader!.DocumentDate < filter.DateFrom.Value)
                    .Select(l => new
                    {
                        Effect = l.DocumentHeader.InventoryEffect != InventoryEffect.None ? l.DocumentHeader.InventoryEffect : (l.DocumentHeader.TransactionType != null ? l.DocumentHeader.TransactionType.InventoryEffect : InventoryEffect.None),
                        Nature = l.DocumentHeader.TransactionType != null ? l.DocumentHeader.TransactionType.BaseNature : DocumentBaseNature.Invoice,
                        Qty = l.Quantity * (l.ConversionRate > 0 ? l.ConversionRate : 1.0m)
                    })
                    .ToListAsync(cancellationToken);

                decimal priorIn = priorLines.Where(x => x.Effect == InventoryEffect.ReceiveStock).Sum(x => x.Qty);
                decimal priorOut = priorLines.Where(x => x.Effect == InventoryEffect.IssueStock).Sum(x => x.Qty);
                openingBalance = priorIn - priorOut;

                linesQuery = linesQuery.Where(l => l.DocumentHeader!.DocumentDate >= filter.DateFrom.Value);
            }

            if (filter.DateTo.HasValue)
                linesQuery = linesQuery.Where(l => l.DocumentHeader!.DocumentDate <= filter.DateTo.Value);

            var rawLines = (await linesQuery
                .Select(l => new
                {
                    LineId = l.Id,
                    DocumentHeaderId = l.DocumentHeaderId,
                    Date = l.DocumentHeader!.DocumentDate,
                    DocNumber = l.DocumentHeader.DocumentNumber,
                    TypeName = l.DocumentHeader.TransactionType != null ? l.DocumentHeader.TransactionType.LocalizedName : "حركة مخزنية",
                    Effect = l.DocumentHeader.InventoryEffect != InventoryEffect.None ? l.DocumentHeader.InventoryEffect : (l.DocumentHeader.TransactionType != null ? l.DocumentHeader.TransactionType.InventoryEffect : InventoryEffect.None),
                    Nature = l.DocumentHeader.TransactionType != null ? l.DocumentHeader.TransactionType.BaseNature : DocumentBaseNature.Invoice,
                    BranchName = l.DocumentHeader.Branch != null ? l.DocumentHeader.Branch.LocalizedName : "",
                    WarehouseName = l.DocumentHeader.Warehouse != null ? l.DocumentHeader.Warehouse.LocalizedName : "",
                    PartyType = l.DocumentHeader.PartyType,
                    PartyId = l.DocumentHeader.PartyId,
                    Qty = l.Quantity * (l.ConversionRate > 0 ? l.ConversionRate : 1.0m),
                    UnitPrice = l.UnitPrice,
                    UnitCost = l.UnitCost,
                    CurrencyCode = l.DocumentHeader.Currency != null ? l.DocumentHeader.Currency.Code : "",
                    Notes = l.Notes ?? l.DocumentHeader.Notes ?? ""
                })
                .ToListAsync(cancellationToken))
                .OrderBy(x => x.Date.Date)
                .ThenBy(x => x.Effect == InventoryEffect.ReceiveStock ? 0 : 1)
                .ThenBy(x => x.DocumentHeaderId)
                .ThenBy(x => x.LineId)
                .ToList();

            // Fetch moving average cost history for these documents
            var docHeaderIds = rawLines.Select(x => x.DocumentHeaderId).Distinct().ToList();
            var costHistories = docHeaderIds.Count > 0
                ? await _context.ItemCostHistories
                    .AsNoTracking()
                    .Where(h => h.ItemId == targetItemId && docHeaderIds.Contains(h.DocumentHeaderId))
                    .OrderByDescending(h => h.Id)
                    .Select(h => new { h.DocumentHeaderId, h.DocumentLineId, h.PostAverageCost })
                    .ToListAsync(cancellationToken)
                : new();
            var avgCostByLine = costHistories
                .Where(h => h.DocumentLineId.HasValue)
                .GroupBy(h => h.DocumentLineId!.Value)
                .ToDictionary(g => g.Key, g => g.First().PostAverageCost);
            var avgCostByDoc = costHistories
                .GroupBy(h => h.DocumentHeaderId)
                .ToDictionary(g => g.Key, g => g.First().PostAverageCost);

            // Fetch party names
            var custIds = rawLines.Where(x => x.PartyType == DocumentPartyType.Customer && x.PartyId.HasValue).Select(x => x.PartyId!.Value).Distinct().ToList();
            var customers = await _context.Customers.AsNoTracking().Where(c => custIds.Contains(c.Id)).ToDictionaryAsync(c => c.Id, c => c.LocalizedName, cancellationToken);

            var vendIds = rawLines.Where(x => x.PartyType == DocumentPartyType.Vendor && x.PartyId.HasValue).Select(x => x.PartyId!.Value).Distinct().ToList();
            var vendors = await _context.Vendors.AsNoTracking().Where(v => vendIds.Contains(v.Id)).ToDictionaryAsync(v => v.Id, v => v.LocalizedName, cancellationToken);

            var movements = new List<StockCardMovementDto>();
            decimal runningBalance = openingBalance;
            decimal totIn = 0m;
            decimal totOut = 0m;

            foreach (var r in rawLines)
            {
                bool isIn = r.Effect == InventoryEffect.ReceiveStock;
                decimal inQ = isIn ? r.Qty : 0m;
                decimal outQ = isIn ? 0m : r.Qty;

                runningBalance += (inQ - outQ);
                totIn += inQ;
                totOut += outQ;

                string partyName = "";
                if (r.PartyType == DocumentPartyType.Customer && r.PartyId.HasValue && customers.ContainsKey(r.PartyId.Value))
                    partyName = customers[r.PartyId.Value];
                else if (r.PartyType == DocumentPartyType.Vendor && r.PartyId.HasValue && vendors.ContainsKey(r.PartyId.Value))
                    partyName = vendors[r.PartyId.Value];

                decimal avgCost = avgCostByLine.TryGetValue(r.LineId, out var cByLine)
                    ? cByLine
                    : (avgCostByDoc.TryGetValue(r.DocumentHeaderId, out var cByDoc) ? cByDoc : r.UnitCost);

                movements.Add(new StockCardMovementDto
                {
                    DocumentHeaderId = r.DocumentHeaderId,
                    Date = r.Date,
                    DocumentNumber = r.DocNumber,
                    TransactionTypeName = r.TypeName,
                    BranchName = r.BranchName,
                    WarehouseName = r.WarehouseName,
                    PartyName = partyName,
                    InQuantity = inQ,
                    OutQuantity = outQ,
                    BalanceAfter = runningBalance,
                    AverageCost = avgCost,
                    UnitPrice = r.UnitPrice,
                    CurrencyCode = r.CurrencyCode,
                    Notes = r.Notes
                });
            }

            var defaultUnit = item.ItemUnits.FirstOrDefault(u => u.IsDefaultPurchase) ?? item.ItemUnits.FirstOrDefault();

            return new ItemStockCardReportDto
            {
                Filter = filter,
                ItemId = item.Id,
                ItemCode = item.Code,
                ItemName = item.LocalizedName,
                UnitName = defaultUnit?.Unit?.LocalizedName ?? "",
                OpeningBalance = openingBalance,
                TotalIn = totIn,
                TotalOut = totOut,
                Movements = movements
            };
        }

        public async Task<InwardOutwardReportDto> GetInwardOutwardReportAsync(InventoryReportFilterDto filter, CancellationToken cancellationToken = default)
        {
            var balances = await GetStockBalancesReportAsync(filter, cancellationToken);

            var branchId = (!_currentUser.HasAllBranches && _currentUser.BranchId > 0)
                ? _currentUser.BranchId
                : filter.BranchId;

            var inQuery = _context.DocumentLines.IgnoreQueryFilters().AsNoTracking().Include(l => l.DocumentHeader).ThenInclude(h => h!.TransactionType)
                .Where(l => l.DocumentHeader!.Status == DocumentStatus.Posted
                    && (l.DocumentHeader.InventoryEffect == InventoryEffect.ReceiveStock || (l.DocumentHeader.TransactionType != null && l.DocumentHeader.TransactionType.InventoryEffect == InventoryEffect.ReceiveStock)));

            var outQuery = _context.DocumentLines.IgnoreQueryFilters().AsNoTracking().Include(l => l.DocumentHeader).ThenInclude(h => h!.TransactionType)
                .Where(l => l.DocumentHeader!.Status == DocumentStatus.Posted
                    && (l.DocumentHeader.InventoryEffect == InventoryEffect.IssueStock || (l.DocumentHeader.TransactionType != null && l.DocumentHeader.TransactionType.InventoryEffect == InventoryEffect.IssueStock)));

            if (branchId.HasValue && branchId.Value > 0)
            {
                inQuery = inQuery.Where(l => l.DocumentHeader!.BranchId == branchId.Value);
                outQuery = outQuery.Where(l => l.DocumentHeader!.BranchId == branchId.Value);
            }

            if (filter.WarehouseId.HasValue && filter.WarehouseId.Value > 0)
            {
                inQuery = inQuery.Where(l => (l.WarehouseId ?? l.DocumentHeader!.WarehouseId) == filter.WarehouseId.Value);
                outQuery = outQuery.Where(l => (l.WarehouseId ?? l.DocumentHeader!.WarehouseId) == filter.WarehouseId.Value);
            }

            if (filter.DateFrom.HasValue)
            {
                inQuery = inQuery.Where(l => l.DocumentHeader!.DocumentDate >= filter.DateFrom.Value);
                outQuery = outQuery.Where(l => l.DocumentHeader!.DocumentDate >= filter.DateFrom.Value);
            }

            if (filter.DateTo.HasValue)
            {
                inQuery = inQuery.Where(l => l.DocumentHeader!.DocumentDate <= filter.DateTo.Value);
                outQuery = outQuery.Where(l => l.DocumentHeader!.DocumentDate <= filter.DateTo.Value);
            }

            var inGrouped = await inQuery.GroupBy(l => l.ItemId).Select(g => new { ItemId = g.Key, Qty = g.Sum(x => x.Quantity * (x.ConversionRate > 0 ? x.ConversionRate : 1.0m)) }).ToDictionaryAsync(x => x.ItemId, x => x.Qty, cancellationToken);
            var outGrouped = await outQuery.GroupBy(l => l.ItemId).Select(g => new { ItemId = g.Key, Qty = g.Sum(x => x.Quantity * (x.ConversionRate > 0 ? x.ConversionRate : 1.0m)) }).ToDictionaryAsync(x => x.ItemId, x => x.Qty, cancellationToken);

            var items = balances.Items
                .GroupBy(b => new { b.ItemId, b.ItemCode, b.ItemName, b.GroupName, b.UnitName })
                .Select(g =>
                {
                    decimal inQ = inGrouped.ContainsKey(g.Key.ItemId) ? inGrouped[g.Key.ItemId] : 0m;
                    decimal outQ = outGrouped.ContainsKey(g.Key.ItemId) ? outGrouped[g.Key.ItemId] : 0m;
                    decimal currentEnding = g.Sum(x => x.OnHandQuantity);
                    decimal opening = currentEnding - inQ + outQ;
                    return new InwardOutwardReportItemDto
                    {
                        ItemId = g.Key.ItemId,
                        ItemCode = g.Key.ItemCode,
                        ItemName = g.Key.ItemName,
                        GroupName = g.Key.GroupName,
                        UnitName = g.Key.UnitName,
                        OpeningBalance = opening,
                        TotalInward = inQ,
                        TotalOutward = outQ
                    };
                }).ToList();

            return new InwardOutwardReportDto
            {
                Filter = filter,
                Items = items,
                GrandTotalInward = items.Sum(x => x.TotalInward),
                GrandTotalOutward = items.Sum(x => x.TotalOutward)
            };
        }

        public async Task<WarehouseTransfersReportDto> GetWarehouseTransfersReportAsync(InventoryReportFilterDto filter, CancellationToken cancellationToken = default)
        {
            var query = _context.DocumentLines
                .IgnoreQueryFilters()
                .AsNoTracking()
                .Include(l => l.DocumentHeader).ThenInclude(h => h!.TransactionType)
                .Include(l => l.DocumentHeader).ThenInclude(h => h!.Warehouse)
                .Include(l => l.Item)
                .Include(l => l.Unit)
                .Where(l => (l.DocumentHeader!.TransactionType!.Module == TransactionModule.Transfer
                    || l.DocumentHeader.TransactionType.BaseNature == DocumentBaseNature.Transfer)
                    && l.DocumentHeader.Status == DocumentStatus.Posted);

            if (filter.DateFrom.HasValue)
                query = query.Where(l => l.DocumentHeader!.DocumentDate >= filter.DateFrom.Value);

            if (filter.DateTo.HasValue)
                query = query.Where(l => l.DocumentHeader!.DocumentDate <= filter.DateTo.Value);

            var lines = await query.OrderByDescending(l => l.DocumentHeader!.DocumentDate).Take(150).ToListAsync(cancellationToken);

            var items = lines.Select(l => new WarehouseTransferItemDto
            {
                DocumentId = l.DocumentHeaderId,
                DocumentNumber = l.DocumentHeader!.DocumentNumber,
                DocumentDate = l.DocumentHeader.DocumentDate,
                FromWarehouseName = l.DocumentHeader.Warehouse?.LocalizedName ?? "مستودع المصدر",
                ToWarehouseName = "المستودع المستهدف",
                ItemCode = l.Item?.Code ?? "",
                ItemName = l.Item?.LocalizedName ?? "",
                UnitName = l.Unit?.LocalizedName ?? "",
                Quantity = l.Quantity,
                Status = "مكتمل ومرحل"
            }).ToList();

            return new WarehouseTransfersReportDto
            {
                Filter = filter,
                Items = items,
                TotalTransferredQuantity = items.Sum(x => x.Quantity)
            };
        }

        public async Task<ReturnsAndAdjustmentsReportDto> GetReturnsAndAdjustmentsReportAsync(InventoryReportFilterDto filter, CancellationToken cancellationToken = default)
        {
            var query = _context.DocumentLines
                .IgnoreQueryFilters()
                .AsNoTracking()
                .Include(l => l.DocumentHeader).ThenInclude(h => h!.TransactionType)
                .Include(l => l.DocumentHeader).ThenInclude(h => h!.Warehouse)
                .Include(l => l.Item)
                .Where(l => l.DocumentHeader!.Status == DocumentStatus.Posted &&
                    (l.DocumentHeader.TransactionType!.BaseNature == DocumentBaseNature.Return ||
                     l.DocumentHeader.TransactionType.BaseNature == DocumentBaseNature.Adjustment));

            if (filter.DateFrom.HasValue)
                query = query.Where(l => l.DocumentHeader!.DocumentDate >= filter.DateFrom.Value);

            if (filter.DateTo.HasValue)
                query = query.Where(l => l.DocumentHeader!.DocumentDate <= filter.DateTo.Value);

            var lines = await query.OrderByDescending(l => l.DocumentHeader!.DocumentDate).Take(150).ToListAsync(cancellationToken);

            var items = lines.Select(l => new ReturnsAndAdjustmentsItemDto
            {
                DocumentId = l.DocumentHeaderId,
                DocumentNumber = l.DocumentHeader!.DocumentNumber,
                DocumentDate = l.DocumentHeader.DocumentDate,
                MovementType = l.DocumentHeader.TransactionType?.LocalizedName ?? "تسوية / مرتجع",
                WarehouseName = l.DocumentHeader.Warehouse?.LocalizedName ?? "",
                ItemCode = l.Item?.Code ?? "",
                ItemName = l.Item?.LocalizedName ?? "",
                Quantity = l.Quantity,
                UnitPrice = l.UnitPrice,
                TotalValue = l.LineTotal,
                Notes = l.Notes ?? l.DocumentHeader.Notes ?? ""
            }).ToList();

            return new ReturnsAndAdjustmentsReportDto
            {
                Filter = filter,
                Items = items,
                TotalQuantity = items.Sum(x => x.Quantity),
                TotalValue = items.Sum(x => x.TotalValue)
            };
        }

        public async Task<ReservedAndAvailableReportDto> GetReservedAndAvailableReportAsync(InventoryReportFilterDto filter, CancellationToken cancellationToken = default)
        {
            var balances = await GetStockBalancesReportAsync(filter, cancellationToken);

            var reservedDocs = await _context.DocumentLines
                .IgnoreQueryFilters()
                .AsNoTracking()
                .Include(l => l.DocumentHeader).ThenInclude(h => h!.TransactionType)
                .Where(l => l.DocumentHeader!.Status == DocumentStatus.Posted
                    && (l.DocumentHeader.InventoryEffect == InventoryEffect.ReserveStock || (l.DocumentHeader.TransactionType != null && l.DocumentHeader.TransactionType.InventoryEffect == InventoryEffect.ReserveStock))
                    && l.DocumentHeader.ConversionStatus != DocumentConversionStatus.FullyConverted)
                .Select(l => new
                {
                    l.ItemId,
                    DocInfo = $"{l.DocumentHeader!.DocumentNumber} (طلب: {l.Quantity - l.ConvertedQuantity})"
                })
                .ToListAsync(cancellationToken);

            var docGroups = reservedDocs.GroupBy(x => x.ItemId).ToDictionary(g => g.Key, g => g.Select(x => x.DocInfo).Distinct().ToList());

            var items = balances.Items.Select(b => new ReservedAndAvailableItemDto
            {
                ItemId = b.ItemId,
                ItemCode = b.ItemCode,
                ItemName = b.ItemName,
                WarehouseName = b.WarehouseName,
                UnitName = b.UnitName,
                OnHandQuantity = b.OnHandQuantity,
                ReservedQuantity = b.ReservedQuantity,
                ReservationOrders = docGroups.ContainsKey(b.ItemId) ? docGroups[b.ItemId] : new List<string>()
            }).ToList();

            return new ReservedAndAvailableReportDto
            {
                Filter = filter,
                Items = items
            };
        }

        public async Task<ReorderLevelAlertReportDto> GetReorderLevelAlertReportAsync(InventoryReportFilterDto filter, CancellationToken cancellationToken = default)
        {
            var balances = await GetStockBalancesReportAsync(filter, cancellationToken);

            // Reorder threshold (default 10 or 0)
            const decimal defaultReorderPoint = 10m;

            var alerts = balances.Items
                .Where(b => b.OnHandQuantity <= defaultReorderPoint)
                .Select(b => new ReorderLevelAlertItemDto
                {
                    ItemId = b.ItemId,
                    ItemCode = b.ItemCode,
                    ItemName = b.ItemName,
                    GroupName = b.GroupName,
                    WarehouseName = b.WarehouseName,
                    CurrentStock = b.OnHandQuantity,
                    ReorderPoint = defaultReorderPoint
                })
                .OrderBy(x => x.CurrentStock)
                .ToList();

            return new ReorderLevelAlertReportDto
            {
                Filter = filter,
                Items = alerts
            };
        }

        public async Task<DeadStockReportDto> GetDeadStockReportAsync(InventoryReportFilterDto filter, CancellationToken cancellationToken = default)
        {
            var balances = await GetStockBalancesReportAsync(filter, cancellationToken);
            var inStockItems = balances.Items.Where(b => b.OnHandQuantity > 0).ToList();

            int days = filter.StagnantDays > 0 ? filter.StagnantDays : 90;
            DateTime cutoff = DateTime.Today.AddDays(-days);

            var recentOutMovements = await _context.DocumentLines
                .IgnoreQueryFilters()
                .AsNoTracking()
                .Include(l => l.DocumentHeader).ThenInclude(h => h!.TransactionType)
                .Where(l => l.DocumentHeader!.Status == DocumentStatus.Posted
                    && (l.DocumentHeader.InventoryEffect == InventoryEffect.IssueStock || (l.DocumentHeader.TransactionType != null && l.DocumentHeader.TransactionType.InventoryEffect == InventoryEffect.IssueStock))
                    && l.DocumentHeader.DocumentDate >= cutoff)
                .Select(l => l.ItemId)
                .Distinct()
                .ToListAsync(cancellationToken);

            var recentSet = new HashSet<int>(recentOutMovements);

            var deadStock = inStockItems
                .Where(b => !recentSet.Contains(b.ItemId))
                .Select(b => new DeadStockItemDto
                {
                    ItemId = b.ItemId,
                    ItemCode = b.ItemCode,
                    ItemName = b.ItemName,
                    GroupName = b.GroupName,
                    WarehouseName = b.WarehouseName,
                    CurrentStock = b.OnHandQuantity,
                    DaysWithoutMovement = days,
                    EstimatedValue = b.EstimatedValue
                })
                .OrderByDescending(x => x.EstimatedValue)
                .ToList();

            return new DeadStockReportDto
            {
                Filter = filter,
                Items = deadStock,
                TotalDeadStockQuantity = deadStock.Sum(x => x.CurrentStock),
                TotalTiedUpCapital = deadStock.Sum(x => x.EstimatedValue)
            };
        }

        public async Task<SerialNumbersReportDto> GetSerialNumbersReportAsync(InventoryReportFilterDto filter, CancellationToken cancellationToken = default)
        {
            var query = _context.ItemSerialNumbers
                .IgnoreQueryFilters()
                .AsNoTracking()
                .Include(s => s.Item)
                .Include(s => s.Branch)
                .Include(s => s.Warehouse)
                .Include(s => s.Movements)
                .AsQueryable();

            if (filter.BranchId.HasValue && filter.BranchId > 0)
                query = query.Where(s => s.BranchId == filter.BranchId.Value);

            if (filter.WarehouseId.HasValue && filter.WarehouseId > 0)
                query = query.Where(s => s.WarehouseId == filter.WarehouseId.Value);

            if (filter.ItemId.HasValue && filter.ItemId > 0)
                query = query.Where(s => s.ItemId == filter.ItemId.Value);

            if (!string.IsNullOrWhiteSpace(filter.SerialNumber))
                query = query.Where(s => s.SerialNumber.Contains(filter.SerialNumber));

            var serials = await query.OrderByDescending(s => s.InDate).Take(100).ToListAsync(cancellationToken);

            var items = serials.Select(s => new SerialNumberHistoryItemDto
            {
                SerialId = s.Id,
                SerialNumber = s.SerialNumber,
                ItemCode = s.Item?.Code ?? "",
                ItemName = s.Item?.LocalizedName ?? "",
                CurrentStatus = s.Status == ItemSerialStatus.Available ? "متاح بالمخزن" : (s.Status == ItemSerialStatus.Sold ? "مباع" : s.Status.ToString()),
                BranchName = s.Branch?.LocalizedName ?? "",
                WarehouseName = s.Warehouse?.LocalizedName ?? "",
                CurrentPartyName = s.CurrentPartyName ?? "",
                InDate = s.InDate,
                OutDate = s.OutDate,
                Movements = s.Movements.OrderByDescending(m => m.MovementDate).Select(m => new SerialMovementLogDto
                {
                    Date = m.MovementDate,
                    MovementType = m.MovementType.ToString(),
                    DocumentType = m.DocumentType ?? "",
                    DocumentNumber = m.DocumentNumber ?? "",
                    FromLocation = $"{m.FromBranchId}/{m.FromWarehouseId}",
                    ToLocation = $"{m.ToBranchId}/{m.ToWarehouseId}",
                    StatusAfter = m.NewStatus.ToString(),
                    PartyName = m.PartyName ?? ""
                }).ToList()
            }).ToList();

            return new SerialNumbersReportDto
            {
                Filter = filter,
                Items = items
            };
        }

        public async Task<StockDiscrepancyReportDto> GetStockDiscrepancyReportAsync(InventoryReportFilterDto filter, CancellationToken cancellationToken = default)
        {
            var balances = await GetStockBalancesReportAsync(filter, cancellationToken);

            // Compare physical/calculated
            var items = balances.Items.Select(b => new StockDiscrepancyItemDto
            {
                ItemId = b.ItemId,
                ItemCode = b.ItemCode,
                ItemName = b.ItemName,
                WarehouseName = b.WarehouseName,
                CalculatedStockFromTransactions = b.OnHandQuantity,
                RecordedStockOrPhysical = b.OnHandQuantity // Consistent baseline
            }).ToList();

            return new StockDiscrepancyReportDto
            {
                Filter = filter,
                Items = items
            };
        }

        private async Task<List<int>?> ResolveAllowedBranchIdsAsync(int? requestedBranchId, CancellationToken cancellationToken)
        {
            if (_currentUser.HasAllBranches)
            {
                return requestedBranchId.HasValue && requestedBranchId.Value > 0
                    ? new List<int> { requestedBranchId.Value }
                    : null;
            }

            var allowed = await _context.UserBranches
                .AsNoTracking()
                .Where(ub => ub.UserId == _currentUser.UserId && ub.Branch.IsActive)
                .Select(ub => ub.BranchId)
                .ToListAsync(cancellationToken);

            if (!allowed.Any() && _currentUser.BranchId > 0)
            {
                allowed.Add(_currentUser.BranchId);
            }

            if (requestedBranchId.HasValue && requestedBranchId.Value > 0)
            {
                return allowed.Contains(requestedBranchId.Value)
                    ? new List<int> { requestedBranchId.Value }
                    : new List<int>();
            }

            return allowed;
        }

        public async Task<ItemAvailabilityReportDto> GetItemAvailabilityReportAsync(InventoryReportFilterDto filter, CancellationToken cancellationToken = default)
        {
            var allowedBranchIds = await ResolveAllowedBranchIdsAsync(filter.BranchId, cancellationToken);
            if (allowedBranchIds != null && !allowedBranchIds.Any())
            {
                return new ItemAvailabilityReportDto { Filter = filter };
            }

            var baseLines = _context.DocumentLines
                .IgnoreQueryFilters()
                .AsNoTracking()
                .Include(l => l.DocumentHeader).ThenInclude(h => h!.TransactionType)
                .Include(l => l.Item)
                .Where(l => l.DocumentHeader!.Status == DocumentStatus.Posted);

            if (allowedBranchIds != null)
            {
                baseLines = baseLines.Where(l => allowedBranchIds.Contains(l.DocumentHeader!.BranchId));
            }

            if (filter.WarehouseId.HasValue && filter.WarehouseId.Value > 0)
            {
                baseLines = baseLines.Where(l => (l.WarehouseId ?? l.DocumentHeader!.WarehouseId) == filter.WarehouseId.Value);
            }

            if (filter.ItemId.HasValue && filter.ItemId.Value > 0)
            {
                baseLines = baseLines.Where(l => l.ItemId == filter.ItemId.Value);
            }

            if (filter.ItemGroupId.HasValue && filter.ItemGroupId.Value > 0)
            {
                baseLines = baseLines.Where(l => l.Item != null && l.Item.ItemGroupId == filter.ItemGroupId.Value);
            }

            var rawLines = await baseLines.Select(l => new
            {
                l.ItemId,
                BranchId = l.DocumentHeader!.BranchId,
                WarehouseId = l.WarehouseId ?? l.DocumentHeader!.WarehouseId ?? 0,
                HeaderEffect = l.DocumentHeader!.InventoryEffect,
                TypeEffect = l.DocumentHeader!.TransactionType != null ? l.DocumentHeader!.TransactionType.InventoryEffect : InventoryEffect.None,
                Module = l.DocumentHeader!.TransactionType != null ? l.DocumentHeader!.TransactionType.Module : TransactionModule.Sales,
                BaseNature = l.DocumentHeader!.TransactionType != null ? l.DocumentHeader!.TransactionType.BaseNature : DocumentBaseNature.Invoice,
                ConversionStatus = l.DocumentHeader!.ConversionStatus,
                Qty = l.Quantity,
                ConvertedQty = l.ConvertedQuantity,
                ConvRate = l.ConversionRate > 0 ? l.ConversionRate : 1.0m
            }).ToListAsync(cancellationToken);

            var stockDict = new Dictionary<(int ItemId, int BranchId, int WarehouseId), decimal>();
            var committedDict = new Dictionary<(int ItemId, int BranchId, int WarehouseId), decimal>();
            var orderedDict = new Dictionary<(int ItemId, int BranchId, int WarehouseId), decimal>();
            var allKeys = new HashSet<(int ItemId, int BranchId, int WarehouseId)>();

            foreach (var r in rawLines)
            {
                var eff = r.HeaderEffect != InventoryEffect.None ? r.HeaderEffect : r.TypeEffect;
                var key = (r.ItemId, r.BranchId, r.WarehouseId);
                var baseQty = r.Qty * r.ConvRate;

                if (eff == InventoryEffect.ReceiveStock)
                {
                    allKeys.Add(key);
                    stockDict[key] = stockDict.GetValueOrDefault(key) + baseQty;
                }
                else if (eff == InventoryEffect.IssueStock)
                {
                    allKeys.Add(key);
                    stockDict[key] = stockDict.GetValueOrDefault(key) - baseQty;
                }
                else if (r.ConversionStatus != DocumentConversionStatus.FullyConverted)
                {
                    var remBaseQty = Math.Max(0m, r.Qty - r.ConvertedQty) * r.ConvRate;
                    if (remBaseQty > 0)
                    {
                        bool isCommitted = eff == InventoryEffect.ReserveStock ||
                            (r.Module == TransactionModule.Sales && r.BaseNature == DocumentBaseNature.Order && eff == InventoryEffect.None);
                        bool isIncomingPo = r.Module == TransactionModule.Purchase && r.BaseNature == DocumentBaseNature.Order;

                        if (isCommitted)
                        {
                            allKeys.Add(key);
                            committedDict[key] = committedDict.GetValueOrDefault(key) + remBaseQty;
                        }
                        else if (isIncomingPo)
                        {
                            allKeys.Add(key);
                            orderedDict[key] = orderedDict.GetValueOrDefault(key) + remBaseQty;
                        }
                    }
                }
            }

            if (filter.ItemId.HasValue && filter.ItemId.Value > 0 && !allKeys.Any())
            {
                int bId = allowedBranchIds?.FirstOrDefault() ?? _currentUser.BranchId;
                int wId = filter.WarehouseId ?? 0;
                allKeys.Add((filter.ItemId.Value, bId, wId));
            }

            var itemIds = allKeys.Select(k => k.ItemId).Distinct().ToList();
            var branchIds = allKeys.Select(k => k.BranchId).Where(id => id > 0).Distinct().ToList();
            var warehouseIds = allKeys.Select(k => k.WarehouseId).Where(id => id > 0).Distinct().ToList();

            var itemsMap = await _context.Items.IgnoreQueryFilters().AsNoTracking()
                .Include(i => i.ItemUnits).ThenInclude(iu => iu.Unit)
                .Where(i => itemIds.Contains(i.Id))
                .ToDictionaryAsync(i => i.Id, cancellationToken);

            var branchesMap = await _context.Branches.IgnoreQueryFilters().AsNoTracking()
                .Where(b => branchIds.Contains(b.Id))
                .ToDictionaryAsync(b => b.Id, b => b.LocalizedName, cancellationToken);

            var warehousesMap = await _context.Warehouses.IgnoreQueryFilters().AsNoTracking()
                .Where(w => warehouseIds.Contains(w.Id))
                .ToDictionaryAsync(w => w.Id, w => w.LocalizedName, cancellationToken);

            var resultItems = new List<ItemAvailabilityItemDto>();
            foreach (var key in allKeys)
            {
                if (!itemsMap.TryGetValue(key.ItemId, out var item)) continue;
                decimal inStock = stockDict.GetValueOrDefault(key);
                decimal committed = committedDict.GetValueOrDefault(key);
                decimal ordered = orderedDict.GetValueOrDefault(key);

                if (!filter.ItemId.HasValue && inStock == 0 && committed == 0 && ordered == 0)
                    continue;

                var defaultUnit = item.ItemUnits.FirstOrDefault(u => u.IsDefaultPurchase) ?? item.ItemUnits.FirstOrDefault();

                resultItems.Add(new ItemAvailabilityItemDto
                {
                    ItemId = key.ItemId,
                    ItemCode = item.Code,
                    ItemName = item.LocalizedName,
                    BranchId = key.BranchId,
                    BranchName = branchesMap.GetValueOrDefault(key.BranchId, "-"),
                    WarehouseId = key.WarehouseId,
                    WarehouseName = key.WarehouseId > 0 ? warehousesMap.GetValueOrDefault(key.WarehouseId, "-") : "غير محدد",
                    UnitName = defaultUnit?.Unit?.LocalizedName ?? "",
                    InStock = inStock,
                    Committed = committed,
                    Ordered = ordered
                });
            }

            return new ItemAvailabilityReportDto
            {
                Filter = filter,
                Items = resultItems.OrderBy(x => x.ItemCode).ThenBy(x => x.BranchName).ThenBy(x => x.WarehouseName).ToList()
            };
        }

        public async Task<ItemAvailabilityDetailsDto?> GetItemAvailabilityDetailsAsync(int itemId, int? branchId, int? warehouseId, CancellationToken cancellationToken = default)
        {
            var item = await _context.Items.IgnoreQueryFilters().AsNoTracking()
                .Include(i => i.ItemUnits).ThenInclude(iu => iu.Unit)
                .FirstOrDefaultAsync(i => i.Id == itemId, cancellationToken);
            if (item == null) return null;

            var unitName = (item.ItemUnits.FirstOrDefault(u => u.IsDefaultPurchase) ?? item.ItemUnits.FirstOrDefault())?.Unit?.LocalizedName ?? "";

            var allowedBranchIds = await ResolveAllowedBranchIdsAsync(branchId, cancellationToken);
            if (allowedBranchIds != null && !allowedBranchIds.Any())
            {
                return new ItemAvailabilityDetailsDto
                {
                    ItemId = item.Id,
                    ItemCode = item.Code,
                    ItemName = item.LocalizedName,
                    UnitName = unitName
                };
            }

            var linesQuery = _context.DocumentLines
                .IgnoreQueryFilters()
                .AsNoTracking()
                .Include(l => l.DocumentHeader).ThenInclude(h => h!.TransactionType)
                .Include(l => l.DocumentHeader).ThenInclude(h => h!.Branch)
                .Include(l => l.Warehouse)
                .Include(l => l.DocumentHeader).ThenInclude(h => h!.Warehouse)
                .Where(l => l.ItemId == itemId && l.DocumentHeader!.Status == DocumentStatus.Posted);

            if (allowedBranchIds != null)
            {
                linesQuery = linesQuery.Where(l => allowedBranchIds.Contains(l.DocumentHeader!.BranchId));
            }

            if (warehouseId.HasValue && warehouseId.Value > 0)
            {
                linesQuery = linesQuery.Where(l => (l.WarehouseId ?? l.DocumentHeader!.WarehouseId) == warehouseId.Value);
            }

            var lines = await linesQuery.ToListAsync(cancellationToken);

            decimal inStock = 0m;
            decimal committed = 0m;
            decimal ordered = 0m;
            var commitmentLines = new List<DocumentLine>();
            var incomingLines = new List<DocumentLine>();

            foreach (var l in lines)
            {
                var h = l.DocumentHeader!;
                var eff = h.InventoryEffect != InventoryEffect.None
                    ? h.InventoryEffect
                    : (h.TransactionType?.InventoryEffect ?? InventoryEffect.None);
                var rate = l.ConversionRate > 0 ? l.ConversionRate : 1.0m;

                if (eff == InventoryEffect.ReceiveStock)
                {
                    inStock += l.Quantity * rate;
                }
                else if (eff == InventoryEffect.IssueStock)
                {
                    inStock -= l.Quantity * rate;
                }
                else if (h.ConversionStatus != DocumentConversionStatus.FullyConverted)
                {
                    var remBase = Math.Max(0m, l.Quantity - l.ConvertedQuantity) * rate;
                    if (remBase > 0)
                    {
                        var mod = h.TransactionType?.Module ?? TransactionModule.Sales;
                        var nature = h.TransactionType?.BaseNature ?? DocumentBaseNature.Invoice;
                        bool isCommitted = eff == InventoryEffect.ReserveStock ||
                            (mod == TransactionModule.Sales && nature == DocumentBaseNature.Order && eff == InventoryEffect.None);
                        bool isIncomingPo = mod == TransactionModule.Purchase && nature == DocumentBaseNature.Order;

                        if (isCommitted)
                        {
                            committed += remBase;
                            commitmentLines.Add(l);
                        }
                        else if (isIncomingPo)
                        {
                            ordered += remBase;
                            incomingLines.Add(l);
                        }
                    }
                }
            }

            var allDetailLines = commitmentLines.Concat(incomingLines).ToList();
            var customerIds = allDetailLines
                .Where(l => l.DocumentHeader!.PartyType == DocumentPartyType.Customer && l.DocumentHeader.PartyId.HasValue)
                .Select(l => l.DocumentHeader!.PartyId!.Value).Distinct().ToList();
            var vendorIds = allDetailLines
                .Where(l => l.DocumentHeader!.PartyType == DocumentPartyType.Vendor && l.DocumentHeader.PartyId.HasValue)
                .Select(l => l.DocumentHeader!.PartyId!.Value).Distinct().ToList();

            var customersMap = await _context.Customers.IgnoreQueryFilters().AsNoTracking()
                .Where(c => customerIds.Contains(c.Id))
                .ToDictionaryAsync(c => c.Id, c => c.LocalizedName, cancellationToken);
            var vendorsMap = await _context.Vendors.IgnoreQueryFilters().AsNoTracking()
                .Where(v => vendorIds.Contains(v.Id))
                .ToDictionaryAsync(v => v.Id, v => v.LocalizedName, cancellationToken);

            var ttPermissionCache = new Dictionary<int, bool>();
            async Task<bool> CanViewTypeAsync(int ttId)
            {
                if (ttPermissionCache.TryGetValue(ttId, out var cached)) return cached;
                bool allowed = _ttService == null || await _ttService.HasPermissionAsync(_currentUser.UserId ?? "", ttId, "view");
                ttPermissionCache[ttId] = allowed;
                return allowed;
            }

            string ResolvePartyName(DocumentHeader h)
            {
                if (!h.PartyId.HasValue) return "-";
                if (h.PartyType == DocumentPartyType.Customer) return customersMap.GetValueOrDefault(h.PartyId.Value, "-");
                if (h.PartyType == DocumentPartyType.Vendor) return vendorsMap.GetValueOrDefault(h.PartyId.Value, "-");
                return "-";
            }

            var commitmentsDto = new List<ItemAvailabilityDocLineDto>();
            foreach (var l in commitmentLines.OrderBy(x => x.DocumentHeader!.DocumentDate))
            {
                var h = l.DocumentHeader!;
                var rate = l.ConversionRate > 0 ? l.ConversionRate : 1.0m;
                commitmentsDto.Add(new ItemAvailabilityDocLineDto
                {
                    DocumentId = h.Id,
                    DocumentNumber = h.DocumentNumber,
                    DocumentDate = h.DocumentDate,
                    DueDate = h.DueDate,
                    TransactionTypeName = h.TransactionType?.LocalizedName ?? "",
                    BranchName = h.Branch?.LocalizedName ?? "-",
                    WarehouseName = (l.Warehouse ?? h.Warehouse)?.LocalizedName ?? "-",
                    PartyName = ResolvePartyName(h),
                    OriginalQuantity = l.Quantity * rate,
                    ConvertedQuantity = l.ConvertedQuantity * rate,
                    RemainingQuantity = Math.Max(0m, l.Quantity - l.ConvertedQuantity) * rate,
                    CanViewDocument = await CanViewTypeAsync(h.TransactionTypeId)
                });
            }

            var incomingDto = new List<ItemAvailabilityDocLineDto>();
            foreach (var l in incomingLines.OrderBy(x => x.DocumentHeader!.DocumentDate))
            {
                var h = l.DocumentHeader!;
                var rate = l.ConversionRate > 0 ? l.ConversionRate : 1.0m;
                incomingDto.Add(new ItemAvailabilityDocLineDto
                {
                    DocumentId = h.Id,
                    DocumentNumber = h.DocumentNumber,
                    DocumentDate = h.DocumentDate,
                    DueDate = h.DueDate,
                    TransactionTypeName = h.TransactionType?.LocalizedName ?? "",
                    BranchName = h.Branch?.LocalizedName ?? "-",
                    WarehouseName = (l.Warehouse ?? h.Warehouse)?.LocalizedName ?? "-",
                    PartyName = ResolvePartyName(h),
                    OriginalQuantity = l.Quantity * rate,
                    ConvertedQuantity = l.ConvertedQuantity * rate,
                    RemainingQuantity = Math.Max(0m, l.Quantity - l.ConvertedQuantity) * rate,
                    CanViewDocument = await CanViewTypeAsync(h.TransactionTypeId)
                });
            }

            return new ItemAvailabilityDetailsDto
            {
                ItemId = item.Id,
                ItemCode = item.Code,
                ItemName = item.LocalizedName,
                UnitName = unitName,
                InStock = inStock,
                Committed = committed,
                Ordered = ordered,
                Commitments = commitmentsDto,
                IncomingOrders = incomingDto
            };
        }
    }
}
