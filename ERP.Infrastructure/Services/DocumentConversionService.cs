using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using ERP.Application.DTOs;
using ERP.Application.Interfaces;
using ERP.Domain.Entities;
using ERP.Domain.Enums;
using ERP.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace ERP.Infrastructure.Services
{
    public class DocumentConversionService : IDocumentConversionService
    {
        private readonly ErpDbContext _context;
        private readonly IUniversalDocumentService _docService;
        private readonly ITransactionTypeService _ttService;
        private readonly ICurrentUserContext? _currentUser;

        public DocumentConversionService(
            ErpDbContext context,
            IUniversalDocumentService docService,
            ITransactionTypeService ttService,
            ICurrentUserContext? currentUser = null)
        {
            _context = context;
            _docService = docService;
            _ttService = ttService;
            _currentUser = currentUser;
        }

        public async Task<bool> CanConvertAsync(int sourceTransactionTypeId, int targetTransactionTypeId)
        {
            bool explicitRule = await _context.TransactionTypeConversions
                .AsNoTracking()
                .AnyAsync(c => c.SourceTransactionTypeId == sourceTransactionTypeId &&
                               c.TargetTransactionTypeId == targetTransactionTypeId &&
                               c.IsActive);
            if (explicitRule) return true;

            // Allow Invoice -> Return within the same module (e.g., Sales Invoice -> Sales Return, Purchase Invoice -> Purchase Return)
            var types = await _context.TransactionTypes
                .AsNoTracking()
                .Where(t => t.IsActive && (t.Id == sourceTransactionTypeId || t.Id == targetTransactionTypeId))
                .Select(t => new { t.Id, t.Module, t.BaseNature })
                .ToListAsync();

            var src = types.FirstOrDefault(t => t.Id == sourceTransactionTypeId);
            var tgt = types.FirstOrDefault(t => t.Id == targetTransactionTypeId);

            return src != null && tgt != null &&
                   src.Module == tgt.Module &&
                   src.BaseNature == DocumentBaseNature.Invoice &&
                   tgt.BaseNature == DocumentBaseNature.Return;
        }

        public async Task<List<TransactionTypeDto>> GetAllowedTargetTypesAsync(int sourceTransactionTypeId)
        {
            var targets = await _context.TransactionTypeConversions
                .AsNoTracking()
                .Include(c => c.TargetTransactionType)
                .Where(c => c.SourceTransactionTypeId == sourceTransactionTypeId && c.IsActive && c.TargetTransactionType != null && c.TargetTransactionType.IsActive)
                .Select(c => c.TargetTransactionType!)
                .ToListAsync();

            return targets.Select(t => new TransactionTypeDto
            {
                Id = t.Id,
                Code = t.Code,
                NameAr = t.NameAr,
                NameEn = t.NameEn,
                LocalizedName = t.LocalizedName,
                Module = t.Module,
                BaseNature = t.BaseNature,
                CodeSequencePrefix = t.CodeSequencePrefix
            }).ToList();
        }

        public async Task<List<AvailableForConversionDocumentDto>> GetAvailableSourceDocumentsAsync(
            int targetTransactionTypeId, int branchId, int? partyId = null)
        {
            var allowedSourceTypeIds = await _context.TransactionTypeConversions
                .AsNoTracking()
                .Where(c => c.TargetTransactionTypeId == targetTransactionTypeId && c.IsActive)
                .Select(c => c.SourceTransactionTypeId)
                .ToListAsync();

            if (!allowedSourceTypeIds.Any())
                return new List<AvailableForConversionDocumentDto>();

            var query = _context.DocumentHeaders
                .AsNoTracking()
                .Include(h => h.TransactionType)
                .Include(h => h.Warehouse)
                .Include(h => h.Lines).ThenInclude(l => l.Item)
                .Include(h => h.Lines).ThenInclude(l => l.Unit)
                .Include(h => h.Lines).ThenInclude(l => l.Warehouse)
                .Where(h => h.BranchId == branchId &&
                            allowedSourceTypeIds.Contains(h.TransactionTypeId) &&
                            h.Status == DocumentStatus.Posted &&
                            h.ConversionStatus != DocumentConversionStatus.FullyConverted);

            if (partyId.HasValue)
            {
                query = query.Where(h => h.PartyId == partyId.Value);
            }

            var docs = await query.OrderByDescending(h => h.DocumentDate).ToListAsync();

            var customerIds = docs.Where(d => d.PartyType == DocumentPartyType.Customer && d.PartyId.HasValue).Select(d => d.PartyId!.Value).Distinct().ToList();
            var vendorIds = docs.Where(d => d.PartyType == DocumentPartyType.Vendor && d.PartyId.HasValue).Select(d => d.PartyId!.Value).Distinct().ToList();

            var customerMap = customerIds.Any()
                ? (await _context.Customers.AsNoTracking().Where(c => customerIds.Contains(c.Id)).ToListAsync())
                    .ToDictionary(c => c.Id, c => c.LocalizedName)
                : new Dictionary<int, string>();
            var vendorMap = vendorIds.Any()
                ? (await _context.Vendors.AsNoTracking().Where(v => vendorIds.Contains(v.Id)).ToListAsync())
                    .ToDictionary(v => v.Id, v => v.LocalizedName)
                : new Dictionary<int, string>();

            var result = new List<AvailableForConversionDocumentDto>();
            foreach (var doc in docs)
            {
                string partyName = "";
                if (doc.PartyType == DocumentPartyType.Customer && doc.PartyId.HasValue && customerMap.TryGetValue(doc.PartyId.Value, out var cName))
                    partyName = cName;
                else if (doc.PartyType == DocumentPartyType.Vendor && doc.PartyId.HasValue && vendorMap.TryGetValue(doc.PartyId.Value, out var vName))
                    partyName = vName;

                var availableLines = doc.Lines
                    .Where(l => l.RemainingQuantity > 0)
                    .Select(l => new AvailableForConversionLineDto
                    {
                        LineId = l.Id,
                        ItemId = l.ItemId,
                        ItemCode = l.Item?.Code ?? "",
                        ItemName = l.Item?.LocalizedName ?? "",
                        UnitId = l.UnitId,
                        UnitName = l.Unit?.LocalizedName ?? "",
                        OriginalQuantity = l.Quantity,
                        ConvertedQuantity = l.ConvertedQuantity,
                        RemainingQuantity = l.RemainingQuantity,
                        UnitPrice = l.UnitPrice,
                        WarehouseId = l.WarehouseId,
                        IsSerial = l.Item != null && l.Item.TrackingType == ERP.Domain.Enums.ItemTrackingType.SerialNumber
                    }).ToList();

                if (availableLines.Any())
                {
                    var docWarehouse = doc.Warehouse ?? doc.Lines.Select(l => l.Warehouse).FirstOrDefault(w => w != null);
                    result.Add(new AvailableForConversionDocumentDto
                    {
                        DocumentId = doc.Id,
                        DocumentNumber = doc.DocumentNumber,
                        DocumentDate = doc.DocumentDate,
                        TransactionTypeName = doc.TransactionType?.LocalizedName ?? "",
                        PartyName = partyName,
                        WarehouseId = doc.WarehouseId ?? docWarehouse?.Id,
                        WarehouseName = docWarehouse != null ? $"{docWarehouse.Code} - {docWarehouse.LocalizedName}" : null,
                        TotalAmountNet = doc.TotalAmountNet,
                        AvailableLines = availableLines
                    });
                }
            }

            return result;
        }

        public async Task<(bool Success, string Message, int? NewDocumentId, string? DocumentNumber)> ConvertDocumentsAsync(
            ConvertDocumentRequestDto request, string userId, int branchId)
        {
            if (request == null || !request.SelectedLines.Any())
                return (false, "لم يتم اختيار أي بنود للتحويل.", null, null);

            var targetTT = await _context.TransactionTypes.FindAsync(request.TargetTransactionTypeId);
            if (targetTT == null || !targetTT.IsActive)
                return (false, "نوع المستند الهدف غير موجود أو غير نشط.", null, null);

            bool canConvert = await _ttService.HasPermissionAsync(userId, targetTT.Id, "convert")
                || (targetTT.BaseNature == DocumentBaseNature.Return && (_currentUser?.HasPermission("Documents.Invoice.QuickFullReturn") ?? false));
            if (!canConvert)
                return (false, $"غير مصرح لك بإنشاء تحويل إلى ({targetTT.LocalizedName}).", null, null);

            var lineIds = request.SelectedLines.Select(sl => sl.SourceDocumentLineId).ToList();
            var sourceLines = await _context.DocumentLines
                .Include(l => l.DocumentHeader!).ThenInclude(h => h.TransactionType)
                .Include(l => l.DocumentHeader!).ThenInclude(h => h.Adjustments).ThenInclude(a => a.DocumentAdjustment)
                .Include(l => l.DocumentHeader!).ThenInclude(h => h.Lines)
                .Include(l => l.Item)
                .Where(l => lineIds.Contains(l.Id))
                .ToListAsync();

            if (!sourceLines.Any())
                return (false, "البنود المختارة غير موجودة.", null, null);

            // Validate that conversion is allowed for each source line's TransactionType
            var sourceHeaders = sourceLines.Select(l => l.DocumentHeader!).Distinct().ToList();
            foreach (var sh in sourceHeaders)
            {
                bool allowed = await CanConvertAsync(sh.TransactionTypeId, targetTT.Id);
                if (!allowed)
                {
                    return (false, $"مسار التحويل من ({sh.DocumentNumber}) إلى ({targetTT.LocalizedName}) غير مصرح به في النظام.", null, null);
                }
            }

            // Check if multiple sources are allowed
            if (sourceHeaders.Count > 1)
            {
                var convRule = await _context.TransactionTypeConversions
                    .FirstOrDefaultAsync(c => c.TargetTransactionTypeId == targetTT.Id && c.IsActive);
                if (convRule != null && !convRule.AllowMultipleSources)
                {
                    return (false, "نوع المستند الهدف لا يسمح بدمج أكثر من مستند مصدر في مستند واحد.", null, null);
                }
            }

            var firstSource = sourceHeaders.First();

            int? chosenWarehouseId = request.WarehouseId 
                ?? firstSource.WarehouseId 
                ?? targetTT.DefaultWarehouseId;

            if ((!chosenWarehouseId.HasValue || chosenWarehouseId.Value <= 0) && targetTT.InventoryEffect != ERP.Domain.Enums.InventoryEffect.None)
            {
                chosenWarehouseId = await _context.Warehouses
                    .Where(w => w.IsActive && w.BranchId == branchId)
                    .OrderBy(w => w.Code)
                    .Select(w => (int?)w.Id)
                    .FirstOrDefaultAsync();
            }

            // Resolve PaymentMethod compatible with target TransactionType
            var resolvedPaymentMethod = firstSource.PaymentMethod;
            if (resolvedPaymentMethod == ERP.Domain.Enums.VoucherPaymentMethod.Cash && !targetTT.IsCashAllowed && targetTT.IsCreditAllowed)
            {
                resolvedPaymentMethod = ERP.Domain.Enums.VoucherPaymentMethod.Cheque; // Credit
            }
            else if (resolvedPaymentMethod != ERP.Domain.Enums.VoucherPaymentMethod.Cash && !targetTT.IsCreditAllowed && targetTT.IsCashAllowed)
            {
                resolvedPaymentMethod = ERP.Domain.Enums.VoucherPaymentMethod.Cash;
            }

            int? resolvedCashBankAccountId = resolvedPaymentMethod == ERP.Domain.Enums.VoucherPaymentMethod.Cash
                ? (firstSource.CashBankAccountId ?? targetTT.DefaultCashBankAccountId)
                : null;

            // Build new document DTO
            var newDocDto = new DocumentHeaderDto
            {
                BranchId = branchId,
                TransactionTypeId = targetTT.Id,
                DocumentDate = request.DocumentDate,
                PartyType = firstSource.PartyType,
                PartyId = firstSource.PartyId,
                PaymentMethod = resolvedPaymentMethod,
                CashBankAccountId = resolvedCashBankAccountId,
                WarehouseId = chosenWarehouseId,
                CurrencyId = firstSource.CurrencyId,
                ExchangeRate = firstSource.ExchangeRate,
                SourceDocumentIds = sourceHeaders.Select(s => s.Id).ToList(),
                Notes = string.IsNullOrWhiteSpace(request.Notes)
                    ? $"محول من مستند رقم: {string.Join(", ", sourceHeaders.Select(s => s.DocumentNumber))}"
                    : request.Notes,
                Lines = new List<DocumentLineDto>(),
                Adjustments = new List<DocumentAdjustmentLineDto>()
            };

            var lineSelectionDict = request.SelectedLines.ToDictionary(sl => sl.SourceDocumentLineId);

            bool targetHasTaxAccount = targetTT.DefaultTaxAccountId.HasValue && targetTT.DefaultTaxAccountId.Value > 0;

            decimal? partyConfiguredTaxRate = null;
            async Task<decimal> GetPartyDefaultTaxRateAsync()
            {
                if (partyConfiguredTaxRate.HasValue) return partyConfiguredTaxRate.Value;
                decimal rate = 0m;
                if (firstSource.PartyId.HasValue)
                {
                    if (firstSource.PartyType == DocumentPartyType.Vendor)
                    {
                        var v = await _context.Vendors.AsNoTracking().Include(x => x.TaxRate).FirstOrDefaultAsync(x => x.Id == firstSource.PartyId.Value);
                        rate = v?.TaxRate?.Rate ?? 0m;
                    }
                    else if (firstSource.PartyType == DocumentPartyType.Customer)
                    {
                        var c = await _context.Customers.AsNoTracking().Include(x => x.TaxRate).FirstOrDefaultAsync(x => x.Id == firstSource.PartyId.Value);
                        rate = c?.TaxRate?.Rate ?? 0m;
                    }
                }
                partyConfiguredTaxRate = rate;
                return rate;
            }

            var convertedNetByHeaderId = new Dictionary<int, decimal>();

            foreach (var sl in sourceLines)
            {
                var selection = lineSelectionDict[sl.Id];
                if (selection.QuantityToConvert <= 0)
                    continue;

                if (selection.QuantityToConvert > sl.RemainingQuantity)
                {
                    return (false, $"الكمية المطلوبة ({selection.QuantityToConvert}) للصنف ({sl.Item?.LocalizedName}) تتجاوز الكمية المتبقية ({sl.RemainingQuantity}).", null, null);
                }

                decimal resolvedTaxRate = sl.TaxRate;
                if (!targetHasTaxAccount)
                {
                    resolvedTaxRate = 0m;
                }
                else if (resolvedTaxRate <= 0 && targetTT.BaseNature != DocumentBaseNature.Return)
                {
                    bool sourceHasTaxAccount = sl.DocumentHeader?.TransactionType?.DefaultTaxAccountId is > 0;
                    if (sourceHasTaxAccount)
                    {
                        // Source document explicitly supports tax and had 0% rate -> preserve 0%
                        resolvedTaxRate = 0m;
                    }
                    else
                    {
                        // Converting from a tax-exempt intermediate document (e.g. Goods Receipt) to a taxable Invoice:
                        // Walk ancestor links back to the originating Order/Quote and preserve its exact TaxRate (0% or 14%, etc.)
                        decimal ancestorTaxRate = 0m;
                        bool foundAncestor = false;
                        var visitedLineIds = new HashSet<int> { sl.Id };
                        int currentLineId = sl.Id;

                        for (int depth = 0; depth < 10; depth++)
                        {
                            var priorLink = await _context.DocumentLineLinks
                                .AsNoTracking()
                                .Include(ll => ll.SourceDocumentLine!).ThenInclude(src => src.DocumentHeader!).ThenInclude(h => h.TransactionType)
                                .FirstOrDefaultAsync(ll => ll.TargetDocumentLineId == currentLineId);

                            if (priorLink?.SourceDocumentLine == null || !visitedLineIds.Add(priorLink.SourceDocumentLine.Id))
                                break;

                            foundAncestor = true;
                            ancestorTaxRate = priorLink.SourceDocumentLine.TaxRate;
                            bool ancestorHasTaxAccount = priorLink.SourceDocumentLine.DocumentHeader?.TransactionType?.DefaultTaxAccountId is > 0;
                            if (ancestorHasTaxAccount || ancestorTaxRate > 0)
                                break;

                            currentLineId = priorLink.SourceDocumentLine.Id;
                        }

                        resolvedTaxRate = foundAncestor ? ancestorTaxRate : await GetPartyDefaultTaxRateAsync();
                    }
                }

                decimal proportionalDiscount = (targetTT.BaseNature == DocumentBaseNature.Return && sl.Quantity > 0 && sl.DiscountAmount > 0)
                    ? Math.Round(sl.DiscountAmount * (selection.QuantityToConvert / sl.Quantity), 4)
                    : 0m;

                decimal lineNetForRatio = Math.Max(0m, (sl.UnitPrice * selection.QuantityToConvert) - proportionalDiscount);
                if (convertedNetByHeaderId.TryGetValue(sl.DocumentHeaderId, out var prevHeaderNet))
                    convertedNetByHeaderId[sl.DocumentHeaderId] = prevHeaderNet + lineNetForRatio;
                else
                    convertedNetByHeaderId[sl.DocumentHeaderId] = lineNetForRatio;

                newDocDto.Lines.Add(new DocumentLineDto
                {
                    ItemId = sl.ItemId,
                    UnitId = sl.UnitId,
                    ConversionRate = sl.ConversionRate,
                    Quantity = selection.QuantityToConvert,
                    UnitPrice = sl.UnitPrice,
                    DiscountAmount = proportionalDiscount,
                    TaxRate = resolvedTaxRate,
                    WarehouseId = chosenWarehouseId ?? sl.WarehouseId,
                    CostCenterId = sl.CostCenterId,
                    SourceDocumentLineId = sl.Id,
                    SerialNumbers = selection.SerialNumbers ?? new List<string>()
                });
            }

            // Copy header adjustments (e.g., vendor freight / additions / header discounts) proportionally across PO -> GR -> PI
            foreach (var sh in sourceHeaders)
            {
                if (sh.Adjustments == null || !sh.Adjustments.Any()) continue;

                decimal totalSourceLinesNet = sh.Lines?.Sum(l => Math.Max(0m, (l.UnitPrice * l.Quantity) - l.DiscountAmount)) ?? 0m;
                decimal convertedLinesNet = convertedNetByHeaderId.TryGetValue(sh.Id, out var cNet) ? cNet : 0m;
                if (convertedLinesNet <= 0m) continue;

                decimal ratio = totalSourceLinesNet > 0m ? Math.Min(1m, convertedLinesNet / totalSourceLinesNet) : 1m;

                foreach (var adj in sh.Adjustments.OrderBy(a => a.LineNumber))
                {
                    if (adj.DocumentAdjustment != null && !adj.DocumentAdjustment.IsActive) continue;

                    decimal copiedAmount = (adj.CalculationMethod == AdjustmentCalculationMethod.Percentage && adj.Percentage.HasValue && adj.Percentage.Value > 0)
                        ? Math.Round(convertedLinesNet * (adj.Percentage.Value / 100m), 4)
                        : Math.Round(adj.Amount * ratio, 4);

                    if (copiedAmount <= 0m) continue;

                    newDocDto.Adjustments.Add(new DocumentAdjustmentLineDto
                    {
                        DocumentAdjustmentId = adj.DocumentAdjustmentId,
                        AdjustmentCode = adj.DocumentAdjustment?.Code ?? "",
                        AdjustmentName = adj.DocumentAdjustment?.LocalizedName ?? "",
                        AdjustmentType = adj.AdjustmentType,
                        CalculationMethod = adj.CalculationMethod,
                        Percentage = adj.Percentage,
                        Amount = copiedAmount,
                        CurrencyId = adj.CurrencyId,
                        ExchangeRate = adj.ExchangeRate,
                        GLAccountId = adj.GLAccountId,
                        AffectsPartyBalance = adj.DocumentAdjustment?.AffectsPartyBalance ?? adj.AffectsPartyBalance,
                        Notes = adj.Notes
                    });
                }
            }

            // Create target document
            var createRes = await _docService.CreateDocumentAsync(newDocDto, userId, postImmediately: false);
            if (!createRes.Success || !createRes.DocumentId.HasValue)
            {
                return (false, createRes.Message, null, null);
            }

            int targetDocId = createRes.DocumentId.Value;

            // Link conversion headers
            foreach (var sh in sourceHeaders)
            {
                _context.DocumentConversionLinks.Add(new DocumentConversionLink
                {
                    SourceDocumentId = sh.Id,
                    TargetDocumentId = targetDocId,
                    ConversionDate = DateTime.UtcNow,
                    ConvertedByUserId = userId,
                    Notes = $"تحويل إلى مستند {createRes.DocumentNumber}"
                });
            }

            // Link conversion lines and update remaining quantities
            var targetDocLines = await _context.DocumentLines
                .Where(l => l.DocumentHeaderId == targetDocId)
                .OrderBy(l => l.LineNumber)
                .ToListAsync();

            int targetLineIdx = 0;
            foreach (var sl in sourceLines)
            {
                var selection = lineSelectionDict[sl.Id];
                if (selection.QuantityToConvert <= 0) continue;

                var targetLine = targetDocLines[targetLineIdx++];

                bool linkExists = await _context.DocumentLineLinks
                    .AnyAsync(ll => ll.SourceDocumentLineId == sl.Id && ll.TargetDocumentLineId == targetLine.Id);
                if (!linkExists)
                {
                    _context.DocumentLineLinks.Add(new DocumentLineLink
                    {
                        SourceDocumentLineId = sl.Id,
                        TargetDocumentLineId = targetLine.Id,
                        ItemId = sl.ItemId,
                        ConvertedQuantity = selection.QuantityToConvert,
                        CreatedAt = DateTime.UtcNow
                    });
                }

                // Update source line converted qty
                sl.ConvertedQuantity += selection.QuantityToConvert;
            }

            // Update source headers conversion status (batched)
            var sourceHeaderIds = sourceHeaders.Select(sh => sh.Id).ToList();
            var linesByHeader = (await _context.DocumentLines
                .Where(l => sourceHeaderIds.Contains(l.DocumentHeaderId))
                .ToListAsync())
                .GroupBy(l => l.DocumentHeaderId)
                .ToDictionary(g => g.Key, g => g.ToList());

            foreach (var sh in sourceHeaders)
            {
                var allLinesForHeader = linesByHeader.TryGetValue(sh.Id, out var hLines) ? hLines : new List<DocumentLine>();
                bool allFullyConverted = allLinesForHeader.All(l => l.RemainingQuantity == 0);
                sh.ConversionStatus = allFullyConverted
                    ? DocumentConversionStatus.FullyConverted
                    : DocumentConversionStatus.PartiallyConverted;
            }

            await _context.SaveChangesAsync();

            return (true, $"تم إنشاء المستند بنجاح بالتحويل برقم ({createRes.DocumentNumber}).", targetDocId, createRes.DocumentNumber);
        }

        public async Task<DocumentRelationshipMapDto?> GetDocumentRelationshipMapAsync(
            int documentId, string userId, int? allowedBranchId = null, bool hasAllBranches = true)
        {
            var rootDoc = await _context.DocumentHeaders
                .IgnoreQueryFilters()
                .AsNoTracking()
                .FirstOrDefaultAsync(d => d.Id == documentId);

            if (rootDoc == null)
                return null;

            if (!hasAllBranches && allowedBranchId.HasValue && allowedBranchId.Value > 0 && rootDoc.BranchId != allowedBranchId.Value)
                return null;

            // Bounded iterative BFS over DocumentConversionLinks in SQL (avoids full-table scan)
            var visited = new HashSet<int> { documentId };
            var frontier = new HashSet<int> { documentId };
            var allLinks = new List<(int SourceDocumentId, int TargetDocumentId, DateTime ConversionDate, string? Notes)>();
            var seenLinkPairs = new HashSet<(int, int)>();

            for (int hop = 0; hop < 20 && frontier.Count > 0; hop++)
            {
                var batchIds = frontier.ToList();
                var hopLinks = await _context.DocumentConversionLinks
                    .AsNoTracking()
                    .Where(l => batchIds.Contains(l.SourceDocumentId) || batchIds.Contains(l.TargetDocumentId))
                    .Select(l => new
                    {
                        l.SourceDocumentId,
                        l.TargetDocumentId,
                        l.ConversionDate,
                        l.Notes
                    })
                    .ToListAsync();

                var nextFrontier = new HashSet<int>();
                foreach (var link in hopLinks)
                {
                    if (seenLinkPairs.Add((link.SourceDocumentId, link.TargetDocumentId)))
                    {
                        allLinks.Add((link.SourceDocumentId, link.TargetDocumentId, link.ConversionDate, link.Notes));
                    }
                    if (visited.Add(link.TargetDocumentId)) nextFrontier.Add(link.TargetDocumentId);
                    if (visited.Add(link.SourceDocumentId)) nextFrontier.Add(link.SourceDocumentId);
                }
                frontier = nextFrontier;
            }

            var docsQuery = _context.DocumentHeaders
                .IgnoreQueryFilters()
                .AsNoTracking()
                .Include(d => d.TransactionType)
                .Include(d => d.Currency)
                .Include(d => d.JournalEntryHeader)
                .Where(d => visited.Contains(d.Id));

            if (!hasAllBranches && allowedBranchId.HasValue && allowedBranchId.Value > 0)
            {
                docsQuery = docsQuery.Where(d => d.BranchId == allowedBranchId.Value);
            }

            var docs = await docsQuery.ToListAsync();
            var visibleDocIds = docs.Select(d => d.Id).ToHashSet();

            // Permission check per TransactionType
            var ttIds = docs.Select(d => d.TransactionTypeId).Distinct().ToList();
            var ttPerms = new Dictionary<int, bool>();
            foreach (var ttId in ttIds)
            {
                ttPerms[ttId] = string.IsNullOrEmpty(userId) || await _ttService.HasPermissionAsync(userId, ttId, "view");
            }

            // Resolve Party info from rootDoc or first doc with PartyId
            var partyDoc = docs.FirstOrDefault(d => d.Id == documentId && d.PartyId.HasValue)
                           ?? docs.FirstOrDefault(d => d.PartyId.HasValue);

            string? partyTypeLabel = null;
            string? partyCode = null;
            string? partyName = null;

            if (partyDoc != null && partyDoc.PartyId.HasValue)
            {
                if (partyDoc.PartyType == DocumentPartyType.Customer)
                {
                    var cust = await _context.Customers.IgnoreQueryFilters().AsNoTracking()
                        .FirstOrDefaultAsync(c => c.Id == partyDoc.PartyId.Value);
                    if (cust != null)
                    {
                        partyTypeLabel = "العميل";
                        partyCode = cust.Code;
                        partyName = cust.LocalizedName;
                    }
                }
                else if (partyDoc.PartyType == DocumentPartyType.Vendor)
                {
                    var vend = await _context.Vendors.IgnoreQueryFilters().AsNoTracking()
                        .FirstOrDefaultAsync(v => v.Id == partyDoc.PartyId.Value);
                    if (vend != null)
                    {
                        partyTypeLabel = "المورد";
                        partyCode = vend.Code;
                        partyName = vend.LocalizedName;
                    }
                }
            }

            static int ResolveStageColumn(DocumentBaseNature nature) => nature switch
            {
                DocumentBaseNature.Quotation => 0,
                DocumentBaseNature.Order => 1,
                DocumentBaseNature.IssueVoucher => 2,
                DocumentBaseNature.ReceiptVoucher => 2,
                DocumentBaseNature.Transfer => 2,
                DocumentBaseNature.Adjustment => 2,
                DocumentBaseNature.Invoice => 3,
                DocumentBaseNature.Return => 4,
                _ => 6
            };

            var nodes = docs.Select(d =>
            {
                var nature = d.TransactionType?.BaseNature ?? DocumentBaseNature.Invoice;
                return new DocumentRelationshipNodeDto
                {
                    DocumentId = d.Id,
                    DocumentNumber = d.DocumentNumber,
                    DocumentDate = d.DocumentDate,
                    TransactionTypeName = d.TransactionType?.LocalizedName ?? "",
                    TransactionTypeCode = d.TransactionType?.Code ?? "",
                    Module = d.TransactionType?.Module ?? TransactionModule.Sales,
                    BaseNature = nature,
                    Status = d.Status,
                    ConversionStatus = d.ConversionStatus,
                    TotalAmountNet = d.TotalAmountNet,
                    CurrencyCode = d.Currency?.Code ?? "EGP",
                    JournalEntryId = d.JournalEntryHeaderId,
                    JournalEntryNumber = d.JournalEntryHeader?.EntryNumber,
                    StageColumn = ResolveStageColumn(nature),
                    IsCurrent = d.Id == documentId,
                    CanView = ttPerms.GetValueOrDefault(d.TransactionTypeId, true)
                };
            })
            .OrderBy(n => n.StageColumn)
            .ThenBy(n => n.DocumentDate)
            .ThenBy(n => n.DocumentId)
            .ToList();

            var edges = allLinks
                .Where(l => visibleDocIds.Contains(l.SourceDocumentId) && visibleDocIds.Contains(l.TargetDocumentId))
                .Select(l => new DocumentRelationshipEdgeDto
                {
                    SourceDocumentId = l.SourceDocumentId,
                    TargetDocumentId = l.TargetDocumentId,
                    ConversionDate = l.ConversionDate,
                    Notes = l.Notes
                })
                .DistinctBy(e => (e.SourceDocumentId, e.TargetDocumentId))
                .ToList();

            // Append Import Shipments & Landed Cost Allocations linked to any visible PO or Goods Receipt
            var linkedShipments = await _context.ImportShipments
                .IgnoreQueryFilters()
                .AsNoTracking()
                .Include(s => s.Receipts)
                .Include(s => s.PurchaseOrders)
                .Include(s => s.Expenses)
                .Include(s => s.Allocations).ThenInclude(a => a.CapitalizationJournalEntry)
                .Where(s => s.BranchId == rootDoc.BranchId &&
                            (s.Receipts.Any(r => visibleDocIds.Contains(r.ReceiptDocumentId)) ||
                             s.PurchaseOrders.Any(p => visibleDocIds.Contains(p.PurchaseOrderId))))
                .ToListAsync();

            foreach (var ship in linkedShipments)
            {
                int virtualNodeId = -ship.Id;
                var curAlloc = ship.Allocations
                    .Where(a => a.IsCurrent && a.IsApproved && !a.IsReversed)
                    .OrderByDescending(a => a.RevisionNumber)
                    .FirstOrDefault();

                nodes.Add(new DocumentRelationshipNodeDto
                {
                    DocumentId = virtualNodeId,
                    DocumentNumber = curAlloc != null ? $"{ship.ShipmentNumber} / {curAlloc.AllocationNumber}" : ship.ShipmentNumber,
                    DocumentDate = curAlloc?.AllocationDate ?? ship.ShipmentDate,
                    TransactionTypeName = curAlloc != null ? $"توزيع مصاريف استيراد (v{curAlloc.RevisionNumber})" : "شحنة استيراد (قيد التجهيز)",
                    TransactionTypeCode = "LCA",
                    Module = TransactionModule.Purchase,
                    BaseNature = DocumentBaseNature.Adjustment,
                    Status = curAlloc != null ? DocumentStatus.Posted : DocumentStatus.Draft,
                    ConversionStatus = curAlloc != null ? DocumentConversionStatus.FullyConverted : DocumentConversionStatus.Unconverted,
                    TotalAmountNet = curAlloc?.TotalAllocatedLocal ?? ship.Expenses.Sum(e => e.CapitalizableAmountLocal),
                    CurrencyCode = "EGP",
                    JournalEntryId = curAlloc?.CapitalizationJournalEntryId,
                    JournalEntryNumber = curAlloc?.CapitalizationJournalEntry?.EntryNumber,
                    StageColumn = 5,
                    IsCurrent = false,
                    CanView = true,
                    CustomUrl = $"/LandedCost/Manage/{ship.Id}"
                });

                var matchingReceipts = ship.Receipts.Where(r => visibleDocIds.Contains(r.ReceiptDocumentId)).ToList();
                if (matchingReceipts.Any())
                {
                    foreach (var r in matchingReceipts)
                    {
                        edges.Add(new DocumentRelationshipEdgeDto
                        {
                            SourceDocumentId = r.ReceiptDocumentId,
                            TargetDocumentId = virtualNodeId,
                            ConversionDate = r.LinkedAt,
                            Notes = "توزيع مصاريف استيراد"
                        });
                    }
                }
                else
                {
                    foreach (var p in ship.PurchaseOrders.Where(po => visibleDocIds.Contains(po.PurchaseOrderId)))
                    {
                        edges.Add(new DocumentRelationshipEdgeDto
                        {
                            SourceDocumentId = p.PurchaseOrderId,
                            TargetDocumentId = virtualNodeId,
                            ConversionDate = p.LinkedAt,
                            Notes = "شحنة استيراد مرتبطة"
                        });
                    }
                }
            }

            return new DocumentRelationshipMapDto
            {
                RootDocumentId = rootDoc.Id,
                RootDocumentNumber = rootDoc.DocumentNumber,
                PartyType = partyTypeLabel,
                PartyCode = partyCode,
                PartyName = partyName,
                Nodes = nodes,
                Edges = edges
            };
        }
    }
}
