using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using ERP.Application.DTOs.LandedCost;
using ERP.Application.Interfaces;
using ERP.Application.Models;
using ERP.Domain.Entities;
using ERP.Domain.Enums;
using ERP.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace ERP.Infrastructure.Services
{
    public class LandedCostService : ILandedCostService
    {
        private readonly ErpDbContext _context;
        private readonly IInventoryCostingService _costingService;
        private readonly ICurrencyRateService _currencyRateService;
        private readonly IFiscalPeriodService _fiscalPeriodService;
        private readonly IAuditService _audit;
        private readonly ICurrentUserContext _currentUser;
        private readonly ICodeSequenceService? _codeSequence;

        private static readonly ConcurrentDictionary<int, SemaphoreSlim> _shipmentLocks = new();

        public LandedCostService(
            ErpDbContext context,
            IInventoryCostingService costingService,
            ICurrencyRateService currencyRateService,
            IFiscalPeriodService fiscalPeriodService,
            IAuditService audit,
            ICurrentUserContext currentUser,
            ICodeSequenceService? codeSequence = null)
        {
            _context = context;
            _costingService = costingService;
            _currencyRateService = currencyRateService;
            _fiscalPeriodService = fiscalPeriodService;
            _audit = audit;
            _currentUser = currentUser;
            _codeSequence = codeSequence;
        }

        private static SemaphoreSlim GetShipmentLock(int shipmentId)
            => _shipmentLocks.GetOrAdd(shipmentId, _ => new SemaphoreSlim(1, 1));

        public async Task<(List<ImportShipmentListDto> Items, int TotalCount)> GetShipmentsPagedAsync(
            int branchId,
            string? search,
            int? status,
            DateTime? fromDate,
            DateTime? toDate,
            int page,
            int pageSize,
            CancellationToken ct = default)
        {
            page = Math.Max(1, page);
            pageSize = Math.Clamp(pageSize, 5, 100);

            var query = _context.ImportShipments
                .AsNoTracking()
                .Include(s => s.Branch)
                .Include(s => s.MainVendor)
                .Include(s => s.Currency)
                .Where(s => s.BranchId == branchId);

            if (!string.IsNullOrWhiteSpace(search))
            {
                var sTerm = search.Trim();
                query = query.Where(s =>
                    s.ShipmentNumber.Contains(sTerm) ||
                    (s.OriginCountry != null && s.OriginCountry.Contains(sTerm)) ||
                    (s.MainVendor != null && (s.MainVendor.NameAr.Contains(sTerm) || s.MainVendor.NameEn.Contains(sTerm))) ||
                    s.Receipts.Any(r => r.ReceiptDocument != null && r.ReceiptDocument.DocumentNumber.Contains(sTerm)) ||
                    s.PurchaseOrders.Any(p => p.PurchaseOrder != null && p.PurchaseOrder.DocumentNumber.Contains(sTerm)));
            }

            if (status.HasValue && status.Value > 0)
            {
                var st = (ImportShipmentStatus)status.Value;
                query = query.Where(s => s.Status == st);
            }

            if (fromDate.HasValue)
                query = query.Where(s => s.ShipmentDate >= fromDate.Value.Date);

            if (toDate.HasValue)
                query = query.Where(s => s.ShipmentDate <= toDate.Value.Date);

            int totalCount = await query.CountAsync(ct);

            var items = await query
                .OrderByDescending(s => s.ShipmentDate)
                .ThenByDescending(s => s.Id)
                .Skip((page - 1) * pageSize)
                .Take(pageSize)
                .Select(s => new ImportShipmentListDto
                {
                    Id = s.Id,
                    ShipmentNumber = s.ShipmentNumber,
                    ShipmentDate = s.ShipmentDate,
                    BranchId = s.BranchId,
                    BranchName = s.Branch != null ? s.Branch.NameAr : "",
                    MainVendorId = s.MainVendorId,
                    MainVendorName = s.MainVendor != null ? s.MainVendor.NameAr : null,
                    OriginCountry = s.OriginCountry,
                    CurrencyCode = s.Currency != null ? s.Currency.Code : "EGP",
                    EstimatedCost = s.EstimatedCost,
                    Status = s.Status,
                    ReceiptsCount = s.Receipts.Count,
                    ExpensesCount = s.Expenses.Count,
                    TotalExpensesLocal = s.Expenses.Sum(e => e.AmountLocal + (e.IsTaxRecoverable ? 0m : e.TaxAmountLocal)),
                    TotalCapitalizableLocal = s.Expenses.Sum(e => e.CapitalizableAmountLocal),
                    CurrentRevision = s.Allocations.Where(a => a.IsCurrent && a.IsApproved).Select(a => a.RevisionNumber).FirstOrDefault(),
                    IsApproved = s.Allocations.Any(a => a.IsCurrent && a.IsApproved)
                })
                .ToListAsync(ct);

            return (items, totalCount);
        }

        public async Task<ImportShipmentDto?> GetShipmentByIdAsync(int id, CancellationToken ct = default)
        {
            var s = await _context.ImportShipments
                .AsNoTracking()
                .AsSplitQuery()
                .Include(x => x.MainVendor)
                .Include(x => x.Currency)
                .Include(x => x.PurchaseOrders).ThenInclude(p => p.PurchaseOrder!).ThenInclude(po => po.Currency)
                .Include(x => x.Receipts).ThenInclude(r => r.ReceiptDocument!).ThenInclude(d => d.Branch)
                .Include(x => x.Receipts).ThenInclude(r => r.ReceiptDocument!).ThenInclude(d => d.Warehouse)
                .Include(x => x.Receipts).ThenInclude(r => r.ReceiptDocument!).ThenInclude(d => d.Currency)
                .Include(x => x.Receipts).ThenInclude(r => r.ReceiptDocument!).ThenInclude(d => d.Lines)
                .Include(x => x.Receipts).ThenInclude(r => r.ReceiptDocument!).ThenInclude(d => d.Adjustments).ThenInclude(a => a.DocumentAdjustment)
                .Include(x => x.Expenses).ThenInclude(e => e.Vendor)
                .Include(x => x.Expenses).ThenInclude(e => e.GLAccount)
                .Include(x => x.Expenses).ThenInclude(e => e.Currency)
                .Include(x => x.Expenses).ThenInclude(e => e.LinkedVendorInvoice)
                .Include(x => x.Allocations).ThenInclude(a => a.CapitalizationJournalEntry)
                .FirstOrDefaultAsync(x => x.Id == id, ct);

            if (s == null) return null;

            var vendorIds = s.Receipts
                .Where(r => r.ReceiptDocument?.PartyType == DocumentPartyType.Vendor && r.ReceiptDocument.PartyId.HasValue)
                .Select(r => r.ReceiptDocument!.PartyId!.Value)
                .Union(s.PurchaseOrders
                    .Where(p => p.PurchaseOrder?.PartyType == DocumentPartyType.Vendor && p.PurchaseOrder.PartyId.HasValue)
                    .Select(p => p.PurchaseOrder!.PartyId!.Value))
                .Distinct()
                .ToList();

            var vendorNames = vendorIds.Any()
                ? await _context.Vendors.AsNoTracking().Where(v => vendorIds.Contains(v.Id)).ToDictionaryAsync(v => v.Id, v => v.LocalizedName, ct)
                : new Dictionary<int, string>();

            var receiptIds = s.Receipts.Select(r => r.ReceiptDocumentId).ToList();
            var convertedLinks = receiptIds.Any()
                ? await _context.DocumentConversionLinks.AsNoTracking()
                    .Where(l => receiptIds.Contains(l.SourceDocumentId))
                    .Select(l => l.SourceDocumentId)
                    .Distinct()
                    .ToListAsync(ct)
                : new List<int>();

            var dto = new ImportShipmentDto
            {
                Id = s.Id,
                RowVersionBase64 = Convert.ToBase64String(s.RowVersion),
                BranchId = s.BranchId,
                FiscalYearId = s.FiscalYearId,
                ShipmentNumber = s.ShipmentNumber,
                ShipmentDate = s.ShipmentDate,
                MainVendorId = s.MainVendorId,
                MainVendorName = s.MainVendor?.LocalizedName,
                OriginCountry = s.OriginCountry,
                CurrencyId = s.CurrencyId,
                CurrencyCode = s.Currency?.Code ?? "EGP",
                EstimatedCost = s.EstimatedCost,
                Status = s.Status,
                Notes = s.Notes,
                PurchaseOrderIds = s.PurchaseOrders.Select(p => p.PurchaseOrderId).ToList(),
                PurchaseOrders = s.PurchaseOrders.Select(p => new ShipmentPurchaseOrderDto
                {
                    PurchaseOrderId = p.PurchaseOrderId,
                    DocumentNumber = p.PurchaseOrder?.DocumentNumber ?? "",
                    DocumentDate = p.PurchaseOrder?.DocumentDate ?? DateTime.Today,
                    VendorName = p.PurchaseOrder?.PartyId.HasValue == true && vendorNames.TryGetValue(p.PurchaseOrder.PartyId.Value, out var vn) ? vn : null,
                    CurrencyCode = p.PurchaseOrder?.Currency?.Code ?? "EGP",
                    TotalAmountNet = p.PurchaseOrder?.TotalAmountNet ?? 0m
                }).ToList(),
                Receipts = s.Receipts.Select(r =>
                {
                    var doc = r.ReceiptDocument!;
                    var nonServiceLines = doc.Lines.Where(l => l.Quantity > 0).ToList();
                    decimal origVal = nonServiceLines.Sum(l => l.BaseTotalCost ?? l.TotalCost);
                    decimal currCost = nonServiceLines.Sum(l => l.TotalCost);
                    decimal allocCost = nonServiceLines.Sum(l => l.LandedCostAllocated);
                    decimal docRate = doc.ExchangeRate > 0 ? doc.ExchangeRate : 1m;
                    var partyAdds = doc.Adjustments
                        .Where(a => a.AdjustmentType == AdjustmentType.Addition && a.AffectsPartyBalance && a.Amount > 0)
                        .ToList();
                    decimal existingAddForeign = partyAdds.Any()
                        ? partyAdds.Sum(a => a.Amount)
                        : doc.TotalAdditions;
                    decimal existingAddLocal = Math.Round(existingAddForeign * docRate, 4);
                    string? addSummary = partyAdds.Any()
                        ? string.Join("، ", partyAdds.Select(a => $"{a.DocumentAdjustment?.LocalizedName ?? "إضافة"}: {a.Amount:N2}"))
                        : (doc.TotalAdditions > 0 ? $"إضافات المستند: {doc.TotalAdditions:N2}" : null);

                    return new ShipmentReceiptDto
                    {
                        Id = r.Id,
                        ReceiptDocumentId = r.ReceiptDocumentId,
                        DocumentNumber = doc.DocumentNumber,
                        DocumentDate = doc.DocumentDate,
                        VendorName = doc.PartyId.HasValue && vendorNames.TryGetValue(doc.PartyId.Value, out var vn) ? vn : null,
                        BranchName = doc.Branch?.LocalizedName ?? "",
                        WarehouseName = doc.Warehouse?.LocalizedName ?? "",
                        ItemsCount = nonServiceLines.Count,
                        TotalQuantity = nonServiceLines.Sum(l => l.Quantity * (l.ConversionRate > 0 ? l.ConversionRate : 1m)),
                        OriginalGoodsValueLocal = origVal,
                        CurrentTotalCostLocal = currCost,
                        AllocatedLandedCostLocal = allocCost,
                        ExistingAdditionsForeign = existingAddForeign,
                        ExistingAdditionsLocal = existingAddLocal,
                        CurrencyCode = doc.Currency?.Code,
                        ExistingAdditionsSummary = addSummary,
                        InvoiceStatus = convertedLinks.Contains(doc.Id) ? "مفوتر" : "غير مفوتر",
                        AllocationStatus = allocCost > 0 ? "تم التوزيع" : "غير موزع"
                    };
                }).ToList(),
                Expenses = s.Expenses.OrderBy(e => e.LineNumber).Select(e => new ImportShipmentExpenseDto
                {
                    Id = e.Id,
                    ImportShipmentId = e.ImportShipmentId,
                    LineNumber = e.LineNumber,
                    ExpenseType = e.ExpenseType,
                    Description = e.Description,
                    VendorId = e.VendorId,
                    VendorName = e.Vendor?.LocalizedName,
                    LinkedVendorInvoiceId = e.LinkedVendorInvoiceId,
                    LinkedVendorInvoiceNumber = e.LinkedVendorInvoice?.DocumentNumber,
                    GeneratedVendorInvoiceId = e.GeneratedVendorInvoiceId,
                    InvoiceNumber = e.InvoiceNumber,
                    InvoiceDate = e.InvoiceDate,
                    ReferenceNumber = e.ReferenceNumber,
                    GLAccountId = e.GLAccountId,
                    GLAccountName = e.GLAccount != null ? $"{e.GLAccount.Code} - {e.GLAccount.LocalizedName}" : null,
                    CurrencyId = e.CurrencyId,
                    CurrencyCode = e.Currency?.Code,
                    AmountForeign = e.AmountForeign,
                    ExchangeRate = e.ExchangeRate,
                    AmountLocal = e.AmountLocal,
                    TaxRate = e.TaxRate,
                    TaxAmountForeign = e.TaxAmountForeign,
                    TaxAmountLocal = e.TaxAmountLocal,
                    IsTaxRecoverable = e.IsTaxRecoverable,
                    IsCapitalizable = e.IsCapitalizable,
                    AllocationMethod = e.AllocationMethod,
                    CapitalizableAmountLocal = e.CapitalizableAmountLocal,
                    Notes = e.Notes
                }).ToList(),
                Allocations = s.Allocations.OrderByDescending(a => a.RevisionNumber).Select(a => new LandedCostAllocationSummaryDto
                {
                    Id = a.Id,
                    AllocationNumber = a.AllocationNumber,
                    RevisionNumber = a.RevisionNumber,
                    AllocationDate = a.AllocationDate,
                    IsCurrent = a.IsCurrent,
                    IsApproved = a.IsApproved,
                    IsReversed = a.IsReversed,
                    TotalCapitalizableExpensesLocal = a.TotalCapitalizableExpensesLocal,
                    TotalNonCapitalizableExpensesLocal = a.TotalNonCapitalizableExpensesLocal,
                    TotalAllocatedLocal = a.TotalAllocatedLocal,
                    NetAllocationDeltaLocal = a.NetAllocationDeltaLocal,
                    CapitalizationJournalEntryId = a.CapitalizationJournalEntryId,
                    CapitalizationJournalEntryNumber = a.CapitalizationJournalEntry?.EntryNumber,
                    ApprovedByUserId = a.ApprovedByUserId,
                    ApprovedAt = a.ApprovedAt
                }).ToList()
            };

            return dto;
        }

        public async Task<(bool Success, string Message, int? ShipmentId)> SaveShipmentAsync(
            ImportShipmentDto dto,
            string userId,
            CancellationToken ct = default)
        {
            if (dto.BranchId <= 0) dto.BranchId = _currentUser.BranchId;
            if (dto.FiscalYearId <= 0) dto.FiscalYearId = _currentUser.FiscalYearId;

            if (dto.BranchId <= 0)
                return (false, "يرجى تحديد الفرع.", null);

            if (dto.FiscalYearId <= 0)
            {
                var fy = await _context.FiscalYears.AsNoTracking().FirstOrDefaultAsync(f => f.IsActive && !f.IsClosed, ct);
                if (fy == null) return (false, "لا توجد سنة مالية نشطة ومفتوحة.", null);
                dto.FiscalYearId = fy.Id;
            }

            ImportShipment entity;
            if (dto.Id <= 0)
            {
                string number = string.IsNullOrWhiteSpace(dto.ShipmentNumber)
                    ? await GenerateNextShipmentNumberAsync(dto.BranchId, dto.FiscalYearId, ct)
                    : dto.ShipmentNumber.Trim();

                bool exists = await _context.ImportShipments.AnyAsync(s => s.BranchId == dto.BranchId && s.ShipmentNumber == number, ct);
                if (exists)
                    return (false, $"رقم الشحنة ({number}) مستخدم بالفعل في هذا الفرع.", null);

                entity = new ImportShipment
                {
                    BranchId = dto.BranchId,
                    FiscalYearId = dto.FiscalYearId,
                    ShipmentNumber = number,
                    ShipmentDate = dto.ShipmentDate.Date,
                    MainVendorId = dto.MainVendorId,
                    OriginCountry = dto.OriginCountry?.Trim(),
                    CurrencyId = dto.CurrencyId > 0 ? dto.CurrencyId : 1,
                    EstimatedCost = dto.EstimatedCost,
                    Status = ImportShipmentStatus.Draft,
                    Notes = dto.Notes?.Trim(),
                    CreatedByUserId = userId,
                    CreatedAt = DateTime.UtcNow
                };

                _context.ImportShipments.Add(entity);
                await _context.SaveChangesAsync(ct);

                await _audit.LogAsync(new AuditLogEntry
                {
                    Action = AuditAction.Create,
                    ScreenCode = "IMP_LANDED_COST",
                    ScreenName = "شحنات الاستيراد وتوزيع المصاريف",
                    ModuleName = "المشتريات والاستيراد",
                    EntityName = "ImportShipment",
                    EntityId = entity.Id.ToString(),
                    Description = $"إنشاء شحنة استيراد جديدة رقم {entity.ShipmentNumber}"
                });
            }
            else
            {
                entity = await _context.ImportShipments
                    .Include(s => s.PurchaseOrders)
                    .Include(s => s.Receipts)
                    .Include(s => s.Expenses)
                    .Include(s => s.Allocations)
                    .FirstOrDefaultAsync(s => s.Id == dto.Id, ct)
                    ?? throw new InvalidOperationException("الشحنة غير موجودة.");

                entity.ShipmentDate = dto.ShipmentDate.Date;
                entity.MainVendorId = dto.MainVendorId;
                entity.OriginCountry = dto.OriginCountry?.Trim();
                entity.CurrencyId = dto.CurrencyId > 0 ? dto.CurrencyId : entity.CurrencyId;
                entity.EstimatedCost = dto.EstimatedCost;
                entity.Notes = dto.Notes?.Trim();
                entity.UpdatedAt = DateTime.UtcNow;

                RecalculateShipmentStatus(entity);
                await _context.SaveChangesAsync(ct);

                await _audit.LogAsync(new AuditLogEntry
                {
                    Action = AuditAction.Update,
                    ScreenCode = "IMP_LANDED_COST",
                    ScreenName = "شحنات الاستيراد وتوزيع المصاريف",
                    ModuleName = "المشتريات والاستيراد",
                    EntityName = "ImportShipment",
                    EntityId = entity.Id.ToString(),
                    Description = $"تحديث بيانات شحنة الاستيراد رقم {entity.ShipmentNumber}"
                });
            }

            return (true, "تم حفظ بيانات الشحنة بنجاح.", entity.Id);
        }

        public async Task<(bool Success, string Message)> DeleteShipmentAsync(
            int shipmentId,
            string userId,
            CancellationToken ct = default)
        {
            var shipment = await _context.ImportShipments
                .Include(s => s.Allocations)
                .Include(s => s.Expenses)
                .FirstOrDefaultAsync(s => s.Id == shipmentId, ct);

            if (shipment == null)
                return (false, "الشحنة غير موجودة.");

            if (shipment.Allocations.Any(a => a.IsApproved && !a.IsReversed))
                return (false, "لا يمكن حذف شحنة تم اعتماد توزيع مصاريفها وتحديث المخزون.");

            if (shipment.Expenses.Any(e => e.JournalEntryHeaderId.HasValue))
                return (false, "لا يمكن حذف شحنة تحتوي على مصروفات مرحلة محاسبياً.");

            string num = shipment.ShipmentNumber;
            _context.ImportShipments.Remove(shipment);
            await _context.SaveChangesAsync(ct);

            await _audit.LogAsync(new AuditLogEntry
            {
                Action = AuditAction.Delete,
                ScreenCode = "IMP_LANDED_COST",
                ScreenName = "شحنات الاستيراد وتوزيع المصاريف",
                ModuleName = "المشتريات والاستيراد",
                EntityName = "ImportShipment",
                EntityId = shipmentId.ToString(),
                Description = $"حذف شحنة استيراد رقم {num}"
            });

            return (true, $"تم حذف الشحنة ({num}) بنجاح.");
        }

        public async Task<(bool Success, string Message)> LinkPurchaseOrderAsync(
            int shipmentId,
            int purchaseOrderId,
            string userId,
            CancellationToken ct = default)
        {
            var shipment = await _context.ImportShipments.FirstOrDefaultAsync(s => s.Id == shipmentId, ct);
            if (shipment == null) return (false, "الشحنة غير موجودة.");

            var po = await _context.DocumentHeaders
                .Include(d => d.TransactionType)
                .FirstOrDefaultAsync(d => d.Id == purchaseOrderId, ct);
            if (po == null) return (false, "أمر الشراء غير موجود.");
            if (po.BranchId != shipment.BranchId) return (false, "لا يمكن ربط أمر شراء من فرع مختلف عن فرع الشحنة.");

            bool already = await _context.ImportShipmentPurchaseOrders
                .AnyAsync(p => p.ImportShipmentId == shipmentId && p.PurchaseOrderId == purchaseOrderId, ct);
            if (already) return (false, "أمر الشراء مرتبط بهذه الشحنة بالفعل.");

            _context.ImportShipmentPurchaseOrders.Add(new ImportShipmentPurchaseOrder
            {
                ImportShipmentId = shipmentId,
                PurchaseOrderId = purchaseOrderId,
                LinkedAt = DateTime.UtcNow,
                LinkedByUserId = userId
            });

            if (shipment.Status == ImportShipmentStatus.Draft)
                shipment.Status = ImportShipmentStatus.AwaitingReceipts;

            await _context.SaveChangesAsync(ct);
            return (true, $"تم ربط أمر الشراء ({po.DocumentNumber}) بالشحنة بنجاح.");
        }

        public async Task<(bool Success, string Message)> UnlinkPurchaseOrderAsync(
            int shipmentId,
            int purchaseOrderId,
            string userId,
            CancellationToken ct = default)
        {
            var shipment = await _context.ImportShipments
                .Include(s => s.PurchaseOrders)
                .Include(s => s.Receipts)
                .Include(s => s.Expenses)
                .Include(s => s.Allocations)
                .FirstOrDefaultAsync(s => s.Id == shipmentId, ct);
            if (shipment == null) return (false, "الشحنة غير موجودة.");

            if (shipment.Allocations.Any(a => a.IsCurrent && a.IsApproved))
                return (false, "لا يمكن حذف أمر شراء بعد اعتماد التوزيع.");

            var link = shipment.PurchaseOrders.FirstOrDefault(p => p.PurchaseOrderId == purchaseOrderId);
            if (link == null) return (false, "أمر الشراء غير مرتبط بهذه الشحنة.");

            _context.ImportShipmentPurchaseOrders.Remove(link);
            await _context.SaveChangesAsync(ct);

            RecalculateShipmentStatus(shipment);
            await _context.SaveChangesAsync(ct);

            return (true, "تم فك ربط أمر الشراء من الشحنة بنجاح.");
        }

        public async Task<(bool Success, string Message)> LinkReceiptAsync(
            int shipmentId,
            int receiptDocumentId,
            string userId,
            CancellationToken ct = default)
        {
            var shipment = await _context.ImportShipments
                .Include(s => s.Receipts)
                .Include(s => s.Expenses)
                .Include(s => s.Allocations)
                .FirstOrDefaultAsync(s => s.Id == shipmentId, ct);
            if (shipment == null) return (false, "الشحنة غير موجودة.");

            var receipt = await _context.DocumentHeaders
                .Include(d => d.TransactionType)
                .Include(d => d.Lines)
                .FirstOrDefaultAsync(d => d.Id == receiptDocumentId, ct);

            if (receipt == null) return (false, "إذن الاستلام غير موجود.");
            if (receipt.BranchId != shipment.BranchId)
                return (false, "لا يمكن ربط إذن استلام من فرع غير مصرح به أو مختلف عن فرع الشحنة.");
            if (receipt.Status != DocumentStatus.Posted)
                return (false, "يجب أن يكون إذن الاستلام معتمداً (مرحلاً) قبل ربطه بالشحنة.");

            bool isInbound = receipt.InventoryEffect == InventoryEffect.ReceiveStock ||
                             receipt.TransactionType?.InventoryEffect == InventoryEffect.ReceiveStock;
            if (!isInbound)
                return (false, "المستند المختار ليس مستند استلام مخزني.");

            if (!receipt.Lines.Any(l => l.Quantity > 0))
                return (false, "لا توجد كميات مستلمة فعلياً في هذا الإذن.");

            bool duplicateInSameShipment = shipment.Receipts.Any(r => r.ReceiptDocumentId == receiptDocumentId);
            if (duplicateInSameShipment)
                return (false, $"إذن الاستلام ({receipt.DocumentNumber}) مضاف بالفعل لهذه الشحنة.");

            _context.ImportShipmentReceipts.Add(new ImportShipmentReceipt
            {
                ImportShipmentId = shipmentId,
                ReceiptDocumentId = receiptDocumentId,
                LinkedAt = DateTime.UtcNow,
                LinkedByUserId = userId
            });

            await _context.SaveChangesAsync(ct);

            // Refresh status
            await _context.Entry(shipment).Collection(s => s.Receipts).LoadAsync(ct);
            RecalculateShipmentStatus(shipment);
            await _context.SaveChangesAsync(ct);

            await _audit.LogAsync(new AuditLogEntry
            {
                Action = AuditAction.Update,
                ScreenCode = "IMP_LANDED_COST",
                ScreenName = "شحنات الاستيراد وتوزيع المصاريف",
                ModuleName = "المشتريات والاستيراد",
                EntityName = "ImportShipment",
                EntityId = shipment.Id.ToString(),
                Description = $"ربط إذن الاستلام رقم ({receipt.DocumentNumber}) بالشحنة ({shipment.ShipmentNumber})"
            });

            return (true, $"تم ربط إذن الاستلام ({receipt.DocumentNumber}) بالشحنة بنجاح.");
        }

        public async Task<(bool Success, string Message)> UnlinkReceiptAsync(
            int shipmentId,
            int receiptDocumentId,
            string userId,
            CancellationToken ct = default)
        {
            var shipment = await _context.ImportShipments
                .Include(s => s.Receipts)
                .Include(s => s.Expenses)
                .Include(s => s.Allocations)
                .FirstOrDefaultAsync(s => s.Id == shipmentId, ct);
            if (shipment == null) return (false, "الشحنة غير موجودة.");

            var link = shipment.Receipts.FirstOrDefault(r => r.ReceiptDocumentId == receiptDocumentId);
            if (link == null) return (false, "إذن الاستلام غير مرتبط بهذه الشحنة.");

            bool hasApprovedAlloc = shipment.Allocations.Any(a => a.IsCurrent && a.IsApproved);
            if (hasApprovedAlloc)
                return (false, "لا يمكن استبعاد إذن استلام بعد اعتماد التوزيع إلا عبر إعادة توزيع مصرح بها.");

            _context.ImportShipmentReceipts.Remove(link);
            await _context.SaveChangesAsync(ct);

            RecalculateShipmentStatus(shipment);
            await _context.SaveChangesAsync(ct);

            return (true, "تم استبعاد إذن الاستلام من الشحنة بنجاح.");
        }

        public async Task<(bool Success, string Message, int? ExpenseId)> SaveExpenseAsync(
            ImportShipmentExpenseDto dto,
            string userId,
            CancellationToken ct = default)
        {
            var shipment = await _context.ImportShipments
                .Include(s => s.Receipts).ThenInclude(r => r.ReceiptDocument!).ThenInclude(d => d.Lines)
                .Include(s => s.Expenses)
                .Include(s => s.Allocations)
                .FirstOrDefaultAsync(s => s.Id == dto.ImportShipmentId, ct);

            if (shipment == null) return (false, "الشحنة غير موجودة.", null);
            if (dto.Id > 0 && shipment.Allocations.Any(a => a.IsCurrent && a.IsApproved))
                return (false, "لا يمكن تعديل مصروف بعد اعتماد توزيع تكلفة الاستيراد؛ يرجى إضافة مصروف جديد وإعادة التوزيع أو عكس الاعتماد أولاً.", null);
            if (string.IsNullOrWhiteSpace(dto.Description)) return (false, "يرجى إدخال وصف المصروف.", null);
            if (dto.AmountForeign <= 0) return (false, "يجب أن يكون مبلغ المصروف أكبر من صفر.", null);

            // Auto-resolve GLAccountId when capitalizable & charged to a Vendor (Debit = Inventory, Credit = Vendor)
            if (dto.GLAccountId <= 0)
            {
                if (dto.IsCapitalizable && dto.VendorId.HasValue && dto.VendorId.Value > 0)
                {
                    dto.GLAccountId = await ResolveInventoryAccountIdAsync(shipment, ct);
                }

                if (dto.GLAccountId <= 0)
                {
                    return (false, dto.VendorId.HasValue
                        ? "يرجى اختيار حساب المصروف المباشر."
                        : "يرجى اختيار حساب السداد (الخزينة / البنك / الحساب الدائن).", null);
                }
            }

            dto.LinkedVendorInvoiceId = null;

            DateTime rateDate = dto.InvoiceDate ?? shipment.ShipmentDate;
            decimal rate = dto.ExchangeRate;
            if (dto.CurrencyId <= 1)
            {
                dto.CurrencyId = 1;
                rate = 1m;
            }
            else if (rate <= 0)
            {
                var rateRes = await _currencyRateService.ResolveExchangeRateAsync(dto.CurrencyId, rateDate);
                if (!rateRes.Success || rateRes.Rate <= 0)
                    return (false, rateRes.Message ?? "لم يتم العثور على سعر صرف صالح للعملة في أو قبل تاريخ المستند.", null);
                rate = rateRes.Rate;
            }

            decimal amountLocal = Math.Round(dto.AmountForeign * rate, 4);
            decimal taxForeign = dto.TaxAmountForeign > 0
                ? dto.TaxAmountForeign
                : (dto.TaxRate > 0 ? Math.Round(dto.AmountForeign * dto.TaxRate / 100m, 4) : 0m);
            decimal taxLocal = Math.Round(taxForeign * rate, 4);
            decimal capLocal = dto.IsCapitalizable
                ? amountLocal + (dto.IsTaxRecoverable ? 0m : taxLocal)
                : 0m;

            ImportShipmentExpense exp;
            if (dto.Id <= 0)
            {
                int nextLine = shipment.Expenses.Any() ? shipment.Expenses.Max(e => e.LineNumber) + 1 : 1;
                exp = new ImportShipmentExpense
                {
                    BranchId = shipment.BranchId,
                    ImportShipmentId = shipment.Id,
                    LineNumber = nextLine,
                    ExpenseType = dto.ExpenseType,
                    Description = dto.Description.Trim(),
                    VendorId = dto.VendorId,
                    LinkedVendorInvoiceId = dto.LinkedVendorInvoiceId,
                    InvoiceNumber = dto.InvoiceNumber?.Trim(),
                    InvoiceDate = dto.InvoiceDate,
                    ReferenceNumber = dto.ReferenceNumber?.Trim(),
                    GLAccountId = dto.GLAccountId,
                    CurrencyId = dto.CurrencyId,
                    AmountForeign = dto.AmountForeign,
                    ExchangeRate = rate,
                    AmountLocal = amountLocal,
                    TaxRate = dto.TaxRate,
                    TaxAmountForeign = taxForeign,
                    TaxAmountLocal = taxLocal,
                    IsTaxRecoverable = dto.IsTaxRecoverable,
                    IsCapitalizable = dto.IsCapitalizable,
                    AllocationMethod = dto.AllocationMethod,
                    CapitalizableAmountLocal = capLocal,
                    Notes = dto.Notes?.Trim(),
                    CreatedByUserId = userId,
                    CreatedAt = DateTime.UtcNow
                };
                _context.ImportShipmentExpenses.Add(exp);
            }
            else
            {
                exp = shipment.Expenses.FirstOrDefault(e => e.Id == dto.Id)
                    ?? throw new InvalidOperationException("بند المصروف غير موجود.");

                exp.ExpenseType = dto.ExpenseType;
                exp.Description = dto.Description.Trim();
                exp.VendorId = dto.VendorId;
                exp.LinkedVendorInvoiceId = dto.LinkedVendorInvoiceId;
                exp.InvoiceNumber = dto.InvoiceNumber?.Trim();
                exp.InvoiceDate = dto.InvoiceDate;
                exp.ReferenceNumber = dto.ReferenceNumber?.Trim();
                exp.GLAccountId = dto.GLAccountId;
                exp.CurrencyId = dto.CurrencyId;
                exp.AmountForeign = dto.AmountForeign;
                exp.ExchangeRate = rate;
                exp.AmountLocal = amountLocal;
                exp.TaxRate = dto.TaxRate;
                exp.TaxAmountForeign = taxForeign;
                exp.TaxAmountLocal = taxLocal;
                exp.IsTaxRecoverable = dto.IsTaxRecoverable;
                exp.IsCapitalizable = dto.IsCapitalizable;
                exp.AllocationMethod = dto.AllocationMethod;
                exp.CapitalizableAmountLocal = capLocal;
                exp.Notes = dto.Notes?.Trim();
                exp.UpdatedAt = DateTime.UtcNow;
            }

            await _context.SaveChangesAsync(ct);

            await _context.Entry(shipment).Collection(s => s.Expenses).LoadAsync(ct);
            RecalculateShipmentStatus(shipment);
            await _context.SaveChangesAsync(ct);

            await _audit.LogAsync(new AuditLogEntry
            {
                Action = dto.Id <= 0 ? AuditAction.Create : AuditAction.Update,
                ScreenCode = "IMP_LANDED_COST",
                ScreenName = "شحنات الاستيراد وتوزيع المصاريف",
                ModuleName = "المشتريات والاستيراد",
                EntityName = "ImportShipmentExpense",
                EntityId = exp.Id.ToString(),
                Description = $"{(dto.Id <= 0 ? "إضافة" : "تعديل")} مصروف ({exp.Description}) بمبلغ محلي {exp.AmountLocal:N2} على الشحنة {shipment.ShipmentNumber}"
            });

            return (true, "تم حفظ المصروف بنجاح.", exp.Id);
        }

        public async Task<(bool Success, string Message)> DeleteExpenseAsync(
            int expenseId,
            string userId,
            CancellationToken ct = default)
        {
            var exp = await _context.ImportShipmentExpenses
                .Include(e => e.ImportShipment!).ThenInclude(s => s.Allocations)
                .FirstOrDefaultAsync(e => e.Id == expenseId, ct);

            if (exp == null) return (false, "المصروف غير موجود.");
            if (exp.ImportShipment != null && exp.ImportShipment.Allocations.Any(a => a.IsCurrent && a.IsApproved))
                return (false, "لا يمكن حذف مصروف بعد اعتماد توزيع تكلفة الاستيراد؛ يرجى عكس الاعتماد أولاً.");

            _context.ImportShipmentExpenses.Remove(exp);
            await _context.SaveChangesAsync(ct);
            return (true, "تم حذف المصروف بنجاح.");
        }

        public async Task<(bool Success, string Message, LandedCostPreviewResultDto? Preview)> CalculatePreviewAsync(
            int shipmentId,
            List<ManualAllocationOverrideDto>? manualOverrides = null,
            CancellationToken ct = default)
        {
            var shipment = await _context.ImportShipments
                .AsNoTracking()
                .Include(s => s.Receipts).ThenInclude(r => r.ReceiptDocument!).ThenInclude(d => d.Warehouse)
                .Include(s => s.Receipts).ThenInclude(r => r.ReceiptDocument!).ThenInclude(d => d.Lines).ThenInclude(l => l.Item)
                .Include(s => s.Receipts).ThenInclude(r => r.ReceiptDocument!).ThenInclude(d => d.Lines).ThenInclude(l => l.Warehouse)
                .Include(s => s.Expenses)
                .Include(s => s.Allocations)
                .FirstOrDefaultAsync(s => s.Id == shipmentId, ct);

            if (shipment == null)
                return (false, "الشحنة غير موجودة.", null);

            if (!shipment.Receipts.Any())
                return (false, "يرجى ربط إذن استلام معتمد واحد على الأقل بالشحنة قبل حساب التوزيع.", null);

            var receiptLines = shipment.Receipts
                .SelectMany(r => r.ReceiptDocument!.Lines
                    .Where(l => l.Quantity > 0 && (l.Item == null || !l.Item.IsService))
                    .Select(l => new
                    {
                        ReceiptDoc = r.ReceiptDocument!,
                        Line = l
                    }))
                .ToList();

            if (!receiptLines.Any())
                return (false, "لا توجد أصناف مخزنية مستلمة في أذون الاستلام المرتبطة.", null);

            var preview = new LandedCostPreviewResultDto
            {
                ImportShipmentId = shipment.Id,
                ShipmentNumber = shipment.ShipmentNumber,
                CurrentRevision = shipment.Allocations.Where(a => a.IsApproved).Select(a => a.RevisionNumber).DefaultIfEmpty(0).Max()
            };

            var lineMap = new Dictionary<int, LandedCostPreviewLineDto>();
            foreach (var entry in receiptLines)
            {
                var l = entry.Line;
                var doc = entry.ReceiptDoc;
                decimal conv = l.ConversionRate > 0 ? l.ConversionRate : 1m;
                decimal qtyBase = l.Quantity * conv;
                decimal rate = doc.ExchangeRate > 0 ? doc.ExchangeRate : 1m;

                decimal baseTotal = l.BaseTotalCost ?? (l.TotalCost > 0
                    ? Math.Max(0m, l.TotalCost - l.LandedCostAllocated)
                    : Math.Round(((l.UnitPrice * l.Quantity) - l.DiscountAmount) * rate, 4));
                decimal baseUnit = qtyBase > 0 ? Math.Round(baseTotal / qtyBase, 4) : 0m;

                int whId = l.WarehouseId ?? doc.WarehouseId ?? 0;
                string whName = l.Warehouse?.LocalizedName ?? doc.Warehouse?.LocalizedName ?? "";

                var pl = new LandedCostPreviewLineDto
                {
                    ReceiptDocumentId = doc.Id,
                    ReceiptDocumentNumber = doc.DocumentNumber,
                    ReceiptDocumentLineId = l.Id,
                    ItemId = l.ItemId,
                    ItemCode = l.Item?.Code ?? "",
                    ItemName = l.Item?.LocalizedName ?? "",
                    WarehouseId = whId,
                    WarehouseName = whName,
                    QuantityBase = qtyBase,
                    WeightTotal = qtyBase * (l.Item?.Weight ?? 0m),
                    VolumeTotal = qtyBase * (l.Item?.Volume ?? 0m),
                    BaseUnitCostLocal = baseUnit,
                    BaseTotalCostLocal = baseTotal,
                    PreviousAllocatedCostLocal = l.LandedCostAllocated
                };
                lineMap[l.Id] = pl;
                preview.Lines.Add(pl);
            }

            var overrideDict = (manualOverrides ?? new List<ManualAllocationOverrideDto>())
                .ToDictionary(o => (o.ImportShipmentExpenseId, o.ReceiptDocumentLineId), o => o.AllocatedAmountLocal);

            foreach (var exp in shipment.Expenses.OrderBy(e => e.LineNumber))
            {
                if (!exp.IsCapitalizable || exp.CapitalizableAmountLocal <= 0)
                {
                    preview.TotalNonCapitalizableExpensesLocal += exp.AmountLocal + (exp.IsTaxRecoverable ? 0m : exp.TaxAmountLocal);
                    continue;
                }

                decimal targetAmount = exp.CapitalizableAmountLocal;
                preview.TotalCapitalizableExpensesLocal += targetAmount;

                if (exp.AllocationMethod == LandedCostAllocationMethod.Manual)
                {
                    decimal manualSum = 0m;
                    foreach (var pl in preview.Lines)
                    {
                        decimal amt = overrideDict.TryGetValue((exp.Id, pl.ReceiptDocumentLineId), out var ov) ? ov : 0m;
                        if (amt < 0)
                            return (false, $"لا يمكن أن يكون نصيب الصنف ({pl.ItemName}) في المصروف ({exp.Description}) سالباً.", null);

                        manualSum += amt;
                        AddShareToLine(pl, exp.ExpenseType, amt);
                        preview.Details.Add(new LandedCostPreviewDetailDto
                        {
                            ImportShipmentExpenseId = exp.Id,
                            ExpenseDescription = exp.Description,
                            ExpenseType = exp.ExpenseType,
                            ReceiptDocumentLineId = pl.ReceiptDocumentLineId,
                            ReceiptDocumentNumber = pl.ReceiptDocumentNumber,
                            ItemName = pl.ItemName,
                            AllocationMethod = exp.AllocationMethod,
                            BasisValue = amt,
                            AllocatedAmountLocal = amt,
                            IsManualOverride = true
                        });
                    }

                    if (Math.Abs(manualSum - targetAmount) > 0.01m)
                    {
                        return (false, $"في التوزيع اليدوي للمصروف ({exp.Description}): مجموع المبالغ الموزعة ({manualSum:N4}) لا يساوي إجمالي المصروف ({targetAmount:N4}).", null);
                    }
                }
                else
                {
                    var bases = new List<(LandedCostPreviewLineDto Line, decimal Basis)>();
                    foreach (var pl in preview.Lines)
                    {
                        decimal basis = exp.AllocationMethod switch
                        {
                            LandedCostAllocationMethod.ByValue => pl.BaseTotalCostLocal,
                            LandedCostAllocationMethod.ByQuantity => pl.QuantityBase,
                            LandedCostAllocationMethod.ByWeight => pl.WeightTotal,
                            LandedCostAllocationMethod.ByVolume => pl.VolumeTotal,
                            LandedCostAllocationMethod.EquallyByItems => 1m,
                            LandedCostAllocationMethod.EquallyByUnits => pl.QuantityBase,
                            _ => pl.BaseTotalCostLocal
                        };
                        bases.Add((pl, basis));
                    }

                    decimal totalBasis = bases.Sum(b => b.Basis);
                    if (totalBasis <= 0)
                    {
                        if (exp.AllocationMethod == LandedCostAllocationMethod.ByWeight || exp.AllocationMethod == LandedCostAllocationMethod.ByVolume)
                        {
                            preview.Warnings.Add($"الأصناف لا تحتوي على قيم {(exp.AllocationMethod == LandedCostAllocationMethod.ByWeight ? "وزن" : "حجم")}؛ تم التوزيع تلقائياً حسب الكمية للمصروف ({exp.Description}).");
                            bases = preview.Lines.Select(pl => (pl, pl.QuantityBase)).ToList();
                            totalBasis = bases.Sum(b => b.Basis);
                        }
                        else
                        {
                            bases = preview.Lines.Select(pl => (pl, 1m)).ToList();
                            totalBasis = bases.Sum(b => b.Basis);
                        }
                    }

                    decimal runningAllocated = 0m;
                    for (int i = 0; i < bases.Count; i++)
                    {
                        var (pl, basis) = bases[i];
                        decimal allocated = (i == bases.Count - 1)
                            ? Math.Round(targetAmount - runningAllocated, 4)
                            : Math.Round(targetAmount * (basis / totalBasis), 4);

                        runningAllocated += allocated;
                        AddShareToLine(pl, exp.ExpenseType, allocated);

                        preview.Details.Add(new LandedCostPreviewDetailDto
                        {
                            ImportShipmentExpenseId = exp.Id,
                            ExpenseDescription = exp.Description,
                            ExpenseType = exp.ExpenseType,
                            ReceiptDocumentLineId = pl.ReceiptDocumentLineId,
                            ReceiptDocumentNumber = pl.ReceiptDocumentNumber,
                            ItemName = pl.ItemName,
                            AllocationMethod = exp.AllocationMethod,
                            BasisValue = basis,
                            AllocatedAmountLocal = allocated,
                            IsManualOverride = false
                        });
                    }
                }
            }

            foreach (var pl in preview.Lines)
            {
                pl.TotalAllocatedCostLocal = pl.FreightShareLocal + pl.CustomsShareLocal + pl.InsuranceShareLocal + pl.OtherExpensesShareLocal;
                pl.FinalTotalCostLocal = pl.BaseTotalCostLocal + pl.TotalAllocatedCostLocal;
                pl.FinalUnitCostLocal = pl.QuantityBase > 0 ? Math.Round(pl.FinalTotalCostLocal / pl.QuantityBase, 4) : 0m;
                pl.CostDeltaLocal = pl.TotalAllocatedCostLocal - pl.PreviousAllocatedCostLocal;
            }

            preview.TotalPreviousAllocatedLocal = preview.Lines.Sum(l => l.PreviousAllocatedCostLocal);
            preview.NetDeltaLocal = preview.Lines.Sum(l => l.CostDeltaLocal);

            return (true, "تم حساب معاينة التوزيع بنجاح.", preview);
        }

        private static void AddShareToLine(LandedCostPreviewLineDto line, ImportExpenseType type, decimal amount)
        {
            switch (type)
            {
                case ImportExpenseType.OceanFreight:
                case ImportExpenseType.AirFreight:
                case ImportExpenseType.InlandTransport:
                    line.FreightShareLocal += amount;
                    break;
                case ImportExpenseType.CustomsDuties:
                case ImportExpenseType.CustomsClearance:
                    line.CustomsShareLocal += amount;
                    break;
                case ImportExpenseType.Insurance:
                    line.InsuranceShareLocal += amount;
                    break;
                default:
                    line.OtherExpensesShareLocal += amount;
                    break;
            }
        }

        public async Task<LandedCostApproveResultDto> ApproveAllocationAsync(
            ApproveLandedCostRequestDto request,
            string userId,
            CancellationToken ct = default)
        {
            var sem = GetShipmentLock(request.ImportShipmentId);
            await sem.WaitAsync(ct);
            try
            {
                var (prevOk, prevMsg, preview) = await CalculatePreviewAsync(request.ImportShipmentId, request.ManualOverrides, ct);
                if (!prevOk || preview == null)
                {
                    return new LandedCostApproveResultDto { Success = false, Message = prevMsg };
                }

                var strategy = _context.Database.CreateExecutionStrategy();
                return await strategy.ExecuteAsync(async () =>
                {
                await using var tx = await _context.Database.BeginTransactionAsync(ct);

                var shipment = await _context.ImportShipments
                    .Include(s => s.Receipts).ThenInclude(r => r.ReceiptDocument!).ThenInclude(d => d.Lines)
                    .Include(s => s.Expenses).ThenInclude(e => e.Vendor!).ThenInclude(v => v.VendorCategory)
                    .Include(s => s.Allocations)
                    .FirstOrDefaultAsync(s => s.Id == request.ImportShipmentId, ct);

                if (shipment == null)
                    return new LandedCostApproveResultDto { Success = false, Message = "الشحنة غير موجودة." };

                if (!string.IsNullOrWhiteSpace(request.RowVersionBase64))
                {
                    var reqVer = Convert.FromBase64String(request.RowVersionBase64);
                    if (!shipment.RowVersion.SequenceEqual(reqVer))
                    {
                        return new LandedCostApproveResultDto
                        {
                            Success = false,
                            Message = "تم تعديل أو اعتماد هذه الشحنة من قبل مستخدم آخر في نفس الوقت. يرجى تحديث الصفحة والمحاولة مرة أخرى."
                        };
                    }
                }

                // Mark previous allocations as non-current and reverse their Journal Entry if any
                var previousActiveAllocs = shipment.Allocations.Where(a => a.IsCurrent && a.IsApproved && !a.IsReversed).ToList();
                foreach (var oldAlloc in shipment.Allocations.Where(a => a.IsCurrent))
                {
                    oldAlloc.IsCurrent = false;
                }

                int nextRev = shipment.Allocations.Any() ? shipment.Allocations.Max(a => a.RevisionNumber) + 1 : 1;
                string allocNumber = await GenerateNextAllocationNumberAsync(shipment.BranchId, shipment.FiscalYearId, ct);
                DateTime allocDate = (request.AllocationDate ?? DateTime.Today).Date;

                // Ensure posting date is in an open fiscal period (if closed, move to first open period)
                var (isAllowed, _) = await _fiscalPeriodService.ValidateDatePeriodAsync(allocDate);
                if (!isAllowed)
                {
                    var firstOpen = await _context.FiscalPeriods
                        .Where(p => p.FiscalYearId == shipment.FiscalYearId && !p.IsClosed)
                        .OrderBy(p => p.StartDate)
                        .FirstOrDefaultAsync(ct);
                    if (firstOpen != null)
                        allocDate = firstOpen.StartDate;
                    else
                        return new LandedCostApproveResultDto { Success = false, Message = "لا توجد أي فترة محاسبية مفتوحة في السنة المالية لاعتماد توزيع تكلفة الاستيراد." };
                }

                foreach (var prevAlloc in previousActiveAllocs)
                {
                    if (prevAlloc.CapitalizationJournalEntryId.HasValue)
                    {
                        await ReverseJournalEntryAsync(prevAlloc.CapitalizationJournalEntryId.Value, allocDate, shipment.ShipmentNumber, userId, ct);
                    }
                    prevAlloc.IsReversed = true;
                }

                var allocation = new LandedCostAllocation
                {
                    BranchId = shipment.BranchId,
                    FiscalYearId = shipment.FiscalYearId,
                    ImportShipmentId = shipment.Id,
                    AllocationNumber = allocNumber,
                    RevisionNumber = nextRev,
                    AllocationDate = allocDate,
                    IsCurrent = true,
                    IsApproved = true,
                    IsReversed = false,
                    TotalCapitalizableExpensesLocal = preview.TotalCapitalizableExpensesLocal,
                    TotalNonCapitalizableExpensesLocal = preview.TotalNonCapitalizableExpensesLocal,
                    TotalAllocatedLocal = preview.Lines.Sum(l => l.TotalAllocatedCostLocal),
                    TotalPreviousAllocatedLocal = preview.TotalPreviousAllocatedLocal,
                    NetAllocationDeltaLocal = preview.NetDeltaLocal,
                    ApprovedByUserId = userId,
                    ApprovedAt = DateTime.UtcNow,
                    Notes = request.Notes?.Trim(),
                    CreatedByUserId = userId,
                    CreatedAt = DateTime.UtcNow
                };

                foreach (var pl in preview.Lines)
                {
                    allocation.Lines.Add(new LandedCostAllocationLine
                    {
                        ReceiptDocumentId = pl.ReceiptDocumentId,
                        ReceiptDocumentLineId = pl.ReceiptDocumentLineId,
                        ItemId = pl.ItemId,
                        WarehouseId = pl.WarehouseId,
                        QuantityBase = pl.QuantityBase,
                        BaseUnitCostLocal = pl.BaseUnitCostLocal,
                        BaseTotalCostLocal = pl.BaseTotalCostLocal,
                        PreviousAllocatedCostLocal = pl.PreviousAllocatedCostLocal,
                        FreightShareLocal = pl.FreightShareLocal,
                        CustomsShareLocal = pl.CustomsShareLocal,
                        InsuranceShareLocal = pl.InsuranceShareLocal,
                        OtherExpensesShareLocal = pl.OtherExpensesShareLocal,
                        TotalAllocatedCostLocal = pl.TotalAllocatedCostLocal,
                        FinalTotalCostLocal = pl.FinalTotalCostLocal,
                        FinalUnitCostLocal = pl.FinalUnitCostLocal
                    });
                }

                foreach (var pd in preview.Details)
                {
                    allocation.Details.Add(new LandedCostAllocationDetail
                    {
                        ImportShipmentExpenseId = pd.ImportShipmentExpenseId,
                        ReceiptDocumentLineId = pd.ReceiptDocumentLineId,
                        AllocationMethod = pd.AllocationMethod,
                        BasisValue = pd.BasisValue,
                        AllocatedAmountLocal = pd.AllocatedAmountLocal,
                        IsManualOverride = pd.IsManualOverride
                    });
                }

                _context.LandedCostAllocations.Add(allocation);
                await _context.SaveChangesAsync(ct);

                // 1. Update Receipt DocumentLines idempotently (Base + Allocated, never cumulative!)
                var docLinesById = shipment.Receipts
                    .SelectMany(r => r.ReceiptDocument!.Lines)
                    .ToDictionary(l => l.Id);

                foreach (var pl in preview.Lines)
                {
                    if (docLinesById.TryGetValue(pl.ReceiptDocumentLineId, out var docLine))
                    {
                        if (docLine.BaseTotalCost == null)
                        {
                            docLine.BaseTotalCost = pl.BaseTotalCostLocal;
                            docLine.BaseUnitCost = pl.BaseUnitCostLocal;
                        }
                        docLine.LandedCostAllocated = pl.TotalAllocatedCostLocal;
                        docLine.TotalCost = pl.FinalTotalCostLocal;
                        docLine.UnitCost = pl.FinalUnitCostLocal;
                        docLine.CostRevision = nextRev;
                        docLine.LastCostUpdateSource = $"{shipment.ShipmentNumber} / {allocNumber}";
                    }
                }
                await _context.SaveChangesAsync(ct);

                // 2. Post unified Shipment Allocation Journal Entry (Debit Inventory/Expense vs Credit Vendor/Account)
                if (shipment.Expenses.Any())
                {
                    var capJeId = await CreateShipmentAllocationJournalEntryAsync(shipment, allocation, allocDate, userId, ct);
                    allocation.CapitalizationJournalEntryId = capJeId;
                }

                shipment.Status = ImportShipmentStatus.Approved;
                shipment.UpdatedAt = DateTime.UtcNow;
                await _context.SaveChangesAsync(ct);

                // 4. Recalculate Moving Weighted Average & downstream COGS/Transfers via existing engine
                int totalSalesAffected = 0;
                int totalTransfersAffected = 0;
                decimal totalCogsDiff = 0m;

                foreach (var rec in shipment.Receipts.OrderBy(r => r.ReceiptDocument!.DocumentDate))
                {
                    var (ok, _, summary) = await _costingService.RecalculateCostsAfterPurchaseModificationAsync(rec.ReceiptDocumentId, userId, ct);
                    if (ok && summary != null)
                    {
                        totalSalesAffected += summary.AffectedSalesInvoicesCount;
                        totalTransfersAffected += summary.AffectedTransfersCount;
                        totalCogsDiff += summary.TotalCogsDifference;
                    }
                }

                await _audit.LogAsync(new AuditLogEntry
                {
                    Action = AuditAction.Post,
                    ScreenCode = "IMP_LANDED_COST",
                    ScreenName = "شحنات الاستيراد وتوزيع المصاريف",
                    ModuleName = "المشتريات والاستيراد",
                    EntityName = "LandedCostAllocation",
                    EntityId = allocation.Id.ToString(),
                    Description = $"اعتماد توزيع مصاريف الاستيراد ({allocNumber} - إصدار {nextRev}) للشحنة {shipment.ShipmentNumber} بإجمالي {allocation.TotalAllocatedLocal:N2} وصافي فرق {allocation.NetAllocationDeltaLocal:N2}"
                });

                await tx.CommitAsync(ct);

                return new LandedCostApproveResultDto
                {
                    Success = true,
                    Message = $"تم اعتماد توزيع المصاريف ({allocNumber} - إصدار {nextRev}) وتحديث التكلفة ومتوسط التكلفة المتحرك بنجاح.",
                    AllocationId = allocation.Id,
                    AllocationNumber = allocNumber,
                    RevisionNumber = nextRev,
                    CapitalizationJournalEntryId = allocation.CapitalizationJournalEntryId,
                    TotalAllocatedLocal = allocation.TotalAllocatedLocal,
                    NetDeltaLocal = allocation.NetAllocationDeltaLocal,
                    AffectedSalesCount = totalSalesAffected,
                    AffectedTransfersCount = totalTransfersAffected,
                    TotalCogsDifferenceLocal = totalCogsDiff
                };
                });
            }
            finally
            {
                sem.Release();
            }
        }

        public async Task<List<ShipmentReceiptDto>> SearchAvailableReceiptsAsync(
            int branchId,
            int shipmentId,
            string? search,
            CancellationToken ct = default)
        {
            var alreadyLinkedIds = shipmentId > 0
                ? await _context.ImportShipmentReceipts.AsNoTracking()
                    .Where(r => r.ImportShipmentId == shipmentId)
                    .Select(r => r.ReceiptDocumentId)
                    .ToListAsync(ct)
                : new List<int>();

            var linkedPoIds = shipmentId > 0
                ? await _context.ImportShipmentPurchaseOrders.AsNoTracking()
                    .Where(p => p.ImportShipmentId == shipmentId)
                    .Select(p => p.PurchaseOrderId)
                    .ToListAsync(ct)
                : new List<int>();

            List<int>? allowedReceiptIdsFromPo = null;
            if (linkedPoIds.Any())
            {
                allowedReceiptIdsFromPo = await _context.DocumentConversionLinks.AsNoTracking()
                    .Where(l => linkedPoIds.Contains(l.SourceDocumentId))
                    .Select(l => l.TargetDocumentId)
                    .Distinct()
                    .ToListAsync(ct);
            }

            int? mainVendorId = shipmentId > 0
                ? await _context.ImportShipments.AsNoTracking()
                    .Where(s => s.Id == shipmentId)
                    .Select(s => s.MainVendorId)
                    .FirstOrDefaultAsync(ct)
                : null;

            var query = _context.DocumentHeaders
                .AsNoTracking()
                .Include(d => d.TransactionType)
                .Include(d => d.Warehouse)
                .Include(d => d.Lines)
                .Where(d => d.BranchId == branchId &&
                            d.Status == DocumentStatus.Posted &&
                            (d.InventoryEffect == InventoryEffect.ReceiveStock ||
                             (d.TransactionType != null && d.TransactionType.InventoryEffect == InventoryEffect.ReceiveStock)) &&
                            d.TransactionType != null && d.TransactionType.Module == TransactionModule.Purchase &&
                            !alreadyLinkedIds.Contains(d.Id));

            if (allowedReceiptIdsFromPo != null)
            {
                query = query.Where(d => allowedReceiptIdsFromPo.Contains(d.Id));
            }
            else if (mainVendorId.HasValue && mainVendorId.Value > 0)
            {
                query = query.Where(d => d.PartyType == DocumentPartyType.Vendor && d.PartyId == mainVendorId.Value);
            }

            if (!string.IsNullOrWhiteSpace(search))
            {
                var s = search.Trim();
                query = query.Where(d => d.DocumentNumber.Contains(s) || (d.ReferenceNumber != null && d.ReferenceNumber.Contains(s)));
            }

            var docs = await query
                .OrderByDescending(d => d.DocumentDate)
                .ThenByDescending(d => d.Id)
                .Take(30)
                .ToListAsync(ct);

            var vendorIds = docs.Where(d => d.PartyType == DocumentPartyType.Vendor && d.PartyId.HasValue).Select(d => d.PartyId!.Value).Distinct().ToList();
            var vendorNames = vendorIds.Any()
                ? await _context.Vendors.AsNoTracking().Where(v => vendorIds.Contains(v.Id)).ToDictionaryAsync(v => v.Id, v => v.LocalizedName, ct)
                : new Dictionary<int, string>();

            return docs.Select(d => new ShipmentReceiptDto
            {
                ReceiptDocumentId = d.Id,
                DocumentNumber = d.DocumentNumber,
                DocumentDate = d.DocumentDate,
                VendorName = d.PartyId.HasValue && vendorNames.TryGetValue(d.PartyId.Value, out var vn) ? vn : null,
                WarehouseName = d.Warehouse?.LocalizedName ?? "",
                ItemsCount = d.Lines.Count(l => l.Quantity > 0),
                TotalQuantity = d.Lines.Sum(l => l.Quantity * (l.ConversionRate > 0 ? l.ConversionRate : 1m)),
                OriginalGoodsValueLocal = d.Lines.Sum(l => l.BaseTotalCost ?? l.TotalCost),
                CurrentTotalCostLocal = d.Lines.Sum(l => l.TotalCost)
            }).ToList();
        }

        public async Task<List<ShipmentPurchaseOrderDto>> SearchAvailablePurchaseOrdersAsync(
            int branchId,
            int? shipmentId,
            int? vendorId,
            string? search,
            CancellationToken ct = default)
        {
            var alreadyLinkedPoIds = shipmentId.HasValue && shipmentId.Value > 0
                ? await _context.ImportShipmentPurchaseOrders.AsNoTracking()
                    .Where(p => p.ImportShipmentId == shipmentId.Value)
                    .Select(p => p.PurchaseOrderId)
                    .ToListAsync(ct)
                : new List<int>();

            var query = _context.DocumentHeaders
                .AsNoTracking()
                .Include(d => d.TransactionType)
                .Include(d => d.Currency)
                .Where(d => d.BranchId == branchId &&
                            d.TransactionType != null &&
                            d.TransactionType.Module == TransactionModule.Purchase &&
                            d.TransactionType.BaseNature == DocumentBaseNature.Order &&
                            !alreadyLinkedPoIds.Contains(d.Id));

            if (vendorId.HasValue && vendorId.Value > 0)
            {
                query = query.Where(d => d.PartyType == DocumentPartyType.Vendor && d.PartyId == vendorId.Value);
            }

            if (!string.IsNullOrWhiteSpace(search))
            {
                var s = search.Trim();
                query = query.Where(d => d.DocumentNumber.Contains(s));
            }

            var docs = await query.OrderByDescending(d => d.DocumentDate).Take(30).ToListAsync(ct);
            var vendorIds = docs.Where(d => d.PartyType == DocumentPartyType.Vendor && d.PartyId.HasValue).Select(d => d.PartyId!.Value).Distinct().ToList();
            var vendorNames = vendorIds.Any()
                ? await _context.Vendors.AsNoTracking().Where(v => vendorIds.Contains(v.Id)).ToDictionaryAsync(v => v.Id, v => v.LocalizedName, ct)
                : new Dictionary<int, string>();

            return docs.Select(d => new ShipmentPurchaseOrderDto
            {
                PurchaseOrderId = d.Id,
                DocumentNumber = d.DocumentNumber,
                DocumentDate = d.DocumentDate,
                VendorName = d.PartyId.HasValue && vendorNames.TryGetValue(d.PartyId.Value, out var vn) ? vn : null,
                CurrencyCode = d.Currency?.Code ?? "EGP",
                TotalAmountNet = d.TotalAmountNet
            }).ToList();
        }

        private static void RecalculateShipmentStatus(ImportShipment s)
        {
            if (s.Allocations.Any(a => a.IsCurrent && a.IsApproved))
            {
                s.Status = ImportShipmentStatus.Approved;
            }
            else if (s.Expenses.Any() && s.Receipts.Any())
            {
                s.Status = ImportShipmentStatus.ExpensesRecorded;
            }
            else if (s.Receipts.Any())
            {
                s.Status = ImportShipmentStatus.PartiallyReceived;
            }
            else if (s.PurchaseOrders.Any())
            {
                s.Status = ImportShipmentStatus.AwaitingReceipts;
            }
            else
            {
                s.Status = ImportShipmentStatus.Draft;
            }
        }

        private async Task<string> GenerateNextShipmentNumberAsync(int branchId, int fiscalYearId, CancellationToken ct)
        {
            var fy = await _context.FiscalYears.AsNoTracking().FirstOrDefaultAsync(f => f.Id == fiscalYearId, ct);
            string fyYear = fy?.Year ?? DateTime.Today.Year.ToString();
            string prefix = $"IMP-{fyYear}-";
            if (_codeSequence != null)
            {
                var seqCode = await _codeSequence.GetNextFormattedNumberAsync(
                    $"SHP_{fiscalYearId}", branchId, prefix, paddingLength: 4,
                    existsCheck: code => _context.ImportShipments.IgnoreQueryFilters().AsNoTracking().AnyAsync(s => s.BranchId == branchId && s.ShipmentNumber == code, ct));
                if (!string.IsNullOrWhiteSpace(seqCode))
                    return seqCode;
            }
            int count = await _context.ImportShipments.IgnoreQueryFilters().AsNoTracking()
                .Where(s => s.BranchId == branchId && s.ShipmentNumber.StartsWith(prefix))
                .CountAsync(ct);
            int seq = count + 1;
            string candidate = $"{prefix}{seq:D4}";
            while (await _context.ImportShipments.IgnoreQueryFilters().AsNoTracking().AnyAsync(s => s.BranchId == branchId && s.ShipmentNumber == candidate, ct))
            {
                seq++;
                candidate = $"{prefix}{seq:D4}";
            }
            return candidate;
        }

        private async Task<string> GenerateNextAllocationNumberAsync(int branchId, int fiscalYearId, CancellationToken ct)
        {
            var fy = await _context.FiscalYears.AsNoTracking().FirstOrDefaultAsync(f => f.Id == fiscalYearId, ct);
            string fyYear = fy?.Year ?? DateTime.Today.Year.ToString();
            string prefix = $"LCA-{fyYear}-";
            if (_codeSequence != null)
            {
                var seqCode = await _codeSequence.GetNextFormattedNumberAsync(
                    $"ALC_{fiscalYearId}", branchId, prefix, paddingLength: 4,
                    existsCheck: code => _context.LandedCostAllocations.IgnoreQueryFilters().AsNoTracking().AnyAsync(a => a.BranchId == branchId && a.AllocationNumber == code, ct));
                if (!string.IsNullOrWhiteSpace(seqCode))
                    return seqCode;
            }
            int count = await _context.LandedCostAllocations.IgnoreQueryFilters().AsNoTracking()
                .Where(a => a.BranchId == branchId && a.AllocationNumber.StartsWith(prefix))
                .CountAsync(ct);
            int seq = count + 1;
            string candidate = $"{prefix}{seq:D4}";
            while (await _context.LandedCostAllocations.IgnoreQueryFilters().AsNoTracking().AnyAsync(a => a.BranchId == branchId && a.AllocationNumber == candidate, ct))
            {
                seq++;
                candidate = $"{prefix}{seq:D4}";
            }
            return candidate;
        }

        private async Task<string> GenerateNextJournalEntryNumberAsync(int branchId, int fiscalYearId, CancellationToken ct)
        {
            var fy = await _context.FiscalYears.AsNoTracking().FirstOrDefaultAsync(f => f.Id == fiscalYearId, ct);
            string fyYear = fy?.Year ?? DateTime.Today.Year.ToString();
            string prefix = $"JV-{branchId}-{fyYear}-";
            if (_codeSequence != null)
            {
                var seqCode = await _codeSequence.GetNextFormattedNumberAsync(
                    $"JV_{fiscalYearId}", branchId, prefix, paddingLength: 5,
                    existsCheck: code => _context.JournalEntryHeaders.IgnoreQueryFilters().AsNoTracking().AnyAsync(h => h.BranchId == branchId && h.EntryNumber == code, ct));
                if (!string.IsNullOrWhiteSpace(seqCode))
                    return seqCode;
            }
            int count = await _context.JournalEntryHeaders.IgnoreQueryFilters().AsNoTracking()
                .Where(h => h.BranchId == branchId && h.FiscalYearId == fiscalYearId)
                .CountAsync(ct);
            long seq = count + 1;
            string candidate = $"{prefix}{seq:D5}";
            while (await _context.JournalEntryHeaders.IgnoreQueryFilters().AsNoTracking().AnyAsync(h => h.BranchId == branchId && h.EntryNumber == candidate, ct))
            {
                seq++;
                candidate = $"{prefix}{seq:D5}";
            }
            return candidate;
        }

        private async Task<int> ResolveInventoryAccountIdAsync(ImportShipment shipment, CancellationToken ct)
        {
            var firstReceipt = shipment.Receipts.Select(r => r.ReceiptDocument).FirstOrDefault(d => d != null);
            if (firstReceipt != null)
            {
                int whId = firstReceipt.WarehouseId ?? firstReceipt.Lines?.FirstOrDefault()?.WarehouseId ?? 0;
                if (whId > 0)
                {
                    var wh = await _context.Warehouses.AsNoTracking().FirstOrDefaultAsync(w => w.Id == whId, ct);
                    if (wh?.InventoryAccountId > 0) return wh.InventoryAccountId.Value;
                }
                var tt = await _context.TransactionTypes.AsNoTracking().FirstOrDefaultAsync(t => t.Id == firstReceipt.TransactionTypeId, ct);
                if (tt?.DefaultInventoryAccountId > 0) return tt.DefaultInventoryAccountId.Value;
                if (tt?.DefaultDebitAccountId > 0) return tt.DefaultDebitAccountId.Value;
            }

            var branchWhAcc = await _context.Warehouses.AsNoTracking()
                .Where(w => w.BranchId == shipment.BranchId && w.IsActive && w.InventoryAccountId != null)
                .Select(w => w.InventoryAccountId)
                .FirstOrDefaultAsync(ct);
            if (branchWhAcc > 0) return branchWhAcc.Value;

            var grTtAcc = await _context.TransactionTypes.AsNoTracking()
                .Where(t => t.Module == TransactionModule.Purchase && t.InventoryEffect == InventoryEffect.ReceiveStock && t.IsActive)
                .Select(t => t.DefaultInventoryAccountId ?? t.DefaultDebitAccountId)
                .FirstOrDefaultAsync(ct);
            if (grTtAcc > 0) return grTtAcc.Value;

            var fallback = await _context.GLAccounts.AsNoTracking()
                .Where(a => a.IsActive && !a.IsGroup && (a.Code == "12030101001" || a.Code == "110301" || a.NameAr.Contains("مخزون")))
                .OrderBy(a => a.Code)
                .Select(a => a.Id)
                .FirstOrDefaultAsync(ct);
            return fallback;
        }

        private async Task ReverseJournalEntryAsync(
            int journalEntryId,
            DateTime reversalDate,
            string shipmentNumber,
            string userId,
            CancellationToken ct)
        {
            var origJe = await _context.JournalEntryHeaders
                .Include(j => j.Lines)
                .FirstOrDefaultAsync(j => j.Id == journalEntryId, ct);

            if (origJe == null || !origJe.Lines.Any()) return;

            string entryNumber = await GenerateNextJournalEntryNumberAsync(origJe.BranchId, origJe.FiscalYearId, ct);
            var revJe = new JournalEntryHeader
            {
                BranchId = origJe.BranchId,
                FiscalYearId = origJe.FiscalYearId,
                EntryNumber = entryNumber,
                EntryDate = reversalDate,
                SourceDocumentType = SourceDocumentType.ManualJV,
                Status = JournalEntryStatus.Posted,
                PostedAt = DateTime.UtcNow,
                PostedByUserId = userId,
                Description = $"عكس قيد توزيع مصاريف استيراد سابق ({origJe.EntryNumber}) لإعادة توزيع الشحنة {shipmentNumber}",
                ReferenceNumber = shipmentNumber,
                TotalDebitLocal = origJe.TotalCreditLocal,
                TotalCreditLocal = origJe.TotalDebitLocal,
                CreatedAt = DateTime.UtcNow
            };

            int lineNum = 1;
            foreach (var l in origJe.Lines.OrderBy(x => x.LineNumber))
            {
                revJe.Lines.Add(new JournalEntryLine
                {
                    LineNumber = lineNum++,
                    AccountId = l.AccountId,
                    SubLedgerType = l.SubLedgerType,
                    SubLedgerId = l.SubLedgerId,
                    DebitLocal = l.CreditLocal,
                    CreditLocal = l.DebitLocal,
                    DebitForeign = l.CreditForeign,
                    CreditForeign = l.DebitForeign,
                    CurrencyId = l.CurrencyId,
                    ExchangeRate = l.ExchangeRate,
                    Description = $"عكس: {l.Description}",
                    CreatedAt = DateTime.UtcNow
                });
            }

            _context.JournalEntryHeaders.Add(revJe);
            await _context.SaveChangesAsync(ct);
        }

        private async Task<int?> CreateShipmentAllocationJournalEntryAsync(
            ImportShipment shipment,
            LandedCostAllocation allocation,
            DateTime entryDate,
            string userId,
            CancellationToken ct)
        {
            int invAccId = await ResolveInventoryAccountIdAsync(shipment, ct);
            if (invAccId <= 0) return null;

            var taxAcc = await _context.GLAccounts.AsNoTracking()
                .FirstOrDefaultAsync(a => a.Code == "210201" && a.IsActive && !a.IsGroup, ct);

            string entryNumber = await GenerateNextJournalEntryNumberAsync(shipment.BranchId, shipment.FiscalYearId, ct);
            var je = new JournalEntryHeader
            {
                BranchId = shipment.BranchId,
                FiscalYearId = shipment.FiscalYearId,
                EntryNumber = entryNumber,
                EntryDate = entryDate,
                SourceDocumentType = SourceDocumentType.PurchaseInvoice,
                Status = JournalEntryStatus.Posted,
                PostedAt = DateTime.UtcNow,
                PostedByUserId = userId,
                Description = $"توزيع ورسملة مصاريف استيراد شحنة {shipment.ShipmentNumber} ({allocation.AllocationNumber} - إصدار {allocation.RevisionNumber})",
                ReferenceNumber = allocation.AllocationNumber,
                CreatedAt = DateTime.UtcNow
            };

            var baseCurrId = await _context.Currencies.AsNoTracking()
                .Where(c => c.IsBaseCurrency)
                .Select(c => c.Id)
                .FirstOrDefaultAsync(ct);
            if (baseCurrId <= 0) baseCurrId = 1;

            var rawLines = new List<(bool IsDebit, int AccountId, SubLedgerType SubType, int? SubId, int CurrencyId, decimal ExchangeRate, decimal AmountLocal, decimal AmountForeign, string ShortLabel, string FullDesc)>();
            decimal totalDebit = 0m;
            decimal totalCredit = 0m;

            foreach (var exp in shipment.Expenses.OrderBy(e => e.LineNumber))
            {
                decimal grossLocal = exp.AmountLocal + exp.TaxAmountLocal;
                decimal grossForeign = exp.AmountForeign + exp.TaxAmountForeign;
                if (grossLocal <= 0) continue;

                // Resolve Credit Account & SubLedger (Vendor OR Direct Cash/Bank/GLAccount)
                int creditAccId = 0;
                SubLedgerType creditSubType = SubLedgerType.None;
                int? creditSubId = null;
                string creditDesc = exp.Description;

                if (exp.VendorId.HasValue && exp.VendorId.Value > 0)
                {
                    var vend = exp.Vendor ?? await _context.Vendors.Include(v => v.VendorCategory).FirstOrDefaultAsync(v => v.Id == exp.VendorId.Value, ct);
                    creditAccId = vend?.FinancialAccountId ?? vend?.VendorCategory?.ControlAccountId ?? 0;
                    creditSubType = SubLedgerType.Vendor;
                    creditSubId = exp.VendorId.Value;
                    creditDesc = $"مستحق للمورد ({vend?.LocalizedName}) - {exp.Description} - شحنة {shipment.ShipmentNumber}";
                }
                else
                {
                    creditAccId = exp.GLAccountId;
                    creditDesc = $"سداد مصروف ({exp.Description}) - شحنة {shipment.ShipmentNumber}";
                }

                if (creditAccId <= 0) continue;

                // Resolve Debit Account (Inventory if Capitalizable, otherwise Direct Expense Account)
                int debitAccId = exp.IsCapitalizable ? invAccId : (exp.GLAccountId > 0 ? exp.GLAccountId : invAccId);
                decimal mainDebitLocal = exp.AmountLocal + (exp.IsTaxRecoverable ? 0m : exp.TaxAmountLocal);
                decimal mainDebitForeign = exp.AmountForeign + (exp.IsTaxRecoverable ? 0m : exp.TaxAmountForeign);

                rawLines.Add((
                    IsDebit: true,
                    AccountId: debitAccId,
                    SubType: SubLedgerType.None,
                    SubId: null,
                    CurrencyId: exp.IsCapitalizable ? baseCurrId : exp.CurrencyId,
                    ExchangeRate: exp.IsCapitalizable ? 1m : exp.ExchangeRate,
                    AmountLocal: mainDebitLocal,
                    AmountForeign: exp.IsCapitalizable ? mainDebitLocal : mainDebitForeign,
                    ShortLabel: exp.Description,
                    FullDesc: exp.IsCapitalizable
                        ? $"تحميل مصاريف استيراد ({exp.Description}) على المخزون - شحنة {shipment.ShipmentNumber}"
                        : $"مصروف مباشر ({exp.Description}) - شحنة {shipment.ShipmentNumber}"
                ));
                totalDebit += mainDebitLocal;

                if (exp.IsTaxRecoverable && exp.TaxAmountLocal > 0)
                {
                    int resolvedTaxAccId = taxAcc?.Id ?? debitAccId;
                    rawLines.Add((
                        IsDebit: true,
                        AccountId: resolvedTaxAccId,
                        SubType: SubLedgerType.None,
                        SubId: null,
                        CurrencyId: baseCurrId,
                        ExchangeRate: 1m,
                        AmountLocal: exp.TaxAmountLocal,
                        AmountForeign: exp.TaxAmountLocal,
                        ShortLabel: exp.Description,
                        FullDesc: $"ضريبة مدخلات ({exp.Description}) - شحنة {shipment.ShipmentNumber}"
                    ));
                    totalDebit += exp.TaxAmountLocal;
                }

                rawLines.Add((
                    IsDebit: false,
                    AccountId: creditAccId,
                    SubType: creditSubType,
                    SubId: creditSubId,
                    CurrencyId: exp.CurrencyId,
                    ExchangeRate: exp.ExchangeRate,
                    AmountLocal: grossLocal,
                    AmountForeign: grossForeign,
                    ShortLabel: exp.Description,
                    FullDesc: creditDesc
                ));
                totalCredit += grossLocal;
            }

            if (!rawLines.Any() || totalDebit <= 0) return null;

            // Consolidate repeated accounts (Debits first, then Credits)
            var grouped = rawLines
                .OrderByDescending(x => x.IsDebit)
                .GroupBy(x => new { x.IsDebit, x.AccountId, x.SubType, x.SubId, x.CurrencyId, x.ExchangeRate });

            int lineNum = 1;
            foreach (var g in grouped)
            {
                decimal sumLocal = g.Sum(x => x.AmountLocal);
                decimal sumForeign = g.Sum(x => x.AmountForeign);
                string combinedDesc;
                if (g.Count() == 1)
                {
                    combinedDesc = g.First().FullDesc;
                }
                else
                {
                    var labels = string.Join(" + ", g.Select(x => x.ShortLabel).Distinct());
                    combinedDesc = g.Key.IsDebit && g.Key.AccountId == invAccId
                        ? $"تحميل مصاريف استيراد ({labels}) على المخزون - شحنة {shipment.ShipmentNumber}"
                        : $"{g.First().FullDesc.Split('-')[0].Trim()} ({labels}) - شحنة {shipment.ShipmentNumber}";
                }

                je.Lines.Add(new JournalEntryLine
                {
                    LineNumber = lineNum++,
                    AccountId = g.Key.AccountId,
                    SubLedgerType = g.Key.SubType,
                    SubLedgerId = g.Key.SubId,
                    DebitLocal = g.Key.IsDebit ? sumLocal : 0m,
                    CreditLocal = g.Key.IsDebit ? 0m : sumLocal,
                    DebitForeign = g.Key.IsDebit ? sumForeign : 0m,
                    CreditForeign = g.Key.IsDebit ? 0m : sumForeign,
                    CurrencyId = g.Key.CurrencyId,
                    ExchangeRate = g.Key.ExchangeRate,
                    Description = combinedDesc,
                    CreatedAt = DateTime.UtcNow
                });
            }

            je.TotalDebitLocal = totalDebit;
            je.TotalCreditLocal = totalCredit;

            _context.JournalEntryHeaders.Add(je);
            await _context.SaveChangesAsync(ct);
            return je.Id;
        }
    }
}
