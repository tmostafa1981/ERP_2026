using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using ERP.Application.DTOs;
using ERP.Application.Interfaces;
using ERP.Application.Models;
using ERP.Domain.Entities;
using ERP.Domain.Enums;
using ERP.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace ERP.Infrastructure.Services
{
    public class UniversalDocumentService : IUniversalDocumentService
    {
        private readonly ErpDbContext _context;
        private readonly ITransactionTypeService _ttService;
        private readonly ISerialNumberService _serialService;
        private readonly ICodeSequenceService _codeSeqService;
        private readonly ICurrentUserContext _currentUser;
        private readonly IAuditService _audit;
        private readonly IFiscalPeriodService _fiscalPeriodService;
        private readonly IInventoryAvailabilityService? _availabilityService;
        private readonly ICurrencyRateService _currencyRateService;
        private readonly IInventoryCostingService _costingService;
        private readonly IJournalEntryValidationService _journalValidationService;
        private static readonly ConcurrentDictionary<int, SemaphoreSlim> _branchNumberLocks = new();
        private static readonly ConcurrentDictionary<int, SemaphoreSlim> _branchJournalLocks = new();
        private static readonly ConcurrentDictionary<int, SemaphoreSlim> _postDocLocks = new();
        public static readonly SemaphoreSlim JournalNumberLock = new(1, 1);

        private static SemaphoreSlim GetBranchNumberLock(int branchId) =>
            _branchNumberLocks.GetOrAdd(branchId, _ => new SemaphoreSlim(1, 1));

        private static SemaphoreSlim GetPostDocLock(int documentId) =>
            _postDocLocks.GetOrAdd(documentId, _ => new SemaphoreSlim(1, 1));

        private static bool IsTransferType(TransactionType tt) =>
            tt.Module == TransactionModule.Transfer || tt.BaseNature == DocumentBaseNature.Transfer;

        private static bool IsSalesReturnType(TransactionType tt) =>
            tt.Module == TransactionModule.Sales && tt.BaseNature == DocumentBaseNature.Return;

        private async Task<(int WarehouseId, int BranchId)> ResolveTransferTargetAsync(DocumentHeader header)
        {
            int targetWhId = header.PartyId ?? 0;
            if (targetWhId <= 0) return (0, header.BranchId);
            int targetBranchId = await _context.Warehouses
                .IgnoreQueryFilters()
                .Where(w => w.Id == targetWhId)
                .Select(w => w.BranchId)
                .FirstOrDefaultAsync();
            return (targetWhId, targetBranchId > 0 ? targetBranchId : header.BranchId);
        }

        private async Task TransferDocumentSerialsAsync(DocumentHeader header, TransactionType tt, string userId)
        {
            var (targetWhId, targetBranchId) = await ResolveTransferTargetAsync(header);
            if (targetWhId <= 0)
                throw new InvalidOperationException("لم يتم تحديد المستودع المستلم في حركة التحويل.");

            foreach (var line in header.Lines)
            {
                if (line.Item?.TrackingType != ItemTrackingType.SerialNumber || !line.Serials.Any()) continue;
                int whId = line.WarehouseId ?? header.WarehouseId ?? tt.DefaultWarehouseId ?? 0;
                await _serialService.TransferSerialsDirectAsync(
                    header.Id, tt.Code, line.ItemId, whId, header.BranchId, targetWhId, targetBranchId,
                    line.Serials.Select(s => s.SerialNumber), docNumber: header.DocumentNumber, userId: userId);
            }
        }

        public static SemaphoreSlim GetBranchJournalLock(int branchId) =>
            _branchJournalLocks.GetOrAdd(branchId, _ => new SemaphoreSlim(1, 1));

        public UniversalDocumentService(
            ErpDbContext context,
            ITransactionTypeService ttService,
            ISerialNumberService serialService,
            ICodeSequenceService codeSeqService,
            ICurrentUserContext currentUser,
            IAuditService audit,
            IFiscalPeriodService fiscalPeriodService,
            IInventoryAvailabilityService? availabilityService = null,
            ICurrencyRateService? currencyRateService = null,
            IInventoryCostingService? costingService = null,
            IJournalEntryValidationService? journalValidationService = null)
        {
            _context = context;
            _ttService = ttService;
            _serialService = serialService;
            _codeSeqService = codeSeqService;
            _currentUser = currentUser;
            _audit = audit;
            _fiscalPeriodService = fiscalPeriodService;
            _availabilityService = availabilityService ?? new InventoryAvailabilityService(context);
            _currencyRateService = currencyRateService ?? new CurrencyRateService(context, audit, currentUser);
            _costingService = costingService ?? new InventoryCostingService(context, audit, fiscalPeriodService);
            _journalValidationService = journalValidationService ?? new JournalEntryValidationService(context);
        }

        public async Task<(bool Success, string Message, int? DocumentId, string? DocumentNumber)> CreateDocumentAsync(
            DocumentHeaderDto dto, string userId, bool postImmediately = false)
        {
            if (dto == null)
                return (false, "لم يتم استلام أي بيانات للمستند.", null, null);

            var tt = await _context.TransactionTypes.FindAsync(dto.TransactionTypeId);
            if (tt == null || !tt.IsActive)
                return (false, "نوع الحركة غير موجود أو غير نشط.", null, null);

            // Permission Check
            bool canCreate = await _ttService.HasPermissionAsync(userId, tt.Id, "create");
            if (!canCreate)
                return (false, $"غير مصرح لك بإنشاء حركة من نوع ({tt.LocalizedName}).", null, null);

            // Credit vs Cash Validation (only applicable when AccountingEffect != None)
            if (tt.AccountingEffect != AccountingEffect.None)
            {
                if (dto.PaymentMethod == VoucherPaymentMethod.Cash && !tt.IsCashAllowed)
                {
                    if (tt.IsCreditAllowed)
                        dto.PaymentMethod = VoucherPaymentMethod.Cheque; // fallback to Credit when Cash is disallowed
                    else
                        return (false, "نوع الحركة لا يسمح بالسداد النقدي.", null, null);
                }

                if (dto.PaymentMethod != VoucherPaymentMethod.Cash && !tt.IsCreditAllowed)
                {
                    if (tt.IsCashAllowed)
                        dto.PaymentMethod = VoucherPaymentMethod.Cash;
                    else
                        return (false, "نوع الحركة لا يسمح بالتعامل الآجل.", null, null);
                }
            }

            if (dto.Lines == null || !dto.Lines.Any())
                return (false, "يجب إضافة بند واحد على الأقل في المستند.", null, null);

            int branchId = dto.BranchId;
            if (branchId <= 0 && _currentUser != null && _currentUser.BranchId > 0)
            {
                branchId = _currentUser.BranchId;
            }
            if (branchId <= 0 && dto.WarehouseId.HasValue && dto.WarehouseId.Value > 0)
            {
                branchId = await _context.Warehouses
                    .Where(w => w.Id == dto.WarehouseId.Value)
                    .Select(w => w.BranchId)
                    .FirstOrDefaultAsync();
            }
            if (branchId <= 0 && dto.Lines != null)
            {
                var firstLineWh = dto.Lines.FirstOrDefault(l => l.WarehouseId.HasValue && l.WarehouseId.Value > 0)?.WarehouseId;
                if (firstLineWh.HasValue)
                {
                    branchId = await _context.Warehouses
                        .Where(w => w.Id == firstLineWh.Value)
                        .Select(w => w.BranchId)
                        .FirstOrDefaultAsync();
                }
            }
            if (branchId <= 0)
            {
                branchId = await _context.Branches
                    .Where(b => b.IsActive)
                    .OrderBy(b => b.Id)
                    .Select(b => b.Id)
                    .FirstOrDefaultAsync();
            }

            if (branchId <= 0)
                return (false, "تعذر تحديد الفرع التابع له المستند. يرجى اختيار الفرع أو المستودع أولاً.", null, null);

            // Period & Fiscal Year Validation
            var (isPeriodAllowed, periodError) = await _fiscalPeriodService.ValidateDatePeriodAsync(dto.DocumentDate);
            if (!isPeriodAllowed)
                return (false, periodError!, null, null);

            var activeFY = await _context.FiscalYears
                .FirstOrDefaultAsync(fy => fy.IsActive && !fy.IsClosed &&
                                           dto.DocumentDate >= fy.StartDate && dto.DocumentDate <= fy.EndDate);
            if (activeFY == null)
                return (false, "لا توجد سنة مالية مفتوحة تغطي تاريخ هذا المستند.", null, null);

            // Currency & Exchange Rate Validation against Party & DocumentDate
            string? partyTypeStr = dto.PartyType == DocumentPartyType.Customer ? "Customer" : (dto.PartyType == DocumentPartyType.Vendor ? "Vendor" : null);
            var (isCurrValid, currError, resolvedRate) = await _currencyRateService.ValidateAndResolveDocumentCurrencyAsync(
                partyTypeStr,
                dto.PartyId,
                dto.PaymentMethod == VoucherPaymentMethod.Cash ? dto.CashBankAccountId : null,
                dto.CurrencyId,
                dto.DocumentDate,
                dto.ExchangeRate);

            if (!isCurrValid)
                return (false, currError ?? "خطأ في التحقق من عملة وسعر صرف المستند.", null, null);

            bool canOverrideRate = _currentUser.HasPermission("MasterData.CurrencyRates.Override");
            var selectedCurr = await _context.Currencies.AsNoTracking().FirstOrDefaultAsync(c => c.Id == dto.CurrencyId);
            bool isBaseCurr = selectedCurr != null && selectedCurr.IsBaseCurrency;

            if (isBaseCurr)
            {
                dto.ExchangeRate = 1.0m;
            }
            else if (canOverrideRate && dto.ExchangeRate > 0)
            {
                // Keep user's manually overridden exchange rate
            }
            else
            {
                dto.ExchangeRate = resolvedRate;
            }

            // Additional Data & Commission Server-Side Validation (Salesman, Driver, Vehicle, Commission Creditors Account, Commission Amount)
            var (isAdditionalValid, additionalError) = await ValidateAdditionalDataAsync(dto, branchId, existing: null);
            if (!isAdditionalValid)
                return (false, additionalError!, null, null);

            var header = new DocumentHeader
            {
                BranchId = branchId,
                FiscalYearId = activeFY.Id,
                TransactionTypeId = tt.Id,
                DocumentDate = dto.DocumentDate,
                DueDate = dto.DueDate,
                PartyType = dto.PartyType,
                PartyId = dto.PartyId,
                PaymentMethod = dto.PaymentMethod,
                CashBankAccountId = dto.CashBankAccountId,
                WarehouseId = dto.WarehouseId ?? tt.DefaultWarehouseId,
                CurrencyId = dto.CurrencyId,
                ExchangeRate = dto.ExchangeRate > 0 ? dto.ExchangeRate : 1.0m,
                InventoryEffect = tt.InventoryEffect,
                AccountingEffect = tt.AccountingEffect,
                Status = DocumentStatus.Posted,
                ConversionStatus = DocumentConversionStatus.Unconverted,
                ReferenceNumber = dto.ReferenceNumber?.Trim(),
                Notes = dto.Notes?.Trim(),
                SalesmanId = dto.SalesmanId,
                DriverId = dto.DriverId,
                VehicleId = dto.VehicleId,
                AccountantNotes = string.IsNullOrWhiteSpace(dto.AccountantNotes) ? null : dto.AccountantNotes.Trim(),
                CommissionAccountId = dto.CommissionAccountId,
                CommissionAmount = dto.CommissionAmount,
                CreatedByUserId = userId,
                CreatedAt = DateTime.UtcNow
            };

            decimal totalBeforeTax = 0;
            decimal totalDiscount = 0;
            decimal totalTax = 0;
            decimal totalNet = 0;
            int lineNum = 1;

            var itemsDict = await _context.Items
                .Where(i => dto.Lines.Select(l => l.ItemId).Contains(i.Id))
                .ToDictionaryAsync(i => i.Id);

            var documentItemSerials = new HashSet<string>(StringComparer.Ordinal);

            foreach (var l in dto.Lines)
            {
                if (!itemsDict.TryGetValue(l.ItemId, out var item))
                    return (false, $"الصنف رقم {l.ItemId} غير موجود.", null, null);

                if (l.Quantity <= 0)
                    return (false, $"السطر {lineNum}: يجب أن تكون الكمية أكبر من الصفر.", null, null);

                int lineWarehouseId = l.WarehouseId ?? header.WarehouseId ?? tt.DefaultWarehouseId ?? 0;
                if (lineWarehouseId <= 0 && tt.InventoryEffect != InventoryEffect.None && !item.IsService)
                    return (false, $"السطر {lineNum}: يرجى تحديد المستودع للصنف ({item.LocalizedName}).", null, null);

                // Serial Number Validation
                if (item.TrackingType == ItemTrackingType.SerialNumber && tt.SerialTrackingPolicy != SerialTrackingPolicy.Disabled)
                {
                    var serials = l.SerialNumbers ?? new List<string>();
                    if (serials.Count != (int)l.Quantity)
                    {
                        return (false, $"السطر {lineNum}: الصنف ({item.LocalizedName}) يتطلب إدخال عدد سيريالات ({l.Quantity}) مساوية للكمية تماماً.", null, null);
                    }

                    // Check for duplicates inside the document line
                    if (serials.Select(s => s.Trim()).Distinct(StringComparer.Ordinal).Count() != serials.Count)
                    {
                        var dupSn = serials.Select(s => s.Trim()).GroupBy(s => s, StringComparer.Ordinal).First(g => g.Count() > 1).Key;
                        return (false, $"السطر {lineNum}: تم تكرار رقم السيريال ({dupSn}) في نفس السطر للصنف ({item.LocalizedName}).", null, null);
                    }

                    // Check for duplicates across multiple lines of the same document
                    foreach (var sn in serials)
                    {
                        var trimmedSn = sn.Trim();
                        if (!documentItemSerials.Add($"{item.Id}:{trimmedSn}"))
                        {
                            return (false, $"السطر {lineNum}: رقم السيريال ({trimmedSn}) مكرر في أكثر من سطر داخل نفس المستند للصنف ({item.LocalizedName}).", null, null);
                        }
                    }

                    if (tt.Module == TransactionModule.Sales && tt.BaseNature == DocumentBaseNature.Return)
                    {
                        // Sales Return Validation: Batch-load serials to avoid N+1 queries
                        var trimmedList = serials.Select(s => s.Trim()).Distinct(StringComparer.Ordinal).ToList();
                        var existingSerialMap = (await _context.ItemSerialNumbers
                            .AsNoTracking()
                            .Where(s => s.ItemId == item.Id && trimmedList.Contains(s.SerialNumber))
                            .ToListAsync())
                            .ToDictionary(s => s.SerialNumber, StringComparer.Ordinal);

                        foreach (var sn in serials)
                        {
                            var trimmedSn = sn.Trim();
                            if (!existingSerialMap.TryGetValue(trimmedSn, out var existingSn))
                                return (false, $"السطر {lineNum}: السيريال ({trimmedSn}) غير مسجل في النظام لهذا الصنف، ولا يمكن إرجاع سيريال لم يتم بيعه.", null, null);
                            if (existingSn.Status != ItemSerialStatus.Sold && existingSn.Status != ItemSerialStatus.Issued)
                                return (false, $"السطر {lineNum}: السيريال ({trimmedSn}) ليس بحالة مباع، ولا يمكن عمل مرتجع لسيريال متواجد بالمخزن بالفعل.", null, null);
                        }
                    }
                    else if (tt.InventoryEffect == InventoryEffect.IssueStock || IsTransferType(tt))
                    {
                        foreach (var sn in serials)
                        {
                            var val = await _serialService.ValidateSerialForIssueAsync(item.Id, lineWarehouseId, branchId, sn);
                            if (!val.IsValid)
                                return (false, $"السطر {lineNum}: {val.Message}", null, null);
                        }
                    }
                    else if (tt.InventoryEffect == InventoryEffect.ReceiveStock)
                    {
                        foreach (var sn in serials)
                        {
                            var val = await _serialService.ValidateSerialForReceiveAsync(item.Id, sn);
                            if (!val.IsValid)
                                return (false, $"السطر {lineNum}: {val.Message}", null, null);
                        }
                    }
                }

                decimal gross = Math.Round(l.Quantity * l.UnitPrice, 4);
                decimal disc = Math.Round(l.DiscountAmount, 4);
                decimal afterDisc = Math.Max(0, gross - disc);
                bool hasTaxConfigured = tt.DefaultTaxAccountId.HasValue && tt.DefaultTaxAccountId.Value > 0;
                decimal effectiveTaxRate = hasTaxConfigured ? l.TaxRate : 0m;
                decimal tax = effectiveTaxRate > 0 ? Math.Round(afterDisc * (effectiveTaxRate / 100m), 4) : 0m;
                decimal lineTotal = afterDisc + tax;

                var line = new DocumentLine
                {
                    LineNumber = lineNum++,
                    ItemId = l.ItemId,
                    Item = item,
                    UnitId = l.UnitId,
                    ConversionRate = l.ConversionRate > 0 ? l.ConversionRate : 1.0m,
                    Quantity = l.Quantity,
                    ConvertedQuantity = 0m,
                    UnitPrice = l.UnitPrice,
                    DiscountAmount = disc,
                    TaxRate = effectiveTaxRate,
                    TaxAmount = tax,
                    LineTotal = lineTotal,
                    WarehouseId = lineWarehouseId > 0 ? lineWarehouseId : null,
                    CostCenterId = l.CostCenterId,
                    Notes = l.Notes?.Trim(),
                    CreatedAt = DateTime.UtcNow
                };

                if (l.SourceDocumentLineId.HasValue && l.SourceDocumentLineId.Value > 0)
                {
                    line.SourceLineLinks.Add(new DocumentLineLink
                    {
                        SourceDocumentLineId = l.SourceDocumentLineId.Value,
                        ItemId = l.ItemId,
                        ConvertedQuantity = l.Quantity,
                        CreatedAt = DateTime.UtcNow
                    });
                }

                if (l.SerialNumbers != null && l.SerialNumbers.Any())
                {
                    foreach (var sn in l.SerialNumbers.Distinct(StringComparer.Ordinal))
                    {
                        int? serialId = null;
                        if (tt.InventoryEffect == InventoryEffect.IssueStock)
                        {
                            var existingSerial = await _context.ItemSerialNumbers
                                .AsNoTracking()
                                .FirstOrDefaultAsync(s => s.ItemId == l.ItemId && s.SerialNumber == sn.Trim() && s.WarehouseId == lineWarehouseId && s.BranchId == branchId);
                            serialId = existingSerial?.Id;
                        }

                        line.Serials.Add(new DocumentLineSerial
                        {
                            ItemSerialNumberId = serialId,
                            SerialNumber = sn.Trim()
                        });
                    }
                }

                totalBeforeTax += gross;
                totalDiscount += disc;
                totalTax += tax;
                totalNet += lineTotal;

                header.Lines.Add(line);
            }

            // 3. Process Header Adjustments (Charges & Discounts)
            decimal itemLinesDiscount = totalDiscount;
            decimal totalAdditions = 0m;
            decimal partyAdditions = 0m;
            decimal partyHeaderDiscounts = 0m;
            if (dto.Adjustments != null && dto.Adjustments.Any())
            {
                int adjLineNum = 1;
                foreach (var a in dto.Adjustments)
                {
                    var masterAdj = await _context.DocumentAdjustments.FindAsync(a.DocumentAdjustmentId);
                    if (masterAdj == null || !masterAdj.IsActive) continue;

                    decimal adjAmount = 0m;
                    if (a.CalculationMethod == AdjustmentCalculationMethod.Percentage && a.Percentage.HasValue && a.Percentage.Value > 0)
                    {
                        adjAmount = Math.Round(totalBeforeTax * (a.Percentage.Value / 100m), 4);
                    }
                    else
                    {
                        adjAmount = Math.Round(a.Amount, 4);
                    }

                    if (adjAmount <= 0) continue;

                    int adjGlAccId = a.GLAccountId > 0 ? a.GLAccountId : masterAdj.GLAccountId;
                    int? adjCurrencyId = a.CurrencyId ?? masterAdj.CurrencyId ?? header.CurrencyId;
                    decimal docRate = header.ExchangeRate <= 0 ? 1m : header.ExchangeRate;
                    decimal adjRate;
                    if (a.ExchangeRate > 0)
                    {
                        adjRate = a.ExchangeRate;
                    }
                    else if (adjCurrencyId == header.CurrencyId)
                    {
                        adjRate = docRate;
                    }
                    else if (adjCurrencyId.HasValue && adjCurrencyId.Value > 0)
                    {
                        var adjRateRes = await _currencyRateService.ResolveExchangeRateAsync(adjCurrencyId.Value, header.DocumentDate);
                        adjRate = adjRateRes.Success && adjRateRes.Rate > 0
                            ? adjRateRes.Rate
                            : (masterAdj.ExchangeRate > 0 ? masterAdj.ExchangeRate : 1m);
                    }
                    else
                    {
                        adjRate = masterAdj.ExchangeRate > 0 ? masterAdj.ExchangeRate : 1m;
                    }
                    bool affectsParty = masterAdj.AffectsPartyBalance;

                    var adjLine = new DocumentAdjustmentLine
                    {
                        LineNumber = adjLineNum++,
                        DocumentAdjustmentId = masterAdj.Id,
                        AdjustmentType = masterAdj.AdjustmentType,
                        CalculationMethod = a.CalculationMethod,
                        Percentage = a.Percentage,
                        Amount = adjAmount,
                        AmountLocal = Math.Round(adjAmount * adjRate, 4, MidpointRounding.AwayFromZero),
                        CurrencyId = adjCurrencyId,
                        ExchangeRate = adjRate,
                        GLAccountId = adjGlAccId,
                        AffectsPartyBalance = affectsParty,
                        Notes = a.Notes?.Trim(),
                        CreatedAt = DateTime.UtcNow
                    };

                    if (masterAdj.AdjustmentType == AdjustmentType.Addition)
                    {
                        totalAdditions += adjAmount;
                        if (affectsParty) partyAdditions += adjAmount;
                    }
                    else if (masterAdj.AdjustmentType == AdjustmentType.Discount)
                    {
                        totalDiscount += adjAmount;
                        if (affectsParty) partyHeaderDiscounts += adjAmount;
                    }

                    header.Adjustments.Add(adjLine);
                }
            }

            header.TotalAmountBeforeTax = totalBeforeTax;
            header.DiscountAmount = totalDiscount;
            header.TotalAdditions = totalAdditions;
            header.TaxAmount = totalTax;
            header.TotalAmountNet = Math.Max(0, (totalBeforeTax - itemLinesDiscount - partyHeaderDiscounts + partyAdditions + totalTax));

            var strategy = _context.Database.CreateExecutionStrategy();
            return await strategy.ExecuteAsync<(bool Success, string Message, int? DocumentId, string? DocumentNumber)>(async () =>
            {
                using var transaction = await _context.Database.BeginTransactionAsync();
                var branchLock = GetBranchNumberLock(branchId);
                await branchLock.WaitAsync();
                try
                {
                    // Strict Server-side Inventory Availability Validation inside Transaction
                    if (_availabilityService != null && (tt.InventoryEffect == InventoryEffect.IssueStock || tt.InventoryEffect == InventoryEffect.ReserveStock || IsTransferType(tt)))
                    {
                        bool allowNegative = ResolveAllowNegativeStock(dto);
                        var (isAvail, availMsg, _) = await _availabilityService.ValidateDocumentAvailabilityAsync(
                            dto, excludeDocumentId: null, allowNegativeStock: allowNegative);
                        if (!isAvail)
                        {
                            await transaction.RollbackAsync();
                            return (false, availMsg, (int?)null, (string?)null);
                        }
                    }

                    header.DocumentNumber = await GenerateNextDocumentNumberAsync(tt.Id, branchId, activeFY.Id);
                    header.Status = DocumentStatus.Posted;
                    header.UpdatedAt = DateTime.UtcNow;
                    _context.DocumentHeaders.Add(header);
                    await _context.SaveChangesAsync();

                    string partyName = "";
                    if (header.PartyType == DocumentPartyType.Customer && header.PartyId.HasValue)
                    {
                        var cust = await _context.Customers.FindAsync(header.PartyId.Value);
                        partyName = cust?.LocalizedName ?? "";
                    }
                    else if (header.PartyType == DocumentPartyType.Vendor && header.PartyId.HasValue)
                    {
                        var vend = await _context.Vendors.FindAsync(header.PartyId.Value);
                        partyName = vend?.LocalizedName ?? "";
                    }

                    // 1. Process Inventory Effect & Serials immediately inside transaction
                    if (tt.Module == TransactionModule.Sales && tt.BaseNature == DocumentBaseNature.Return)
                    {
                        foreach (var line in header.Lines)
                        {
                            if (line.Item?.TrackingType == ItemTrackingType.SerialNumber && line.Serials.Any())
                            {
                                int whId = line.WarehouseId ?? header.WarehouseId ?? tt.DefaultWarehouseId ?? 0;
                                await _serialService.RegisterSalesReturnSerialsAsync(
                                    header.Id, tt.Code, line.ItemId, whId, header.BranchId, line.Serials.Select(s => s.SerialNumber),
                                    partyId: header.PartyId, partyName: partyName, docNumber: header.DocumentNumber, userId: userId);
                            }
                        }
                    }
                    else if (IsTransferType(tt))
                    {
                        await TransferDocumentSerialsAsync(header, tt, userId);
                    }
                    else if (tt.InventoryEffect == InventoryEffect.IssueStock)
                    {
                        foreach (var line in header.Lines)
                        {
                            if (line.Item?.TrackingType == ItemTrackingType.SerialNumber && line.Serials.Any())
                            {
                                int whId = line.WarehouseId ?? header.WarehouseId ?? tt.DefaultWarehouseId ?? 0;
                                await _serialService.MarkSerialsAsIssuedAsync(
                                    header.Id, tt.Code, line.ItemId, whId, header.BranchId, line.Serials.Select(s => s.SerialNumber),
                                    partyId: header.PartyId, partyName: partyName, docNumber: header.DocumentNumber, userId: userId);
                            }
                        }
                    }
                    else if (tt.InventoryEffect == InventoryEffect.ReceiveStock)
                    {
                        foreach (var line in header.Lines)
                        {
                            if (line.Item?.TrackingType == ItemTrackingType.SerialNumber && line.Serials.Any())
                            {
                                int whId = line.WarehouseId ?? header.WarehouseId ?? tt.DefaultWarehouseId ?? 0;
                                await _serialService.RegisterReceivedSerialsAsync(
                                    header.Id, tt.Code, line.ItemId, whId, header.BranchId, line.Serials.Select(s => s.SerialNumber),
                                    partyId: header.PartyId, partyName: partyName, docNumber: header.DocumentNumber, userId: userId);
                            }
                        }
                    }

                    // 1.5 Process Inventory Costing (Moving Average & Unit Costing)
                    if (tt.AffectsInventory)
                    {
                        if (IsTransferType(tt))
                        {
                            await _costingService.ProcessTransferCostAsync(header);
                        }
                        else if (tt.InventoryEffect == InventoryEffect.ReceiveStock || (tt.Module == TransactionModule.Sales && tt.BaseNature == DocumentBaseNature.Return))
                        {
                            var receiptItemIds = header.Lines.Select(l => l.ItemId).Distinct().ToList();
                            var hasSameDayOrLaterDocs = receiptItemIds.Count > 0 && await _context.DocumentHeaders
                                .IgnoreQueryFilters()
                                .AsNoTracking()
                                .AnyAsync(h => h.Id != header.Id &&
                                               h.BranchId == header.BranchId &&
                                               h.Status == DocumentStatus.Posted &&
                                               h.DocumentDate >= header.DocumentDate.Date &&
                                               h.Lines.Any(l => receiptItemIds.Contains(l.ItemId)));

                            if (hasSameDayOrLaterDocs)
                            {
                                await _costingService.RecalculateCostsAfterPurchaseModificationAsync(header.Id, userId);
                            }
                            else
                            {
                                await _costingService.ProcessReceiptCostAsync(header);
                            }
                        }
                        else if (tt.InventoryEffect == InventoryEffect.IssueStock || (tt.Module == TransactionModule.Purchase && tt.BaseNature == DocumentBaseNature.Return))
                        {
                            await _costingService.ProcessIssueCostAsync(header);
                        }
                        else if (tt.Module == TransactionModule.Transfer)
                        {
                            await _costingService.ProcessTransferCostAsync(header);
                        }
                    }

                    // 2. Process Accounting Effect (Automated Journal Entry) immediately inside transaction
                    if (tt.AccountingEffect != AccountingEffect.None)
                    {
                        var jeRes = await GenerateJournalEntryAsync(header, tt, userId, dto.SourceDocumentIds);
                        if (!jeRes.Success)
                        {
                            await transaction.RollbackAsync();
                            return (false, $"فشل إنشاء القيد المحاسبي: {jeRes.Message}", (int?)null, (string?)null);
                        }
                        header.JournalEntryHeaderId = jeRes.JournalEntryId;
                        await _context.SaveChangesAsync();
                    }

                    // 3. Audit log creation
                    await _audit.LogCreateAsync(
                        screenCode: tt.Module == TransactionModule.Sales ? "DOC_SAL" : "DOC_PUR",
                        screenName: tt.LocalizedName,
                        moduleName: tt.Module == TransactionModule.Sales ? "المبيعات" : "المشتريات",
                        entityName: "DocumentHeader",
                        entityId: header.Id.ToString(),
                        newValues: new
                        {
                            header.Id,
                            header.DocumentNumber,
                            header.DocumentDate,
                            header.BranchId,
                            header.TransactionTypeId,
                            header.PartyId,
                            header.TotalAmountNet,
                            header.SalesmanId,
                            header.DriverId,
                            header.VehicleId,
                            header.AccountantNotes,
                            header.CommissionAccountId,
                            header.CommissionAmount,
                            LinesCount = header.Lines.Count
                        },
                        description: $"إنشاء وترحيل مستند ({tt.LocalizedName}) برقم {header.DocumentNumber}"
                    );

                    await transaction.CommitAsync();
                    return (true, $"تم حفظ وترحيل المستند بنجاح برقم ({header.DocumentNumber}).", (int?)header.Id, (string?)header.DocumentNumber);
                }
                catch (Exception ex)
                {
                    await transaction.RollbackAsync();
                    string msg = ex.InnerException?.Message ?? ex.Message;
                    return (false, $"حدث خطأ أثناء حفظ وترحيل المستند: {msg}", (int?)null, (string?)null);
                }
                finally
                {
                    branchLock.Release();
                }
            });
        }

        public async Task<(bool Success, string Message)> UpdateDocumentAsync(DocumentHeaderDto dto, string userId)
        {
            var header = await _context.DocumentHeaders
                .Include(h => h.TransactionType)
                .Include(h => h.Lines).ThenInclude(l => l.Serials)
                .Include(h => h.Adjustments)
                .FirstOrDefaultAsync(h => h.Id == dto.Id);

            if (header == null) return (false, "المستند غير موجود.");
            if (header.Status == DocumentStatus.Cancelled) return (false, "لا يمكن تعديل مستند ملغي.");

            // P2: Optimistic concurrency check on RowVersion when supplied by caller
            if (dto.RowVersion != null && dto.RowVersion.Length > 0)
            {
                if (header.RowVersion != null && header.RowVersion.Length > 0 && !header.RowVersion.SequenceEqual(dto.RowVersion))
                {
                    return (false, "تم تعديل هذا المستند بواسطة مستخدم آخر. يرجى إعادة تحميل الصفحة والمحاولة مرة أخرى.");
                }
                _context.Entry(header).Property(h => h.RowVersion).OriginalValue = dto.RowVersion;
            }

            bool canEdit = await _ttService.HasPermissionAsync(userId, header.TransactionTypeId, "edit");
            if (!canEdit) return (false, "غير مصرح لك بتعديل هذا المستند.");

            // Strict Period / Month / Year Closure Validation on DocumentDate
            var (isOrigPeriodAllowed, origPeriodError) = await _fiscalPeriodService.ValidateDatePeriodAsync(header.DocumentDate);
            if (!isOrigPeriodAllowed)
                return (false, origPeriodError!);

            if (dto.DocumentDate != header.DocumentDate)
            {
                var (isNewPeriodAllowed, newPeriodError) = await _fiscalPeriodService.ValidateDatePeriodAsync(dto.DocumentDate);
                if (!isNewPeriodAllowed)
                    return (false, newPeriodError!);
            }

            var tt = header.TransactionType!;

            // Strict Inventory Availability Validation on Edit (excluding current document's prior consumption/reservation)
            if (_availabilityService != null && (tt.InventoryEffect == InventoryEffect.IssueStock || tt.InventoryEffect == InventoryEffect.ReserveStock || IsTransferType(tt)))
            {
                if (dto.BranchId <= 0) dto.BranchId = header.BranchId;
                if (dto.TransactionTypeId <= 0) dto.TransactionTypeId = header.TransactionTypeId;

                bool requiresAvailabilityCheck = true;
                if (header.Status == DocumentStatus.Posted && dto.Lines != null && header.Lines.Any())
                {
                    var existingQtyByItemWh = header.Lines
                        .GroupBy(l => (l.ItemId, WhId: l.WarehouseId ?? header.WarehouseId ?? tt.DefaultWarehouseId ?? 0))
                        .ToDictionary(
                            g => g.Key,
                            g => g.Sum(l => l.Quantity * (l.ConversionRate > 0 ? l.ConversionRate : 1.0m)));

                    var newQtyByItemWh = dto.Lines
                        .GroupBy(l => (l.ItemId, WhId: l.WarehouseId ?? dto.WarehouseId ?? tt.DefaultWarehouseId ?? 0))
                        .ToDictionary(
                            g => g.Key,
                            g => g.Sum(l => l.Quantity * (l.ConversionRate > 0 ? l.ConversionRate : 1.0m)));

                    // If no item/warehouse increased its quantity compared to the already-posted document (e.g. price-only edit),
                    // skip availability blocking so price/tax/notes edits are always permitted.
                    bool anyQuantityIncreased = newQtyByItemWh.Any(kvp =>
                        !existingQtyByItemWh.TryGetValue(kvp.Key, out var oldQty) || kvp.Value > oldQty);

                    requiresAvailabilityCheck = anyQuantityIncreased;
                }

                if (requiresAvailabilityCheck)
                {
                    bool allowNegative = ResolveAllowNegativeStock(dto);
                    var (isAvail, availMsg, _) = await _availabilityService.ValidateDocumentAvailabilityAsync(
                        dto, excludeDocumentId: header.Id, allowNegativeStock: allowNegative);
                    if (!isAvail)
                        return (false, availMsg);
                }
            }

            // Currency & Exchange Rate Validation on Edit
            string? updPartyTypeStr = dto.PartyType == DocumentPartyType.Customer ? "Customer" : (dto.PartyType == DocumentPartyType.Vendor ? "Vendor" : null);
            int targetCurrId = dto.CurrencyId > 0 ? dto.CurrencyId : header.CurrencyId;
            decimal targetRate = header.ExchangeRate;
            bool canOverrideRate = _currentUser.HasPermission("MasterData.CurrencyRates.Override");
            var targetCurr = await _context.Currencies.AsNoTracking().FirstOrDefaultAsync(c => c.Id == targetCurrId);
            bool isTargetBaseCurr = targetCurr != null && targetCurr.IsBaseCurrency;

            if (dto.DocumentDate != header.DocumentDate || targetCurrId != header.CurrencyId || dto.PartyId != header.PartyId)
            {
                var (isUpdCurrValid, updCurrError, updResolvedRate) = await _currencyRateService.ValidateAndResolveDocumentCurrencyAsync(
                    updPartyTypeStr,
                    dto.PartyId,
                    dto.PaymentMethod == VoucherPaymentMethod.Cash ? dto.CashBankAccountId : null,
                    targetCurrId,
                    dto.DocumentDate,
                    dto.ExchangeRate);

                if (!isUpdCurrValid)
                    return (false, updCurrError ?? "خطأ في التحقق من عملة وسعر صرف المستند.");

                targetRate = isTargetBaseCurr ? 1.0m : ((canOverrideRate && dto.ExchangeRate > 0) ? dto.ExchangeRate : updResolvedRate);
            }
            else if (!isTargetBaseCurr && canOverrideRate && dto.ExchangeRate > 0 && dto.ExchangeRate != header.ExchangeRate)
            {
                targetRate = dto.ExchangeRate;
            }
            else if (isTargetBaseCurr)
            {
                targetRate = 1.0m;
            }

            // Purchase Quantity Reduction Validation: prevent reducing quantities below consumed amounts in subsequent issues
            if (header.Status == DocumentStatus.Posted && tt.Module == TransactionModule.Purchase && tt.BaseNature != DocumentBaseNature.Return && dto.Lines != null)
            {
                foreach (var lineDto in dto.Lines)
                {
                    int whId = lineDto.WarehouseId ?? dto.WarehouseId ?? tt.DefaultWarehouseId ?? 0;
                    decimal conv = lineDto.ConversionRate > 0 ? lineDto.ConversionRate : 1.0m;
                    decimal newBaseQty = lineDto.Quantity * conv;
                    var (canModify, qtyError) = await _costingService.ValidatePurchaseQuantityReductionAsync(header.Id, lineDto.ItemId, whId, newBaseQty);
                    if (!canModify)
                        return (false, qtyError ?? "لا يمكن تخفيض الكمية المشتراة لاستهلاك جزء منها في حركات صرف لاحقة.");
                }

                // P1: Existing lines removed entirely from the edited document are a reduction to zero for their (Item, Warehouse)
                var incomingKeys = dto.Lines
                    .Select(l => (l.ItemId, WhId: l.WarehouseId ?? dto.WarehouseId ?? tt.DefaultWarehouseId ?? 0))
                    .ToHashSet();
                var removedKeys = header.Lines
                    .Select(l => (l.ItemId, WhId: l.WarehouseId ?? header.WarehouseId ?? tt.DefaultWarehouseId ?? 0))
                    .Where(k => k.WhId > 0 && !incomingKeys.Contains(k))
                    .Distinct()
                    .ToList();
                foreach (var (remItemId, remWhId) in removedKeys)
                {
                    var (canRemove, remError) = await _costingService.ValidatePurchaseQuantityReductionAsync(header.Id, remItemId, remWhId, 0m);
                    if (!canRemove)
                        return (false, remError ?? "لا يمكن حذف سطر مشتريات تم استهلاك كميته في حركات صرف لاحقة.");
                }
            }

            // Additional Data & Commission Server-Side Validation
            var (isAdditionalValid, additionalError) = await ValidateAdditionalDataAsync(dto, header.BranchId, existing: header);
            if (!isAdditionalValid)
                return (false, additionalError!);

            var strategy = _context.Database.CreateExecutionStrategy();
            return await strategy.ExecuteAsync<(bool Success, string Message)>(async () =>
            {
                using var transaction = await _context.Database.BeginTransactionAsync();
                try
                {
                    var oldValues = new
                    {
                        header.DocumentDate,
                        header.DueDate,
                        header.PartyType,
                        header.PartyId,
                        header.PaymentMethod,
                        header.CashBankAccountId,
                        header.WarehouseId,
                        header.CurrencyId,
                        header.ExchangeRate,
                        header.ReferenceNumber,
                        header.Notes,
                        header.SalesmanId,
                        header.DriverId,
                        header.VehicleId,
                        header.AccountantNotes,
                        header.CommissionAccountId,
                        header.CommissionAmount
                    };

                    // If document had a linked Journal Entry, detach FK and remove old one so it regenerates updated entries
                    var detachedCostAdjRecords = new List<CostAdjustmentRecord>();
                    if (header.JournalEntryHeaderId.HasValue)
                    {
                        int oldJeId = header.JournalEntryHeaderId.Value;
                        header.JournalEntryHeaderId = null;
                        detachedCostAdjRecords = await DetachCostAdjustmentJournalEntryAsync(oldJeId);
                        await _context.SaveChangesAsync();

                        var oldJe = await _context.JournalEntryHeaders
                            .IgnoreQueryFilters()
                            .Include(j => j.Lines)
                            .FirstOrDefaultAsync(j => j.Id == oldJeId);
                        if (oldJe != null)
                        {
                            _context.JournalEntryLines.RemoveRange(oldJe.Lines);
                            _context.JournalEntryHeaders.Remove(oldJe);
                            await _context.SaveChangesAsync();
                        }
                    }

                    header.DocumentDate = dto.DocumentDate;
                    header.DueDate = dto.DueDate;
                    header.PartyType = dto.PartyType;
                    header.PartyId = dto.PartyId;
                    header.PaymentMethod = dto.PaymentMethod;
                    header.CashBankAccountId = dto.CashBankAccountId;
                    header.WarehouseId = dto.WarehouseId;
                    if (dto.CurrencyId > 0)
                    {
                        header.CurrencyId = dto.CurrencyId;
                    }
                    header.ExchangeRate = targetRate > 0 ? targetRate : (dto.ExchangeRate > 0 ? dto.ExchangeRate : 1.0m);
                    header.ReferenceNumber = dto.ReferenceNumber?.Trim();
                    header.Notes = dto.Notes?.Trim();
                    header.SalesmanId = dto.SalesmanId;
                    header.DriverId = dto.DriverId;
                    header.VehicleId = dto.VehicleId;
                    header.AccountantNotes = string.IsNullOrWhiteSpace(dto.AccountantNotes) ? null : dto.AccountantNotes.Trim();
                    header.CommissionAccountId = dto.CommissionAccountId;
                    header.CommissionAmount = dto.CommissionAmount;
                    header.UpdatedAt = DateTime.UtcNow;

                    List<ItemSerialNumber> existingReceivedSerials = new();
                    if (dto.Lines != null && dto.Lines.Any())
                    {
                        // 1. Serials validation & revert
                        if (IsSalesReturnType(tt))
                        {
                            // P1: Sales Return serials are restored to their prior Sold state before re-applying the edited return
                            await _serialService.RevertSalesReturnSerialsAsync(header.Id, tt.Code);
                        }
                        else if (IsTransferType(tt))
                        {
                            // P1: Move transferred serials back to the source warehouse before re-applying the edited transfer
                            await _serialService.RevertTransferredSerialsAsync(header.Id, tt.Code);
                        }
                        else if (tt.InventoryEffect == InventoryEffect.IssueStock)
                        {
                            await _serialService.RevertIssuedSerialsAsync(header.Id, tt.Code);
                        }
                        else if (tt.InventoryEffect == InventoryEffect.ReceiveStock)
                        {
                            // Load all serials previously received by this document
                            existingReceivedSerials = await _context.ItemSerialNumbers
                                .IgnoreQueryFilters()
                                .Where(s => s.SourceDocId == header.Id && s.SourceDocType == tt.Code)
                                .ToListAsync();

                            var incomingSerialsSet = dto.Lines
                                .Where(l => l.SerialNumbers != null)
                                .SelectMany(l => l.SerialNumbers)
                                .Select(s => s.Trim())
                                .Distinct(StringComparer.OrdinalIgnoreCase)
                                .ToHashSet(StringComparer.OrdinalIgnoreCase);

                            var removedSerials = existingReceivedSerials
                                .Where(s => !incomingSerialsSet.Contains(s.SerialNumber))
                                .ToList();

                            // Validate: Can NOT remove/cancel any serial that has been sold or issued in subsequent transactions
                            var cannotRemove = removedSerials
                                .Where(s => s.Status != ItemSerialStatus.Available || s.OutDocId.HasValue)
                                .Select(s => s.SerialNumber)
                                .ToList();

                            if (cannotRemove.Any())
                            {
                                return (false, $"لا يمكن إلغاء أو حذف السيريالات التالية من الفاتورة ({header.DocumentNumber}) لأنها تم بيعها أو صرفها بالفعل في حركات لاحقة: {string.Join(", ", cannotRemove)}. يرجى إلغاء حركات البيع أو الصرف المرتبطة بها أولاً.");
                            }

                            // Validate: Cannot change ItemId for sold serials
                            foreach (var s in existingReceivedSerials.Where(s => s.Status != ItemSerialStatus.Available || s.OutDocId.HasValue))
                            {
                                var matchingLine = dto.Lines.FirstOrDefault(l => l.SerialNumbers != null && l.SerialNumbers.Any(sn => string.Equals(sn.Trim(), s.SerialNumber, StringComparison.OrdinalIgnoreCase)));
                                if (matchingLine != null && matchingLine.ItemId != s.ItemId)
                                {
                                    return (false, $"لا يمكن تغيير الصنف للسيريال المباع ({s.SerialNumber}).");
                                }
                            }

                            // Revert only the removed serials that are still Available
                            // (Deletes brand-new serials, or restores repurchased serials back to their prior Sold state)
                            if (removedSerials.Any())
                            {
                                await _serialService.RevertSpecificReceivedSerialsAsync(
                                    header.Id, tt.Code, removedSerials.Select(r => r.Id));
                            }
                        }

                        // 2. Remove old adjustments and reconcile lines in-place so existing DocumentLine IDs
                        // (and their DocumentLineLinks / ItemCostHistories / CostAdjustmentRecords FKs) are preserved.
                        _context.DocumentAdjustmentLines.RemoveRange(header.Adjustments);
                        header.Adjustments.Clear();

                        var existingLinesById = header.Lines.Where(l => l.Id > 0).ToDictionary(l => l.Id);
                        var matchedExistingIds = new HashSet<int>();

                        decimal totalBeforeTax = 0;
                        decimal totalDiscount = 0;
                        decimal totalTax = 0;
                        decimal totalNet = 0;
                        int lineNum = 1;

                        var itemsDict = await _context.Items
                            .Where(i => dto.Lines.Select(l => l.ItemId).Contains(i.Id))
                            .ToDictionaryAsync(i => i.Id);

                        var documentItemSerials = new HashSet<string>(StringComparer.Ordinal);

                        foreach (var l in dto.Lines)
                        {
                            if (!itemsDict.TryGetValue(l.ItemId, out var item))
                                return (false, $"الصنف رقم {l.ItemId} غير موجود.");

                            if (l.Quantity <= 0)
                                return (false, $"السطر {lineNum}: يجب أن تكون الكمية أكبر من الصفر.");

                            int lineWarehouseId = l.WarehouseId ?? header.WarehouseId ?? tt.DefaultWarehouseId ?? 0;
                            if (lineWarehouseId <= 0 && tt.InventoryEffect != InventoryEffect.None && !item.IsService)
                                return (false, $"السطر {lineNum}: يرجى تحديد المستودع للصنف ({item.LocalizedName}).");

                            // Serial Number Validation
                            if (item.TrackingType == ItemTrackingType.SerialNumber && tt.SerialTrackingPolicy != SerialTrackingPolicy.Disabled)
                            {
                                var serials = l.SerialNumbers ?? new List<string>();
                                if (serials.Count != (int)l.Quantity)
                                {
                                    return (false, $"السطر {lineNum}: الصنف ({item.LocalizedName}) يتطلب إدخال عدد سيريالات ({l.Quantity}) مساوية للكمية تماماً.");
                                }

                                if (serials.Select(s => s.Trim()).Distinct(StringComparer.Ordinal).Count() != serials.Count)
                                {
                                    var dupSn = serials.Select(s => s.Trim()).GroupBy(s => s, StringComparer.Ordinal).First(g => g.Count() > 1).Key;
                                    return (false, $"السطر {lineNum}: تم تكرار رقم السيريال ({dupSn}) في نفس السطر للصنف ({item.LocalizedName}).");
                                }

                                foreach (var sn in serials)
                                {
                                    var trimmedSn = sn.Trim();
                                    if (!documentItemSerials.Add($"{item.Id}:{trimmedSn}"))
                                    {
                                        return (false, $"السطر {lineNum}: رقم السيريال ({trimmedSn}) مكرر في أكثر من سطر داخل نفس المستند للصنف ({item.LocalizedName}).");
                                    }
                                }

                                if (tt.InventoryEffect == InventoryEffect.IssueStock || IsTransferType(tt))
                                {
                                    foreach (var sn in serials)
                                    {
                                        var val = await _serialService.ValidateSerialForIssueAsync(item.Id, lineWarehouseId, header.BranchId, sn);
                                        if (!val.IsValid)
                                            return (false, $"السطر {lineNum}: {val.Message}");
                                    }
                                }
                            }

                            decimal gross = Math.Round(l.Quantity * l.UnitPrice, 4);
                            decimal disc = Math.Round(l.DiscountAmount, 4);
                            decimal afterDisc = Math.Max(0, gross - disc);
                            bool hasTaxConfigured = tt.DefaultTaxAccountId.HasValue && tt.DefaultTaxAccountId.Value > 0;
                            decimal effectiveTaxRate = hasTaxConfigured ? l.TaxRate : 0m;
                            decimal tax = effectiveTaxRate > 0 ? Math.Round(afterDisc * (effectiveTaxRate / 100m), 4) : 0m;
                            decimal lineTotal = afterDisc + tax;

                            DocumentLine? line = null;
                            if (l.Id > 0 && existingLinesById.TryGetValue(l.Id, out var matchedById) && !matchedExistingIds.Contains(matchedById.Id))
                            {
                                line = matchedById;
                            }
                            else if (l.Id == 0)
                            {
                                int expectedLineNum = l.LineNumber > 0 ? l.LineNumber : lineNum;
                                line = header.Lines.FirstOrDefault(el => el.Id > 0 && !matchedExistingIds.Contains(el.Id) && el.LineNumber == expectedLineNum && el.ItemId == l.ItemId)
                                    ?? header.Lines.FirstOrDefault(el => el.Id > 0 && !matchedExistingIds.Contains(el.Id) && el.ItemId == l.ItemId);
                            }

                            bool isNewLine = line == null;
                            if (isNewLine)
                            {
                                line = new DocumentLine
                                {
                                    DocumentHeaderId = header.Id,
                                    CreatedAt = DateTime.UtcNow
                                };
                            }
                            else
                            {
                                matchedExistingIds.Add(line!.Id);
                                if (line.Serials.Any())
                                {
                                    _context.DocumentLineSerials.RemoveRange(line.Serials);
                                    line.Serials.Clear();
                                }
                            }

                            line!.LineNumber = lineNum++;
                            line.ItemId = l.ItemId;
                            line.Item = item;
                            line.UnitId = l.UnitId;
                            line.ConversionRate = l.ConversionRate > 0 ? l.ConversionRate : 1.0m;
                            line.Quantity = l.Quantity;
                            line.UnitPrice = l.UnitPrice;
                            line.DiscountAmount = disc;
                            line.TaxRate = effectiveTaxRate;
                            line.TaxAmount = tax;
                            line.LineTotal = lineTotal;
                            line.WarehouseId = lineWarehouseId > 0 ? lineWarehouseId : null;
                            line.CostCenterId = l.CostCenterId;
                            line.Notes = l.Notes?.Trim();

                            if (l.SerialNumbers != null && l.SerialNumbers.Any())
                            {
                                foreach (var sn in l.SerialNumbers.Distinct(StringComparer.Ordinal))
                                {
                                    int? serialId = null;
                                    var snTrim = sn.Trim();
                                    if (tt.InventoryEffect == InventoryEffect.IssueStock)
                                    {
                                        var existingSerial = await _context.ItemSerialNumbers
                                            .AsNoTracking()
                                            .FirstOrDefaultAsync(s => s.ItemId == l.ItemId && s.SerialNumber == snTrim && s.WarehouseId == lineWarehouseId && s.BranchId == header.BranchId);
                                        serialId = existingSerial?.Id;
                                    }
                                    else if (tt.InventoryEffect == InventoryEffect.ReceiveStock)
                                    {
                                        var existingSn = existingReceivedSerials.FirstOrDefault(s => string.Equals(s.SerialNumber, snTrim, StringComparison.OrdinalIgnoreCase));
                                        serialId = existingSn?.Id;
                                    }

                                    line.Serials.Add(new DocumentLineSerial
                                    {
                                        ItemSerialNumberId = serialId,
                                        SerialNumber = snTrim
                                    });
                                }
                            }

                            totalBeforeTax += gross;
                            totalDiscount += disc;
                            totalTax += tax;
                            totalNet += lineTotal;

                            if (isNewLine)
                            {
                                header.Lines.Add(line);
                            }
                        }

                        var removedLines = header.Lines.Where(el => el.Id > 0 && !matchedExistingIds.Contains(el.Id)).ToList();
                        if (removedLines.Any())
                        {
                            var removedLineIds = removedLines.Select(rl => rl.Id).ToList();

                            bool hasDownstreamLinks = await _context.DocumentLineLinks
                                .AnyAsync(ll => removedLineIds.Contains(ll.SourceDocumentLineId));
                            if (hasDownstreamLinks)
                            {
                                await transaction.RollbackAsync();
                                return (false, "لا يمكن حذف سطر مرتبط بمستند آخر محوّل إليه.");
                            }

                            var incomingLinks = await _context.DocumentLineLinks
                                .Include(ll => ll.SourceDocumentLine)
                                .Where(ll => removedLineIds.Contains(ll.TargetDocumentLineId))
                                .ToListAsync();
                            if (incomingLinks.Any())
                            {
                                foreach (var link in incomingLinks)
                                {
                                    if (link.SourceDocumentLine != null)
                                    {
                                        link.SourceDocumentLine.ConvertedQuantity = Math.Max(0m, link.SourceDocumentLine.ConvertedQuantity - link.ConvertedQuantity);
                                    }
                                }
                                _context.DocumentLineLinks.RemoveRange(incomingLinks);
                            }

                            var linkedHistories = await _context.ItemCostHistories
                                .Where(h => h.DocumentLineId.HasValue && removedLineIds.Contains(h.DocumentLineId.Value))
                                .ToListAsync();
                            foreach (var h in linkedHistories)
                                h.DocumentLineId = null;

                            var linkedCostAdjustments = await _context.CostAdjustmentRecords
                                .Where(r => r.AffectedDocumentLineId.HasValue && removedLineIds.Contains(r.AffectedDocumentLineId.Value))
                                .ToListAsync();
                            foreach (var r in linkedCostAdjustments)
                                r.AffectedDocumentLineId = null;

                            foreach (var rl in removedLines)
                                header.Lines.Remove(rl);
                            _context.DocumentLines.RemoveRange(removedLines);
                        }

                        // Adjustments
                        decimal itemLinesDiscount = totalDiscount;
                        decimal totalAdditions = 0m;
                        decimal partyAdditions = 0m;
                        decimal partyHeaderDiscounts = 0m;
                        if (dto.Adjustments != null && dto.Adjustments.Any())
                        {
                            int adjLineNum = 1;
                            foreach (var a in dto.Adjustments)
                            {
                                var masterAdj = await _context.DocumentAdjustments.FindAsync(a.DocumentAdjustmentId);
                                if (masterAdj == null || !masterAdj.IsActive) continue;

                                decimal adjAmount = 0m;
                                if (a.CalculationMethod == AdjustmentCalculationMethod.Percentage && a.Percentage.HasValue && a.Percentage.Value > 0)
                                {
                                    adjAmount = Math.Round(totalBeforeTax * (a.Percentage.Value / 100m), 4);
                                }
                                else
                                {
                                    adjAmount = Math.Round(a.Amount, 4);
                                }

                                if (adjAmount <= 0) continue;
                                int adjGlAccId = a.GLAccountId > 0 ? a.GLAccountId : masterAdj.GLAccountId;
                                int? adjCurrencyId = a.CurrencyId ?? masterAdj.CurrencyId ?? header.CurrencyId;
                                decimal docRate = header.ExchangeRate <= 0 ? 1m : header.ExchangeRate;
                                decimal adjRate;
                                if (a.ExchangeRate > 0)
                                {
                                    adjRate = a.ExchangeRate;
                                }
                                else if (adjCurrencyId == header.CurrencyId)
                                {
                                    adjRate = docRate;
                                }
                                else if (adjCurrencyId.HasValue && adjCurrencyId.Value > 0)
                                {
                                    var adjRateRes = await _currencyRateService.ResolveExchangeRateAsync(adjCurrencyId.Value, header.DocumentDate);
                                    adjRate = adjRateRes.Success && adjRateRes.Rate > 0
                                        ? adjRateRes.Rate
                                        : (masterAdj.ExchangeRate > 0 ? masterAdj.ExchangeRate : 1m);
                                }
                                else
                                {
                                    adjRate = masterAdj.ExchangeRate > 0 ? masterAdj.ExchangeRate : 1m;
                                }
                                bool affectsParty = masterAdj.AffectsPartyBalance;

                                var adjLine = new DocumentAdjustmentLine
                                {
                                    DocumentHeaderId = header.Id,
                                    LineNumber = adjLineNum++,
                                    DocumentAdjustmentId = masterAdj.Id,
                                    AdjustmentType = masterAdj.AdjustmentType,
                                    CalculationMethod = a.CalculationMethod,
                                    Percentage = a.Percentage,
                                    Amount = adjAmount,
                                    AmountLocal = Math.Round(adjAmount * adjRate, 4, MidpointRounding.AwayFromZero),
                                    CurrencyId = adjCurrencyId,
                                    ExchangeRate = adjRate,
                                    GLAccountId = adjGlAccId,
                                    AffectsPartyBalance = affectsParty,
                                    Notes = a.Notes?.Trim(),
                                    CreatedAt = DateTime.UtcNow
                                };

                                if (masterAdj.AdjustmentType == AdjustmentType.Addition)
                                {
                                    totalAdditions += adjAmount;
                                    if (affectsParty) partyAdditions += adjAmount;
                                }
                                else if (masterAdj.AdjustmentType == AdjustmentType.Discount)
                                {
                                    totalDiscount += adjAmount;
                                    if (affectsParty) partyHeaderDiscounts += adjAmount;
                                }

                                header.Adjustments.Add(adjLine);
                            }
                        }

                        header.TotalAmountBeforeTax = totalBeforeTax;
                        header.DiscountAmount = totalDiscount;
                        header.TotalAdditions = totalAdditions;
                        header.TaxAmount = totalTax;
                        header.TotalAmountNet = Math.Max(0, (totalBeforeTax - itemLinesDiscount - partyHeaderDiscounts + partyAdditions + totalTax));

                        await _context.SaveChangesAsync();

                        // Reapply serials
                        string partyName = "";
                        if (header.PartyType == DocumentPartyType.Customer && header.PartyId.HasValue)
                        {
                            var cust = await _context.Customers.FindAsync(header.PartyId.Value);
                            partyName = cust?.LocalizedName ?? "";
                        }
                        else if (header.PartyType == DocumentPartyType.Vendor && header.PartyId.HasValue)
                        {
                            var vend = await _context.Vendors.FindAsync(header.PartyId.Value);
                            partyName = vend?.LocalizedName ?? "";
                        }

                        if (IsSalesReturnType(tt))
                        {
                            foreach (var line in header.Lines)
                            {
                                if (line.Item?.TrackingType == ItemTrackingType.SerialNumber && line.Serials.Any())
                                {
                                    int whId = line.WarehouseId ?? header.WarehouseId ?? tt.DefaultWarehouseId ?? 0;
                                    await _serialService.RegisterSalesReturnSerialsAsync(
                                        header.Id, tt.Code, line.ItemId, whId, header.BranchId, line.Serials.Select(s => s.SerialNumber),
                                        partyId: header.PartyId, partyName: partyName, docNumber: header.DocumentNumber, userId: userId);
                                }
                            }
                        }
                        else if (IsTransferType(tt))
                        {
                            await TransferDocumentSerialsAsync(header, tt, userId);
                        }
                        else if (tt.InventoryEffect == InventoryEffect.IssueStock)
                        {
                            foreach (var line in header.Lines)
                            {
                                if (line.Serials.Any())
                                {
                                    int whId = line.WarehouseId ?? header.WarehouseId ?? tt.DefaultWarehouseId ?? 0;
                                    await _serialService.MarkSerialsAsIssuedAsync(
                                        header.Id, tt.Code, line.ItemId, whId, header.BranchId, line.Serials.Select(s => s.SerialNumber),
                                        partyId: header.PartyId, partyName: partyName, docNumber: header.DocumentNumber, userId: userId);
                                }
                            }
                        }
                        else if (tt.InventoryEffect == InventoryEffect.ReceiveStock)
                        {
                            foreach (var line in header.Lines)
                            {
                                if (line.Serials.Any())
                                {
                                    int whId = line.WarehouseId ?? header.WarehouseId ?? tt.DefaultWarehouseId ?? 0;
                                    var brandNewSerials = line.Serials
                                        .Where(s => !existingReceivedSerials.Any(es => string.Equals(es.SerialNumber, s.SerialNumber, StringComparison.OrdinalIgnoreCase)))
                                        .Select(s => s.SerialNumber)
                                        .ToList();

                                    if (brandNewSerials.Any())
                                    {
                                        await _serialService.RegisterReceivedSerialsAsync(
                                            header.Id, tt.Code, line.ItemId, whId, header.BranchId, brandNewSerials,
                                            partyId: header.PartyId, partyName: partyName, docNumber: header.DocumentNumber, userId: userId);
                                    }

                                    // For kept serials, update warehouse & branch if Available, and preserve sold status
                                    var keptLineSerials = line.Serials
                                        .Where(s => existingReceivedSerials.Any(es => string.Equals(es.SerialNumber, s.SerialNumber, StringComparison.OrdinalIgnoreCase)))
                                        .Select(s => s.SerialNumber)
                                        .ToList();

                                    foreach (var ksn in keptLineSerials)
                                    {
                                        var existingRecord = existingReceivedSerials.FirstOrDefault(es => string.Equals(es.SerialNumber, ksn, StringComparison.OrdinalIgnoreCase));
                                        if (existingRecord != null)
                                        {
                                            if (existingRecord.Status == ItemSerialStatus.Available)
                                            {
                                                existingRecord.WarehouseId = whId;
                                                existingRecord.BranchId = header.BranchId;
                                            }

                                            var dls = line.Serials.FirstOrDefault(s => string.Equals(s.SerialNumber, ksn, StringComparison.OrdinalIgnoreCase));
                                            if (dls != null)
                                            {
                                                dls.ItemSerialNumberId = existingRecord.Id;
                                            }
                                        }
                                    }
                                }
                            }
                        }
                    }

                    await _context.SaveChangesAsync();

                    // Process Inventory Costing updates & chronological replay if applicable
                    if (header.Status == DocumentStatus.Posted && tt.AffectsInventory)
                    {
                        if (IsTransferType(tt))
                        {
                            await _costingService.ProcessTransferCostAsync(header);
                        }
                        else if (tt.InventoryEffect == InventoryEffect.ReceiveStock ||
                            tt.InventoryEffect == InventoryEffect.IssueStock ||
                            (tt.Module == TransactionModule.Sales && tt.BaseNature == DocumentBaseNature.Return) ||
                            (tt.Module == TransactionModule.Purchase && tt.BaseNature == DocumentBaseNature.Return))
                        {
                            // Single chronological replay (Date -> Additions first -> Issues -> Id)
                            // Recomputes line costs, rebuilds ItemCostHistories cleanly without duplicates, and updates ItemWarehouseCosts
                            await _costingService.RecalculateCostsAfterPurchaseModificationAsync(header.Id, userId);
                        }
                        else if (tt.Module == TransactionModule.Transfer)
                        {
                            await _costingService.ProcessTransferCostAsync(header);
                        }
                    }

                    // Regenerate accounting entry if applicable
                    if (tt.AccountingEffect != AccountingEffect.None)
                    {
                        var jeRes = await GenerateJournalEntryAsync(header, tt, userId, dto.SourceDocumentIds);
                        if (!jeRes.Success)
                        {
                            await transaction.RollbackAsync();
                            return (false, $"فشل إعادة توليد القيد المحاسبي بعد التعديل: {jeRes.Message}");
                        }
                        header.JournalEntryHeaderId = jeRes.JournalEntryId;
                        if (jeRes.JournalEntryId.HasValue && detachedCostAdjRecords.Any())
                        {
                            foreach (var rec in detachedCostAdjRecords)
                            {
                                rec.AdjustmentJournalEntryId = jeRes.JournalEntryId.Value;
                            }
                        }
                        await _context.SaveChangesAsync();
                    }

                    var newValues = new
                    {
                        header.DocumentDate,
                        header.DueDate,
                        header.PartyType,
                        header.PartyId,
                        header.PaymentMethod,
                        header.CashBankAccountId,
                        header.WarehouseId,
                        header.CurrencyId,
                        header.ExchangeRate,
                        header.ReferenceNumber,
                        header.Notes,
                        header.SalesmanId,
                        header.DriverId,
                        header.VehicleId,
                        header.AccountantNotes,
                        header.CommissionAccountId,
                        header.CommissionAmount
                    };

                    await _audit.LogUpdateAsync(
                        screenCode: tt.Module == TransactionModule.Sales ? "DOC_SAL" : "DOC_PUR",
                        screenName: tt.LocalizedName,
                        moduleName: tt.Module == TransactionModule.Sales ? "المبيعات" : "المشتريات",
                        entityName: "DocumentHeader",
                        entityId: header.Id.ToString(),
                        oldValues: oldValues,
                        newValues: newValues,
                        description: $"تعديل بيانات وترحيل المستند رقم ({header.DocumentNumber})"
                    );

                    await transaction.CommitAsync();
                    return (true, "تم تعديل المستند وإعادة ترحيله بنجاح.");
                }
                catch (DbUpdateConcurrencyException)
                {
                    await transaction.RollbackAsync();
                    return (false, "تم تعديل هذا المستند بواسطة مستخدم آخر. يرجى إعادة تحميل الصفحة والمحاولة مرة أخرى.");
                }
                catch (Exception ex)
                {
                    await transaction.RollbackAsync();
                    string msg = ex.InnerException?.Message ?? ex.Message;
                    return (false, $"حدث خطأ أثناء تعديل المستند: {msg}");
                }
            });
        }

        public async Task<(bool Success, string Message)> DeleteDocumentAsync(int documentId, string userId)
        {
            var header = await _context.DocumentHeaders
                .Include(h => h.TransactionType)
                .FirstOrDefaultAsync(h => h.Id == documentId);
            if (header == null) return (false, "المستند غير موجود.");

            // 1. Period / Month / Fiscal Year Closure Validation strictly on DocumentDate
            var (isPeriodAllowed, periodError) = await _fiscalPeriodService.ValidateDatePeriodAsync(header.DocumentDate);
            if (!isPeriodAllowed)
                return (false, periodError!);

            // 2. Permission Check
            bool canDel = await _ttService.HasPermissionAsync(userId, header.TransactionTypeId, "delete");
            if (!canDel) return (false, "غير مصرح لك بحذف هذا المستند.");

            var tt = header.TransactionType;

            // 3. Prevent deletion if this document is referenced as a source by downstream documents
            bool hasDownstreamConversions = await _context.DocumentConversionLinks
                .AnyAsync(l => l.SourceDocumentId == documentId);
            if (hasDownstreamConversions)
            {
                return (false, $"لا يمكن حذف المستند ({header.DocumentNumber}) لأنه تم تحويله إلى مستندات أخرى لاحقة. يجب حذف أو إلغاء المستندات المحوّل إليها أولاً.");
            }

            var docLinesForChecks = await _context.DocumentLines
                .Include(l => l.Item)
                .Where(l => l.DocumentHeaderId == documentId)
                .ToListAsync();
            var lineIds = docLinesForChecks.Select(l => l.Id).ToList();

            // 2.5 Block deletion if linked to Import Shipments (Landed Cost)
            bool linkedToImportShipment = await _context.ImportShipmentReceipts
                .IgnoreQueryFilters()
                .AnyAsync(r => r.ReceiptDocumentId == documentId)
                || await _context.ImportShipmentPurchaseOrders
                .IgnoreQueryFilters()
                .AnyAsync(p => p.PurchaseOrderId == documentId);
            if (linkedToImportShipment)
            {
                return (false, $"لا يمكن حذف المستند ({header.DocumentNumber}) لأنه مرتبط بشحنة استيراد / تكلفة استيراد. يجب فك الارتباط أولاً.");
            }

            bool hasDownstreamLineLinks = lineIds.Any() && await _context.DocumentLineLinks
                .AnyAsync(l => lineIds.Contains(l.SourceDocumentLineId));
            if (hasDownstreamLineLinks)
            {
                return (false, $"لا يمكن حذف المستند ({header.DocumentNumber}) لأن بعض بنوده مرتبطة بمستندات أخرى لاحقة. يجب حذف المستندات المحوّل إليها أولاً.");
            }

            // 3.5 Validate consumed quantities before deleting a stock-receiving document
            if (tt != null && tt.AffectsInventory && tt.InventoryEffect == InventoryEffect.ReceiveStock)
            {
                foreach (var rLine in docLinesForChecks)
                {
                    if (rLine.Item != null && rLine.Item.IsService) continue;
                    int rWhId = rLine.WarehouseId ?? header.WarehouseId ?? 0;
                    if (rWhId <= 0) continue;

                    var (canModify, qtyErr) = await _costingService.ValidatePurchaseQuantityReductionAsync(
                        header.Id, rLine.ItemId, rWhId, newQuantityBase: 0m);
                    if (!canModify)
                    {
                        return (false, qtyErr ?? $"لا يمكن حذف المستند ({header.DocumentNumber}) لأن الكميات المستلمة قد تم استهلاكها أو بيعها.");
                    }
                }
            }

            var affectedCostKeys = (tt != null && tt.AffectsInventory)
                ? docLinesForChecks
                    .Where(l => l.Item == null || !l.Item.IsService)
                    .Select(l => (l.ItemId, WarehouseId: l.WarehouseId ?? header.WarehouseId ?? 0))
                    .Where(k => k.WarehouseId > 0)
                    .Distinct()
                    .ToList()
                : new List<(int ItemId, int WarehouseId)>();

            // 4. Serial validation: Cannot delete a receiving document if any received serial is sold or used
            if (tt != null && tt.InventoryEffect == InventoryEffect.ReceiveStock)
            {
                var receivedSerials = await _context.ItemSerialNumbers
                    .IgnoreQueryFilters()
                    .Where(s => s.SourceDocId == header.Id && s.SourceDocType == tt.Code)
                    .ToListAsync();

                var soldOrUsed = receivedSerials
                    .Where(s => s.Status != ItemSerialStatus.Available || s.OutDocId.HasValue)
                    .Select(s => s.SerialNumber)
                    .ToList();

                if (soldOrUsed.Any())
                {
                    return (false, $"لا يمكن حذف مستند التوريد ({header.DocumentNumber}) لوجود سيريالات تم بيعها أو صرفها في حركات لاحقة: {string.Join(", ", soldOrUsed)}. يجب إلغاء حركات البيع أو الصرف المرتبطة بها أولاً.");
                }
            }

            var strategy = _context.Database.CreateExecutionStrategy();
            return await strategy.ExecuteAsync<(bool Success, string Message)>(async () =>
            {
                using var transaction = await _context.Database.BeginTransactionAsync();
                try
                {
                    // Revert Serials and Accounting entries
                    if (tt != null)
                    {
                        if (IsSalesReturnType(tt))
                        {
                            await _serialService.RevertSalesReturnSerialsAsync(header.Id, tt.Code);
                        }
                        else if (IsTransferType(tt))
                        {
                            await _serialService.RevertTransferredSerialsAsync(header.Id, tt.Code);
                            if (tt.AffectsInventory)
                                await _costingService.ReverseTransferCostAsync(header.Id);
                        }
                        else if (tt.InventoryEffect == InventoryEffect.IssueStock)
                        {
                            await _serialService.RevertIssuedSerialsAsync(header.Id, tt.Code);
                        }
                        else if (tt.InventoryEffect == InventoryEffect.ReceiveStock)
                        {
                            await _serialService.RevertReceivedSerialsAsync(header.Id, tt.Code);
                        }
                    }

                    if (header.JournalEntryHeaderId.HasValue)
                    {
                        int oldJeId = header.JournalEntryHeaderId.Value;
                        header.JournalEntryHeaderId = null;
                        await DetachCostAdjustmentJournalEntryAsync(oldJeId);
                        await _context.SaveChangesAsync();

                        var je = await _context.JournalEntryHeaders
                            .IgnoreQueryFilters()
                            .Include(j => j.Lines)
                            .FirstOrDefaultAsync(j => j.Id == oldJeId);
                        if (je != null)
                        {
                            _context.JournalEntryLines.RemoveRange(je.Lines);
                            _context.JournalEntryHeaders.Remove(je);
                        }
                    }

                    // 1. Revert converted quantities on upstream source lines if this document was created from conversion
                    if (lineIds.Any())
                    {
                        var incomingLineLinks = await _context.DocumentLineLinks
                            .Include(ll => ll.SourceDocumentLine)
                            .Where(ll => lineIds.Contains(ll.TargetDocumentLineId))
                            .ToListAsync();

                        if (incomingLineLinks.Any())
                        {
                            var affectedSourceHeaderIds = new HashSet<int>();
                            foreach (var link in incomingLineLinks)
                            {
                                if (link.SourceDocumentLine != null)
                                {
                                    link.SourceDocumentLine.ConvertedQuantity = Math.Max(0m, link.SourceDocumentLine.ConvertedQuantity - link.ConvertedQuantity);
                                    affectedSourceHeaderIds.Add(link.SourceDocumentLine.DocumentHeaderId);
                                }
                            }
                            _context.DocumentLineLinks.RemoveRange(incomingLineLinks);
                            await _context.SaveChangesAsync();

                            // Re-evaluate upstream source headers' conversion status
                            foreach (var srcHeaderId in affectedSourceHeaderIds)
                            {
                                var srcHeader = await _context.DocumentHeaders
                                    .Include(h => h.Lines)
                                    .FirstOrDefaultAsync(h => h.Id == srcHeaderId);
                                if (srcHeader != null && srcHeader.Lines.Any())
                                {
                                    bool anyConverted = srcHeader.Lines.Any(l => l.ConvertedQuantity > 0);
                                    bool allFullyConverted = srcHeader.Lines.All(l => l.RemainingQuantity == 0);

                                    if (allFullyConverted)
                                        srcHeader.ConversionStatus = DocumentConversionStatus.FullyConverted;
                                    else if (anyConverted)
                                        srcHeader.ConversionStatus = DocumentConversionStatus.PartiallyConverted;
                                    else
                                        srcHeader.ConversionStatus = DocumentConversionStatus.Unconverted;
                                }
                            }
                        }

                        // Remove conversion links where this document is the target
                        var incomingDocLinks = await _context.DocumentConversionLinks
                            .Where(c => c.TargetDocumentId == documentId)
                            .ToListAsync();
                        if (incomingDocLinks.Any())
                        {
                            _context.DocumentConversionLinks.RemoveRange(incomingDocLinks);
                        }

                        // Detach / nullify ItemCostHistories and CostAdjustmentRecords FKs
                        var linkedHistories = await _context.ItemCostHistories
                            .Where(h => h.DocumentHeaderId == documentId || (h.DocumentLineId.HasValue && lineIds.Contains(h.DocumentLineId.Value)))
                            .ToListAsync();
                        foreach (var h in linkedHistories)
                        {
                            h.DocumentLineId = null;
                        }
                        if (linkedHistories.Any(h => h.DocumentHeaderId == documentId))
                        {
                            _context.ItemCostHistories.RemoveRange(linkedHistories.Where(h => h.DocumentHeaderId == documentId));
                        }

                        var linkedCostAdjustments = await _context.CostAdjustmentRecords
                            .Where(r => r.SourceDocumentHeaderId == documentId || r.AffectedDocumentHeaderId == documentId || (r.AffectedDocumentLineId.HasValue && lineIds.Contains(r.AffectedDocumentLineId.Value)))
                            .ToListAsync();
                        foreach (var r in linkedCostAdjustments)
                        {
                            r.AffectedDocumentLineId = null;
                        }
                        if (linkedCostAdjustments.Any(r => r.SourceDocumentHeaderId == documentId || r.AffectedDocumentHeaderId == documentId))
                        {
                            _context.CostAdjustmentRecords.RemoveRange(linkedCostAdjustments.Where(r => r.SourceDocumentHeaderId == documentId || r.AffectedDocumentHeaderId == documentId));
                        }

                        // Detach LastDocumentId from ItemWarehouseCost
                        var linkedWarehouseCosts = await _context.ItemWarehouseCosts
                            .Where(c => c.LastDocumentId == documentId)
                            .ToListAsync();
                        foreach (var c in linkedWarehouseCosts)
                        {
                            c.LastDocumentId = null;
                        }

                        // Detach PurchaseDocumentHeaderId from FixedAssets
                        var linkedAssets = await _context.FixedAssets
                            .Where(a => a.PurchaseDocumentHeaderId == documentId)
                            .ToListAsync();
                        foreach (var a in linkedAssets)
                        {
                            a.PurchaseDocumentHeaderId = null;
                        }
                    }

                    var oldValues = new
                    {
                        header.Id,
                        header.DocumentNumber,
                        header.BranchId,
                        header.TransactionTypeId,
                        header.TotalAmountNet
                    };

                    string docNum = header.DocumentNumber;

                    int deletedBranchId = header.BranchId;
                    _context.DocumentHeaders.Remove(header);
                    await _context.SaveChangesAsync();

                    // Recalculate Moving Average Cost & subsequent COGS for affected items/warehouses
                    foreach (var (itemId, warehouseId) in affectedCostKeys)
                    {
                        await _costingService.RecalculateItemMovingAverageAsync(itemId, warehouseId, deletedBranchId, userId);
                    }

                    await _audit.LogDeleteAsync(
                        screenCode: tt?.Module == TransactionModule.Sales ? "DOC_SAL" : "DOC_PUR",
                        screenName: tt?.LocalizedName ?? "حذف مستند",
                        moduleName: tt?.Module == TransactionModule.Sales ? "المبيعات" : "المشتريات",
                        entityName: "DocumentHeader",
                        entityId: documentId.ToString(),
                        oldValues: oldValues,
                        description: $"حذف المستند رقم ({docNum}) وإلغاء القيد وحركات السيريال المرتبطة"
                    );

                    await transaction.CommitAsync();
                    return (true, "تم حذف المستند وجميع تأثيراته المحاسبية والمخزنية بنجاح.");
                }
                catch (Exception ex)
                {
                    await transaction.RollbackAsync();
                    string msg = ex.InnerException?.Message ?? ex.Message;
                    return (false, $"حدث خطأ أثناء حذف المستند: {msg}");
                }
            });
        }

        public async Task<(bool Success, string Message, int? JournalEntryId)> PostDocumentAsync(int documentId, string userId)
        {
            var postDocLock = GetPostDocLock(documentId);
            await postDocLock.WaitAsync();
            try
            {
                var strategy = _context.Database.CreateExecutionStrategy();
                return await strategy.ExecuteAsync<(bool Success, string Message, int? JournalEntryId)>(async () =>
                {
                    bool ownsTransaction = _context.Database.IsRelational() && _context.Database.CurrentTransaction == null;
                    await using var transaction = ownsTransaction
                        ? await _context.Database.BeginTransactionAsync(System.Data.IsolationLevel.ReadCommitted)
                        : null;

                    if (_context.Database.IsRelational())
                    {
                        await _context.Database.ExecuteSqlRawAsync(
                            "SELECT 1 FROM DocumentHeaders WITH (UPDLOCK, ROWLOCK) WHERE Id = {0}", documentId);
                    }
                    var doc = await _context.DocumentHeaders
                        .Include(h => h.TransactionType)
                        .Include(h => h.Lines).ThenInclude(l => l.Serials)
                        .Include(h => h.Lines).ThenInclude(l => l.Item)
                        .Include(h => h.Adjustments).ThenInclude(a => a.DocumentAdjustment)
                        .Include(h => h.Adjustments).ThenInclude(a => a.Currency)
                        .Include(h => h.Adjustments).ThenInclude(a => a.GLAccount)
                        .FirstOrDefaultAsync(h => h.Id == documentId);

                    if (doc == null)
                    {
                        if (transaction != null) await transaction.RollbackAsync();
                        return (false, "المستند غير موجود.", null);
                    }
                    if (doc.Status == DocumentStatus.Posted)
                    {
                        if (transaction != null) await transaction.RollbackAsync();
                        return (false, "المستند مرحل بالفعل.", null);
                    }

                    var (isPeriodAllowed, periodError) = await _fiscalPeriodService.ValidateDatePeriodAsync(doc.DocumentDate);
                    if (!isPeriodAllowed)
                    {
                        if (transaction != null) await transaction.RollbackAsync();
                        return (false, periodError!, null);
                    }

                    bool canPost = await _ttService.HasPermissionAsync(userId, doc.TransactionTypeId, "post");
                    if (!canPost)
                    {
                        if (transaction != null) await transaction.RollbackAsync();
                        return (false, "غير مصرح لك بترحيل هذا المستند.", null);
                    }

                    var tt = doc.TransactionType!;

                    // Strict Inventory Availability Validation on Post
                    if (_availabilityService != null && (tt.InventoryEffect == InventoryEffect.IssueStock || tt.InventoryEffect == InventoryEffect.ReserveStock || IsTransferType(tt)))
                    {
                        var docDto = await GetDocumentByIdAsync(doc.Id);
                        if (docDto != null)
                        {
                            bool allowNegative = ResolveAllowNegativeStock(docDto);
                            var (isAvail, availMsg, _) = await _availabilityService.ValidateDocumentAvailabilityAsync(
                                docDto, excludeDocumentId: doc.Id, allowNegativeStock: allowNegative);
                            if (!isAvail)
                            {
                                if (transaction != null) await transaction.RollbackAsync();
                                return (false, availMsg, null);
                            }
                        }
                    }

                    string partyName = "";
                    if (doc.PartyType == DocumentPartyType.Customer && doc.PartyId.HasValue)
                    {
                var cust = await _context.Customers.FindAsync(doc.PartyId.Value);
                partyName = cust?.LocalizedName ?? "";
            }
            else if (doc.PartyType == DocumentPartyType.Vendor && doc.PartyId.HasValue)
            {
                var vend = await _context.Vendors.FindAsync(doc.PartyId.Value);
                partyName = vend?.LocalizedName ?? "";
            }

            // 1. Process Inventory Effect & Serials
            if (tt.Module == TransactionModule.Sales && tt.BaseNature == DocumentBaseNature.Return)
            {
                // Sales Return: Reactivate serial to Available in receiving branch & warehouse
                foreach (var line in doc.Lines)
                {
                    if (line.Item?.TrackingType == ItemTrackingType.SerialNumber && line.Serials.Any())
                    {
                        int whId = line.WarehouseId ?? doc.WarehouseId ?? tt.DefaultWarehouseId ?? 0;
                        await _serialService.RegisterSalesReturnSerialsAsync(
                            doc.Id, tt.Code, line.ItemId, whId, doc.BranchId, line.Serials.Select(s => s.SerialNumber),
                            partyId: doc.PartyId, partyName: partyName, docNumber: doc.DocumentNumber, userId: userId);
                    }
                }
            }
            else if (IsTransferType(tt))
            {
                await TransferDocumentSerialsAsync(doc, tt, userId);
            }
            else if (tt.InventoryEffect == InventoryEffect.IssueStock)
            {
                foreach (var line in doc.Lines)
                {
                    if (line.Item?.TrackingType == ItemTrackingType.SerialNumber && line.Serials.Any())
                    {
                        int whId = line.WarehouseId ?? doc.WarehouseId ?? tt.DefaultWarehouseId ?? 0;
                        await _serialService.MarkSerialsAsIssuedAsync(
                            doc.Id, tt.Code, line.ItemId, whId, doc.BranchId, line.Serials.Select(s => s.SerialNumber),
                            partyId: doc.PartyId, partyName: partyName, docNumber: doc.DocumentNumber, userId: userId);
                    }
                }
            }
            else if (tt.InventoryEffect == InventoryEffect.ReceiveStock)
            {
                foreach (var line in doc.Lines)
                {
                    if (line.Item?.TrackingType == ItemTrackingType.SerialNumber && line.Serials.Any())
                    {
                        int whId = line.WarehouseId ?? doc.WarehouseId ?? tt.DefaultWarehouseId ?? 0;
                        await _serialService.RegisterReceivedSerialsAsync(
                            doc.Id, tt.Code, line.ItemId, whId, doc.BranchId, line.Serials.Select(s => s.SerialNumber),
                            partyId: doc.PartyId, partyName: partyName, docNumber: doc.DocumentNumber, userId: userId);
                    }
                }
            }

            // 1.5 Process Inventory Costing (Moving Average & Unit Costing)
            if (tt.AffectsInventory)
            {
                if (IsTransferType(tt))
                {
                    await _costingService.ProcessTransferCostAsync(doc);
                }
                else if (tt.InventoryEffect == InventoryEffect.ReceiveStock || (tt.Module == TransactionModule.Sales && tt.BaseNature == DocumentBaseNature.Return))
                {
                    await _costingService.ProcessReceiptCostAsync(doc);
                }
                else if (tt.InventoryEffect == InventoryEffect.IssueStock || (tt.Module == TransactionModule.Purchase && tt.BaseNature == DocumentBaseNature.Return))
                {
                    await _costingService.ProcessIssueCostAsync(doc);
                }
                else if (tt.Module == TransactionModule.Transfer)
                {
                    await _costingService.ProcessTransferCostAsync(doc);
                }
            }

            // 2. Process Accounting Effect (Automated Journal Entry)
            int? jeId = null;
            if (tt.AccountingEffect != AccountingEffect.None)
            {
                var jeRes = await GenerateJournalEntryAsync(doc, tt, userId);
                if (!jeRes.Success)
                {
                    if (transaction != null) await transaction.RollbackAsync();
                    return (false, $"فشل إنشاء القيد المحاسبي: {jeRes.Message}", null);
                }
                jeId = jeRes.JournalEntryId;
                doc.JournalEntryHeaderId = jeId;
            }

            try
            {
                doc.Status = DocumentStatus.Posted;
                doc.UpdatedAt = DateTime.UtcNow;
                await _context.SaveChangesAsync();

                // If posting a receipt on the same date as (or before) existing posted movements, replay chronologically (Date -> Additions first -> Issues)
                if (tt.AffectsInventory && (tt.InventoryEffect == InventoryEffect.ReceiveStock || (tt.Module == TransactionModule.Sales && tt.BaseNature == DocumentBaseNature.Return)))
                {
                    var receiptItemIds = doc.Lines.Select(l => l.ItemId).Distinct().ToList();
                    var hasSameDayOrLaterDocs = receiptItemIds.Count > 0 && await _context.DocumentHeaders
                        .IgnoreQueryFilters()
                        .AsNoTracking()
                        .AnyAsync(h => h.Id != doc.Id &&
                                       h.BranchId == doc.BranchId &&
                                       h.Status == DocumentStatus.Posted &&
                                       h.DocumentDate >= doc.DocumentDate.Date &&
                                       h.Lines.Any(l => receiptItemIds.Contains(l.ItemId)));

                    if (hasSameDayOrLaterDocs)
                    {
                        await _costingService.RecalculateCostsAfterPurchaseModificationAsync(doc.Id, userId);
                    }
                }

                if (transaction != null)
                    await transaction.CommitAsync();

                await _audit.LogAsync(new AuditLogEntry
                {
                    Action = AuditAction.Post,
                    ScreenCode = tt.Module == TransactionModule.Sales ? "DOC_SAL" : "DOC_PUR",
                    ScreenName = tt.LocalizedName,
                    ModuleName = tt.Module == TransactionModule.Sales ? "المبيعات" : "المشتريات",
                    EntityName = "DocumentHeader",
                    EntityId = doc.Id.ToString(),
                    Description = $"ترحيل مستند ({tt.LocalizedName}) رقم {doc.DocumentNumber}"
                });

                return (true, "تم ترحيل المستند بنجاح.", jeId);
            }
            catch (Exception ex)
            {
                if (transaction != null) await transaction.RollbackAsync();
                string msg = ex.InnerException?.Message ?? ex.Message;
                return (false, $"فشل تحديث حالة ترحيل المستند: {msg}", null);
            }
            });
            }
            finally
            {
                postDocLock.Release();
            }
        }

        public async Task<(bool Success, string Message)> UnpostDocumentAsync(int documentId, string userId)
        {
            var doc = await _context.DocumentHeaders
                .Include(h => h.TransactionType)
                .Include(h => h.Lines)
                .FirstOrDefaultAsync(h => h.Id == documentId);

            if (doc == null) return (false, "المستند غير موجود.");
            if (doc.Status != DocumentStatus.Posted) return (false, "المستند غير مرحل.");

            var (isPeriodAllowed, periodError) = await _fiscalPeriodService.ValidateDatePeriodAsync(doc.DocumentDate);
            if (!isPeriodAllowed) return (false, periodError!);

            bool canUnpost = await _ttService.HasPermissionAsync(userId, doc.TransactionTypeId, "unpost");
            if (!canUnpost) return (false, "غير مصرح لك بإلغاء ترحيل هذا المستند.");

            var tt = doc.TransactionType!;

            // Serial validation: Cannot unpost a receiving document if any received serial is sold or used
            if (tt.InventoryEffect == InventoryEffect.ReceiveStock)
            {
                var receivedSerials = await _context.ItemSerialNumbers
                    .IgnoreQueryFilters()
                    .Where(s => s.SourceDocId == doc.Id && s.SourceDocType == tt.Code)
                    .ToListAsync();

                var soldOrUsed = receivedSerials
                    .Where(s => s.Status != ItemSerialStatus.Available || s.OutDocId.HasValue)
                    .Select(s => s.SerialNumber)
                    .ToList();

                if (soldOrUsed.Any())
                {
                    return (false, $"لا يمكن إلغاء ترحيل مستند التوريد ({doc.DocumentNumber}) لوجود سيريالات تم بيعها أو صرفها في حركات لاحقة: {string.Join(", ", soldOrUsed)}. يجب إلغاء حركات البيع أو الصرف المرتبطة بها أولاً.");
                }

                // Inventory Quantity Reduction validation: Cannot unpost if quantities were already consumed
                if (tt.Module == TransactionModule.Purchase)
                {
                    foreach (var line in doc.Lines)
                    {
                        int whId = line.WarehouseId ?? doc.WarehouseId ?? tt.DefaultWarehouseId ?? 0;
                        var (canModify, qtyError) = await _costingService.ValidatePurchaseQuantityReductionAsync(doc.Id, line.ItemId, whId, 0m);
                        if (!canModify)
                        {
                            return (false, qtyError ?? $"لا يمكن إلغاء ترحيل مستند التوريد ({doc.DocumentNumber}) لاستهلاك جزء من كمياته في حركات بيع أو صرف لاحقة.");
                        }
                    }
                }
            }

            // Revert Serials
            if (IsSalesReturnType(tt))
            {
                await _serialService.RevertSalesReturnSerialsAsync(doc.Id, tt.Code);
            }
            else if (IsTransferType(tt))
            {
                await _serialService.RevertTransferredSerialsAsync(doc.Id, tt.Code);
                if (tt.AffectsInventory)
                    await _costingService.ReverseTransferCostAsync(doc.Id);
            }
            else if (tt.InventoryEffect == InventoryEffect.IssueStock)
            {
                await _serialService.RevertIssuedSerialsAsync(doc.Id, tt.Code);
            }
            else if (tt.InventoryEffect == InventoryEffect.ReceiveStock)
            {
                await _serialService.RevertReceivedSerialsAsync(doc.Id, tt.Code);
            }

            // Remove linked Journal Entry if exists
            if (doc.JournalEntryHeaderId.HasValue)
            {
                int oldJeId = doc.JournalEntryHeaderId.Value;
                doc.JournalEntryHeaderId = null;
                await DetachCostAdjustmentJournalEntryAsync(oldJeId);
                await _context.SaveChangesAsync();

                var je = await _context.JournalEntryHeaders
                    .IgnoreQueryFilters()
                    .Include(j => j.Lines)
                    .FirstOrDefaultAsync(j => j.Id == oldJeId);
                if (je != null)
                {
                    _context.JournalEntryLines.RemoveRange(je.Lines);
                    _context.JournalEntryHeaders.Remove(je);
                }
            }

            doc.Status = DocumentStatus.Draft;
            doc.UpdatedAt = DateTime.UtcNow;

            await _context.SaveChangesAsync();

            // Recompute inventory costs after unposting any inventory-affecting document
            if (tt.AffectsInventory && (tt.InventoryEffect == InventoryEffect.ReceiveStock || tt.InventoryEffect == InventoryEffect.IssueStock))
            {
                await _costingService.RecalculateCostsAfterPurchaseModificationAsync(doc.Id, userId);
            }

            await _audit.LogAsync(new AuditLogEntry
            {
                Action = AuditAction.Unpost,
                ScreenCode = tt.Module == TransactionModule.Sales ? "DOC_SAL" : "DOC_PUR",
                ScreenName = tt.LocalizedName,
                ModuleName = tt.Module == TransactionModule.Sales ? "المبيعات" : "المشتريات",
                EntityName = "DocumentHeader",
                EntityId = doc.Id.ToString(),
                Description = $"إلغاء ترحيل مستند ({tt.LocalizedName}) رقم {doc.DocumentNumber}"
            });

            return (true, "تم إلغاء ترحيل المستند بنجاح وإعادته لمسودة.");
        }

        public async Task<DocumentHeaderDto?> GetDocumentByIdAsync(int documentId)
        {
            var h = await _context.DocumentHeaders
                .AsNoTracking()
                .AsSplitQuery()
                .Include(h => h.TransactionType)
                .Include(h => h.Branch)
                .Include(h => h.Warehouse)
                .Include(h => h.Currency)
                .Include(h => h.CashBankAccount)
                .Include(h => h.JournalEntryHeader)
                .Include(h => h.Salesman)
                .Include(h => h.Driver)
                .Include(h => h.Vehicle)
                .Include(h => h.CommissionAccount)
                .Include(h => h.Lines).ThenInclude(l => l.Item)
                .Include(h => h.Lines).ThenInclude(l => l.Unit)
                .Include(h => h.Lines).ThenInclude(l => l.Warehouse)
                .Include(h => h.Lines).ThenInclude(l => l.CostCenter)
                .Include(h => h.Lines).ThenInclude(l => l.Serials)
                .Include(h => h.Adjustments).ThenInclude(a => a.DocumentAdjustment)
                .Include(h => h.Adjustments).ThenInclude(a => a.Currency)
                .Include(h => h.Adjustments).ThenInclude(a => a.GLAccount)
                .FirstOrDefaultAsync(h => h.Id == documentId);

            if (h == null) return null;

            string partyName = "";
            string partyCode = "";
            if (h.PartyType == DocumentPartyType.Customer && h.PartyId.HasValue)
            {
                var cust = await _context.Customers.FindAsync(h.PartyId.Value);
                partyName = cust?.LocalizedName ?? "";
                partyCode = cust?.Code ?? "";
            }
            else if (h.PartyType == DocumentPartyType.Vendor && h.PartyId.HasValue)
            {
                var vend = await _context.Vendors.FindAsync(h.PartyId.Value);
                partyName = vend?.LocalizedName ?? "";
                partyCode = vend?.Code ?? "";
            }

            var lockedSerialsSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (h.TransactionType != null && h.TransactionType.InventoryEffect == InventoryEffect.ReceiveStock)
            {
                var lockedList = await _context.ItemSerialNumbers
                    .IgnoreQueryFilters()
                    .Where(s => s.SourceDocId == h.Id && s.SourceDocType == h.TransactionType.Code && (s.Status != ItemSerialStatus.Available || s.OutDocId.HasValue))
                    .Select(s => s.SerialNumber)
                    .ToListAsync();
                lockedSerialsSet = new HashSet<string>(lockedList, StringComparer.OrdinalIgnoreCase);
            }

            var dto = new DocumentHeaderDto
            {
                Id = h.Id,
                RowVersion = h.RowVersion,
                BranchId = h.BranchId,
                BranchName = h.Branch?.LocalizedName,
                FiscalYearId = h.FiscalYearId,
                TransactionTypeId = h.TransactionTypeId,
                TransactionTypeCode = h.TransactionType?.Code ?? "",
                TransactionTypeName = h.TransactionType?.LocalizedName ?? "",
                Module = h.TransactionType?.Module ?? TransactionModule.Sales,
                BaseNature = h.TransactionType?.BaseNature ?? DocumentBaseNature.Invoice,
                DocumentNumber = h.DocumentNumber,
                DocumentDate = h.DocumentDate,
                DueDate = h.DueDate,
                PartyType = h.PartyType,
                PartyId = h.PartyId,
                PartyCode = partyCode,
                PartyName = partyName,
                PaymentMethod = h.PaymentMethod,
                CashBankAccountId = h.CashBankAccountId,
                CashBankAccountName = h.CashBankAccount?.LocalizedName,
                WarehouseId = h.WarehouseId,
                WarehouseName = h.Warehouse?.LocalizedName,
                CurrencyId = h.CurrencyId,
                CurrencyCode = h.Currency?.Code,
                ExchangeRate = h.ExchangeRate,
                TotalAmountBeforeTax = h.TotalAmountBeforeTax,
                DiscountAmount = h.DiscountAmount,
                TotalAdditions = h.TotalAdditions,
                TaxAmount = h.TaxAmount,
                TotalAmountNet = h.TotalAmountNet,
                Status = h.Status,
                ConversionStatus = h.ConversionStatus,
                InventoryEffect = h.InventoryEffect,
                AccountingEffect = h.AccountingEffect,
                JournalEntryHeaderId = h.JournalEntryHeaderId,
                JournalEntryNumber = h.JournalEntryHeader?.EntryNumber,
                ReferenceNumber = h.ReferenceNumber,
                Notes = h.Notes,
                SalesmanId = h.SalesmanId,
                SalesmanCode = h.Salesman?.Code,
                SalesmanName = h.Salesman?.LocalizedName,
                DriverId = h.DriverId,
                DriverCode = h.Driver?.Code,
                DriverName = h.Driver?.LocalizedName,
                VehicleId = h.VehicleId,
                VehicleCode = h.Vehicle?.Code,
                VehicleName = h.Vehicle?.LocalizedName,
                VehiclePlateNumber = h.Vehicle?.PlateNumber,
                AccountantNotes = h.AccountantNotes,
                CommissionAccountId = h.CommissionAccountId,
                CommissionAccountCode = h.CommissionAccount?.Code,
                CommissionAccountName = h.CommissionAccount?.LocalizedName,
                CommissionAmount = h.CommissionAmount,
                Lines = h.Lines.OrderBy(l => l.LineNumber).Select(l => new DocumentLineDto
                {
                    Id = l.Id,
                    DocumentHeaderId = l.DocumentHeaderId,
                    LineNumber = l.LineNumber,
                    ItemId = l.ItemId,
                    ItemCode = l.Item?.Code ?? "",
                    ItemName = l.Item?.LocalizedName ?? "",
                    TrackingType = l.Item?.TrackingType ?? ItemTrackingType.None,
                    UnitId = l.UnitId,
                    UnitName = l.Unit?.LocalizedName ?? "",
                    ConversionRate = l.ConversionRate,
                    Quantity = l.Quantity,
                    ConvertedQuantity = l.ConvertedQuantity,
                    RemainingQuantity = l.RemainingQuantity,
                    UnitPrice = l.UnitPrice,
                    DiscountAmount = l.DiscountAmount,
                    TaxRate = l.TaxRate,
                    TaxAmount = l.TaxAmount,
                    LineTotal = l.LineTotal,
                    WarehouseId = l.WarehouseId,
                    WarehouseName = l.Warehouse?.LocalizedName,
                    CostCenterId = l.CostCenterId,
                    CostCenterName = l.CostCenter?.LocalizedName,
                    Notes = l.Notes,
                    SerialNumbers = l.Serials.Select(s => s.SerialNumber).ToList(),
                    LockedSerialNumbers = l.Serials
                        .Where(s => lockedSerialsSet.Contains(s.SerialNumber))
                        .Select(s => s.SerialNumber)
                        .ToList()
                }).ToList(),
                Adjustments = h.Adjustments.OrderBy(a => a.LineNumber).Select(a => new DocumentAdjustmentLineDto
                {
                    Id = a.Id,
                    DocumentHeaderId = a.DocumentHeaderId,
                    DocumentAdjustmentId = a.DocumentAdjustmentId,
                    AdjustmentCode = a.DocumentAdjustment?.Code ?? "",
                    AdjustmentName = a.DocumentAdjustment?.LocalizedName ?? "",
                    LineNumber = a.LineNumber,
                    AdjustmentType = a.AdjustmentType,
                    CalculationMethod = a.CalculationMethod,
                    Percentage = a.Percentage,
                    Amount = a.Amount,
                    AmountLocal = a.AmountLocal,
                    CurrencyId = a.CurrencyId,
                    CurrencyCode = a.Currency?.Code,
                    ExchangeRate = a.ExchangeRate,
                    GLAccountId = a.GLAccountId,
                    GLAccountCode = a.GLAccount?.Code,
                    GLAccountName = a.GLAccount?.LocalizedName,
                    AffectsPartyBalance = a.AffectsPartyBalance,
                    Notes = a.Notes
                }).ToList()
            };

            if (h.JournalEntryHeaderId.HasValue)
            {
                var je = await _context.JournalEntryHeaders
                    .AsNoTracking()
                    .Include(j => j.Lines).ThenInclude(jl => jl.Account)
                    .Include(j => j.Lines).ThenInclude(jl => jl.Currency)
                    .Include(j => j.Lines).ThenInclude(jl => jl.CostCenter)
                    .FirstOrDefaultAsync(j => j.Id == h.JournalEntryHeaderId.Value);

                if (je != null)
                {
                    dto.JournalEntryLines = je.Lines.OrderBy(l => l.LineNumber).Select(l => new DocumentJournalEntryLineDto
                    {
                        LineNumber = l.LineNumber,
                        AccountCode = l.Account?.Code ?? "",
                        AccountName = l.Account?.LocalizedName ?? "",
                        DebitLocal = l.DebitLocal,
                        CreditLocal = l.CreditLocal,
                        DebitForeign = l.DebitForeign,
                        CreditForeign = l.CreditForeign,
                        CurrencyCode = l.Currency?.Code ?? "",
                        CostCenterName = l.CostCenter?.LocalizedName,
                        Description = l.Description
                    }).ToList();
                }
            }

            return dto;
        }

        public async Task<List<DocumentHeaderDto>> GetDocumentsListAsync(
            int branchId, TransactionModule? module = null, int? transactionTypeId = null, DocumentStatus? status = null)
        {
            var query = _context.DocumentHeaders
                .AsNoTracking()
                .Include(h => h.TransactionType)
                .Include(h => h.Branch)
                .Include(h => h.Currency)
                .Include(h => h.JournalEntryHeader)
                .Where(h => h.BranchId == branchId);

            if (module.HasValue)
                query = query.Where(h => h.TransactionType != null && h.TransactionType.Module == module.Value);

            if (transactionTypeId.HasValue)
                query = query.Where(h => h.TransactionTypeId == transactionTypeId.Value);

            if (status.HasValue)
                query = query.Where(h => h.Status == status.Value);

            var list = await query.OrderByDescending(h => h.DocumentDate).ThenByDescending(h => h.Id).ToListAsync();

            var customerIds = list
                .Where(h => h.PartyType == DocumentPartyType.Customer && h.PartyId.HasValue)
                .Select(h => h.PartyId!.Value)
                .Distinct()
                .ToList();
            var vendorIds = list
                .Where(h => h.PartyType == DocumentPartyType.Vendor && h.PartyId.HasValue)
                .Select(h => h.PartyId!.Value)
                .Distinct()
                .ToList();

            var customersMap = customerIds.Any()
                ? await _context.Customers.IgnoreQueryFilters().AsNoTracking()
                    .Where(c => customerIds.Contains(c.Id))
                    .ToDictionaryAsync(c => c.Id, c => c.LocalizedName)
                : new Dictionary<int, string>();

            var vendorsMap = vendorIds.Any()
                ? await _context.Vendors.IgnoreQueryFilters().AsNoTracking()
                    .Where(v => vendorIds.Contains(v.Id))
                    .ToDictionaryAsync(v => v.Id, v => v.LocalizedName)
                : new Dictionary<int, string>();

            return list.Select(h =>
            {
                string? partyName = null;
                if (h.PartyId.HasValue)
                {
                    if (h.PartyType == DocumentPartyType.Customer && customersMap.TryGetValue(h.PartyId.Value, out var cn))
                        partyName = cn;
                    else if (h.PartyType == DocumentPartyType.Vendor && vendorsMap.TryGetValue(h.PartyId.Value, out var vn))
                        partyName = vn;
                }

                return new DocumentHeaderDto
                {
                    Id = h.Id,
                    BranchId = h.BranchId,
                    BranchName = h.Branch?.LocalizedName,
                    FiscalYearId = h.FiscalYearId,
                    TransactionTypeId = h.TransactionTypeId,
                    TransactionTypeCode = h.TransactionType?.Code ?? "",
                    TransactionTypeName = h.TransactionType?.LocalizedName ?? "",
                    Module = h.TransactionType?.Module ?? TransactionModule.Sales,
                    BaseNature = h.TransactionType?.BaseNature ?? DocumentBaseNature.Invoice,
                    DocumentNumber = h.DocumentNumber,
                    DocumentDate = h.DocumentDate,
                    DueDate = h.DueDate,
                    PartyType = h.PartyType,
                    PartyId = h.PartyId,
                    PartyName = partyName,
                    CurrencyId = h.CurrencyId,
                    CurrencyCode = h.Currency?.Code,
                    PaymentMethod = h.PaymentMethod,
                    TotalAmountNet = h.TotalAmountNet,
                    Status = h.Status,
                    ConversionStatus = h.ConversionStatus,
                    InventoryEffect = h.InventoryEffect,
                    AccountingEffect = h.AccountingEffect,
                    JournalEntryHeaderId = h.JournalEntryHeaderId,
                    JournalEntryNumber = h.JournalEntryHeader?.EntryNumber,
                    ReferenceNumber = h.ReferenceNumber
                };
            }).ToList();
        }

        public async Task<string> GenerateNextDocumentNumberAsync(int transactionTypeId, int branchId, int fiscalYearId)
        {
            var tt = await _context.TransactionTypes.AsNoTracking().FirstOrDefaultAsync(t => t.Id == transactionTypeId);
            string prefix = tt?.CodeSequencePrefix ?? "DOC-";

            var fy = await _context.FiscalYears.AsNoTracking().FirstOrDefaultAsync(f => f.Id == fiscalYearId);
            string year = fy?.Year ?? DateTime.Today.Year.ToString();

            string fullPrefix = $"{prefix}{branchId}-{year}-";

            var existingNumbers = await _context.DocumentHeaders
                .IgnoreQueryFilters()
                .AsNoTracking()
                .Where(h => h.BranchId == branchId && h.FiscalYearId == fiscalYearId && h.DocumentNumber.StartsWith(fullPrefix))
                .OrderByDescending(h => h.Id)
                .Select(h => h.DocumentNumber)
                .Take(200)
                .ToListAsync();

            long maxNumber = 0;
            foreach (var num in existingNumbers)
            {
                if (num.Length > fullPrefix.Length)
                {
                    var suffix = num.Substring(fullPrefix.Length);
                    if (long.TryParse(suffix, out long n) && n > maxNumber)
                    {
                        maxNumber = n;
                    }
                }
            }

            var seqCode = await _codeSeqService.GetNextFormattedNumberAsync(
                sequenceKey: $"DOC_{transactionTypeId}_{fiscalYearId}",
                branchId: branchId,
                prefix: fullPrefix,
                paddingLength: 5,
                seedFloor: maxNumber,
                existsCheck: code => _context.DocumentHeaders
                    .IgnoreQueryFilters()
                    .AsNoTracking()
                    .AnyAsync(h => h.BranchId == branchId && h.DocumentNumber == code));
            if (!string.IsNullOrWhiteSpace(seqCode))
                return seqCode;

            long candidate = maxNumber + 1;
            string candidateCode = $"{fullPrefix}{candidate:D5}";
            while (await _context.DocumentHeaders.IgnoreQueryFilters().AsNoTracking().AnyAsync(h => h.BranchId == branchId && h.DocumentNumber == candidateCode))
            {
                candidate++;
                candidateCode = $"{fullPrefix}{candidate:D5}";
            }
            return candidateCode;
        }

        private async Task<(bool Success, string Message, int? JournalEntryId)> GenerateJournalEntryAsync(
            DocumentHeader doc, TransactionType tt, string userId, IEnumerable<int>? sourceDocumentIds = null)
        {
            var jvLock = GetBranchJournalLock(doc.BranchId);
            await jvLock.WaitAsync();
            try
            {
                var fy = await _context.FiscalYears.AsNoTracking().FirstOrDefaultAsync(f => f.Id == doc.FiscalYearId);
                string fyYear = fy?.Year ?? DateTime.Today.Year.ToString();
                string jvPrefix = $"JV-{doc.BranchId}-{fyYear}-";

                var existingJVNumbers = await _context.JournalEntryHeaders
                    .IgnoreQueryFilters()
                    .AsNoTracking()
                    .Where(h => h.BranchId == doc.BranchId && h.FiscalYearId == doc.FiscalYearId && h.EntryNumber.StartsWith(jvPrefix))
                    .OrderByDescending(h => h.Id)
                    .Select(h => h.EntryNumber)
                    .Take(200)
                    .ToListAsync();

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

                string entryNumber = await _codeSeqService.GetNextFormattedNumberAsync(
                    sequenceKey: $"JV_{doc.FiscalYearId}",
                    branchId: doc.BranchId,
                    prefix: jvPrefix,
                    paddingLength: 5,
                    seedFloor: maxJV,
                    existsCheck: code => _context.JournalEntryHeaders
                        .IgnoreQueryFilters()
                        .AsNoTracking()
                        .AnyAsync(h => h.BranchId == doc.BranchId && h.EntryNumber == code));
                if (string.IsNullOrWhiteSpace(entryNumber))
                {
                    long candidateJV = maxJV + 1;
                    entryNumber = $"{jvPrefix}{candidateJV:D5}";
                    while (await _context.JournalEntryHeaders.IgnoreQueryFilters().AsNoTracking().AnyAsync(h => h.BranchId == doc.BranchId && h.EntryNumber == entryNumber))
                    {
                        candidateJV++;
                        entryNumber = $"{jvPrefix}{candidateJV:D5}";
                    }
                }

            SourceDocumentType sourceDoc = tt.Module switch
            {
                TransactionModule.Sales => SourceDocumentType.SalesInvoice,
                TransactionModule.Purchase => SourceDocumentType.PurchaseInvoice,
                _ => SourceDocumentType.ManualJV
            };

            decimal rate = doc.ExchangeRate <= 0 ? 1m : doc.ExchangeRate;
            decimal beforeTaxLocal = Math.Round(doc.TotalAmountBeforeTax * rate, 4);
            decimal taxLocal = Math.Round(doc.TaxAmount * rate, 4);

            // Separate adjustments (only adjustments with AffectsPartyBalance == true enter subledger & invoice net total)
            var allAdjustments = doc.Adjustments?.ToList() ?? new List<DocumentAdjustmentLine>();
            var discountAdjustments = allAdjustments.Where(a => a.AdjustmentType == AdjustmentType.Discount && a.AffectsPartyBalance).ToList();
            var additionAdjustments = allAdjustments.Where(a => a.AdjustmentType == AdjustmentType.Addition && a.AffectsPartyBalance).ToList();
            decimal nonPartyHeaderDiscountsForeign = allAdjustments.Where(a => a.AdjustmentType == AdjustmentType.Discount && !a.AffectsPartyBalance).Sum(a => a.Amount);
            decimal partyTotalDiscountForeign = Math.Max(0m, doc.DiscountAmount - nonPartyHeaderDiscountsForeign);
            decimal discountLocal = Math.Round(partyTotalDiscountForeign * rate, 4);

            decimal headerDiscountsLocal = discountAdjustments.Sum(a => Math.Round(a.Amount * rate, 4));
            decimal itemLinesDiscountLocal = Math.Max(0, discountLocal - headerDiscountsLocal);
            decimal headerAdditionsLocal = additionAdjustments.Sum(a => Math.Round(a.Amount * rate, 4));

            // Net balancing: TotalAmountNet = BeforeTax - PartyDiscount + PartyAdditions + Tax
            // TotalBalancedLocal represents the gross debit/credit sum:
            decimal totalBalancedLocal = beforeTaxLocal + headerAdditionsLocal + (doc.TaxAmount > 0 ? taxLocal : 0m);
            decimal netLocal = totalBalancedLocal - discountLocal;

            var je = new JournalEntryHeader
            {
                BranchId = doc.BranchId,
                FiscalYearId = doc.FiscalYearId,
                EntryNumber = entryNumber,
                EntryDate = doc.DocumentDate,
                SourceDocumentType = sourceDoc,
                SourceDocumentId = doc.Id,
                Status = JournalEntryStatus.Posted,
                PostedAt = DateTime.UtcNow,
                PostedByUserId = userId,
                Description = $"{tt.LocalizedName} رقم {doc.DocumentNumber}",
                ReferenceNumber = doc.DocumentNumber,
                TotalDebitLocal = totalBalancedLocal,
                TotalCreditLocal = totalBalancedLocal,
                CreatedAt = DateTime.UtcNow
            };

            int lineNum = 1;

            bool isInventoryVoucherOnly = tt.AccountingEffect == AccountingEffect.COGSAndInventoryOnly
                                       || tt.BaseNature == DocumentBaseNature.ReceiptVoucher
                                       || tt.BaseNature == DocumentBaseNature.IssueVoucher;

            if (isInventoryVoucherOnly)
            {
                decimal partyAdditionsForeign = allAdjustments.Any()
                    ? additionAdjustments.Sum(a => a.Amount)
                    : doc.TotalAdditions;
                decimal voucherForeignAmount = Math.Max(0m, doc.TotalAmountBeforeTax - partyTotalDiscountForeign + partyAdditionsForeign);
                decimal voucherLocalAmount = Math.Round(voucherForeignAmount * rate, 4);

                if (tt.InventoryEffect == InventoryEffect.IssueStock && doc.Lines != null && doc.Lines.Any())
                {
                    var costLines = doc.Lines.Where(l => (l.Item == null || !l.Item.IsService) && l.TotalCost > 0).ToList();
                    decimal totalIssueCostLocal = costLines.Sum(l => l.TotalCost);
                    if (totalIssueCostLocal > 0)
                    {
                        voucherLocalAmount = Math.Round(totalIssueCostLocal, 4);
                        voucherForeignAmount = rate > 0 ? Math.Round(voucherLocalAmount / rate, 4) : voucherLocalAmount;
                    }
                }

                if (voucherLocalAmount <= 0)
                {
                    return (false, "قيمة المستند المخزني صفر ولا يمكن إنشاء قيد محاسبي له.", null);
                }

                int debitAccId = tt.DefaultDebitAccountId ?? 0;
                int creditAccId = tt.DefaultCreditAccountId ?? 0;

                if (tt.InventoryEffect == InventoryEffect.ReceiveStock)
                {
                    if (debitAccId <= 0)
                    {
                        int whId = doc.WarehouseId ?? tt.DefaultWarehouseId ?? doc.Lines?.FirstOrDefault()?.WarehouseId ?? 0;
                        var wh = whId > 0 ? await _context.Warehouses.FindAsync(whId) : null;
                        debitAccId = wh?.InventoryAccountId ?? tt.DefaultInventoryAccountId ?? 0;
                    }
                }
                else if (tt.InventoryEffect == InventoryEffect.IssueStock)
                {
                    if (debitAccId <= 0)
                    {
                        debitAccId = tt.DefaultCogsAccountId ?? 0;
                    }
                    if (creditAccId <= 0)
                    {
                        int whId = doc.WarehouseId ?? tt.DefaultWarehouseId ?? doc.Lines?.FirstOrDefault()?.WarehouseId ?? 0;
                        var wh = whId > 0 ? await _context.Warehouses.FindAsync(whId) : null;
                        creditAccId = wh?.InventoryAccountId ?? tt.DefaultInventoryAccountId ?? 0;
                    }
                }

                if (debitAccId <= 0 || creditAccId <= 0)
                {
                    return (false, $"لا يمكن ترحيل المستند: يرجى تحديد الحساب المدين والحساب الدائن الافتراضي في إعدادات نوع الحركة '{tt.LocalizedName}'.", null);
                }

                je.Lines.Add(new JournalEntryLine
                {
                    LineNumber = lineNum++,
                    AccountId = debitAccId,
                    DebitLocal = voucherLocalAmount,
                    CreditLocal = 0m,
                    DebitForeign = voucherForeignAmount,
                    CreditForeign = 0m,
                    CurrencyId = doc.CurrencyId,
                    ExchangeRate = doc.ExchangeRate,
                    Description = $"{tt.LocalizedName} - {doc.DocumentNumber}",
                    CreatedAt = DateTime.UtcNow
                });

                je.Lines.Add(new JournalEntryLine
                {
                    LineNumber = lineNum++,
                    AccountId = creditAccId,
                    DebitLocal = 0m,
                    CreditLocal = voucherLocalAmount,
                    DebitForeign = 0m,
                    CreditForeign = voucherForeignAmount,
                    CurrencyId = doc.CurrencyId,
                    ExchangeRate = doc.ExchangeRate,
                    Description = $"{tt.LocalizedName} - {doc.DocumentNumber}",
                    CreatedAt = DateTime.UtcNow
                });
            }
            else if (tt.Module == TransactionModule.Sales)
            {
                // Account Resolution for Sales
                bool isCashWithCustomer = (doc.PaymentMethod == VoucherPaymentMethod.Cash && doc.PartyType == DocumentPartyType.Customer && doc.PartyId.HasValue);
                int customerAccId = 0;
                int cashAccId = 0;
                int partyAccId = 0;

                if (isCashWithCustomer)
                {
                    var cust = await _context.Customers
                        .Include(c => c.CustomerCategory)
                        .FirstOrDefaultAsync(c => c.Id == doc.PartyId!.Value);
                    customerAccId = cust?.FinancialAccountId ?? cust?.CustomerCategory?.ControlAccountId ?? tt.DefaultDebitAccountId ?? 0;
                    if (customerAccId <= 0)
                    {
                        return (false, "لا يمكن ترحيل المستند: لم يتم تحديد الحساب المالي للعميل أو الفئة أو الحساب المدين الافتراضي لنوع الحركة.", null);
                    }

                    if (doc.CashBankAccountId.HasValue && doc.CashBankAccountId.Value > 0)
                    {
                        cashAccId = doc.CashBankAccountId.Value;
                    }
                    else
                    {
                        cashAccId = tt.DefaultDebitAccountId ?? 0;
                    }
                    if (cashAccId <= 0)
                    {
                        return (false, "لا يمكن ترحيل المستند النقدي: لم يتم تحديد حساب الخزينة / البنك للمستند أو الحساب المدين الافتراضي لنوع الحركة.", null);
                    }
                }
                else
                {
                    if (doc.PaymentMethod == VoucherPaymentMethod.Cash && doc.CashBankAccountId.HasValue)
                    {
                        partyAccId = doc.CashBankAccountId.Value;
                    }
                    else if (doc.PartyType == DocumentPartyType.Customer && doc.PartyId.HasValue)
                    {
                        var cust = await _context.Customers
                            .Include(c => c.CustomerCategory)
                            .FirstOrDefaultAsync(c => c.Id == doc.PartyId.Value);
                        partyAccId = cust?.FinancialAccountId ?? cust?.CustomerCategory?.ControlAccountId ?? 0;
                    }
                    if (partyAccId <= 0) partyAccId = tt.DefaultDebitAccountId ?? 0;
                    if (partyAccId <= 0)
                    {
                        return (false, "لا يمكن ترحيل المستند: لم يتم تحديد الحساب المالي للعميل أو الخزينة أو الحساب المدين الافتراضي لنوع الحركة.", null);
                    }
                }

                int revenueAccId = tt.DefaultCreditAccountId ?? 0;
                if (revenueAccId <= 0)
                {
                    return (false, $"لا يمكن ترحيل المستند: لم يتم تحديد حساب الإيرادات (الحساب الدائن الافتراضي) في إعدادات نوع الحركة '{tt.LocalizedName}'.", null);
                }

                int taxAccId = tt.DefaultTaxAccountId ?? 0;
                if (doc.TaxAmount > 0 && taxAccId <= 0)
                {
                    var vatAcc = await _context.GLAccounts.FirstOrDefaultAsync(a => a.Code == "210201" && a.IsActive && !a.IsGroup);
                    taxAccId = vatAcc?.Id ?? 0;
                    if (taxAccId <= 0)
                    {
                        return (false, $"لا يمكن ترحيل المستند لوجود ضريبة بدون تحديد حساب الضريبة في إعدادات نوع الحركة '{tt.LocalizedName}'.", null);
                    }
                }

                int discountAccId = tt.DefaultDiscountAccountId ?? 0;
                if (itemLinesDiscountLocal > 0 && discountAccId <= 0)
                {
                    var discAcc = await _context.GLAccounts.FirstOrDefaultAsync(a => a.Code == "410202" && a.IsActive && !a.IsGroup)
                               ?? await _context.GLAccounts.FirstOrDefaultAsync(a => a.Code == "410201" && a.IsActive && !a.IsGroup);
                    discountAccId = discAcc?.Id ?? 0;
                    if (discountAccId <= 0)
                    {
                        return (false, $"لا يمكن ترحيل المستند لوجود خصم أصناف بدون تحديد حساب الخصم في إعدادات نوع الحركة '{tt.LocalizedName}'.", null);
                    }
                }

                bool isReturn = tt.BaseNature == DocumentBaseNature.Return;

                if (!isReturn)
                {
                    // Sales Invoice:
                    if (isCashWithCustomer)
                    {
                        // 1. حـ/ العميل (الصافي المستحق على العميل) [مدين]
                        je.Lines.Add(new JournalEntryLine
                        {
                            LineNumber = lineNum++,
                            AccountId = customerAccId,
                            SubLedgerType = SubLedgerType.Customer,
                            SubLedgerId = doc.PartyId,
                            DebitLocal = netLocal,
                            CreditLocal = 0m,
                            DebitForeign = doc.TotalAmountNet,
                            CreditForeign = 0m,
                            CurrencyId = doc.CurrencyId,
                            ExchangeRate = doc.ExchangeRate,
                            Description = $"{tt.LocalizedName} - {doc.DocumentNumber} (الصافي المستحق على العميل)",
                            CreatedAt = DateTime.UtcNow
                        });

                        // 2. حـ/ الصندوق أو الخزينة [مدين]
                        je.Lines.Add(new JournalEntryLine
                        {
                            LineNumber = lineNum++,
                            AccountId = cashAccId,
                            SubLedgerType = SubLedgerType.None,
                            SubLedgerId = null,
                            DebitLocal = netLocal,
                            CreditLocal = 0m,
                            DebitForeign = doc.TotalAmountNet,
                            CreditForeign = 0m,
                            CurrencyId = doc.CurrencyId,
                            ExchangeRate = doc.ExchangeRate,
                            Description = $"{tt.LocalizedName} - {doc.DocumentNumber} (تحصيل نقدي بالخزينة)",
                            CreatedAt = DateTime.UtcNow
                        });

                        // 3. حـ/ العميل (سداد نقدي فوري للفاتورة) [دائن]
                        je.Lines.Add(new JournalEntryLine
                        {
                            LineNumber = lineNum++,
                            AccountId = customerAccId,
                            SubLedgerType = SubLedgerType.Customer,
                            SubLedgerId = doc.PartyId,
                            DebitLocal = 0m,
                            CreditLocal = netLocal,
                            DebitForeign = 0m,
                            CreditForeign = doc.TotalAmountNet,
                            CurrencyId = doc.CurrencyId,
                            ExchangeRate = doc.ExchangeRate,
                            Description = $"{tt.LocalizedName} - {doc.DocumentNumber} (سداد نقدي فوري للفاتورة)",
                            CreatedAt = DateTime.UtcNow
                        });
                    }
                    else
                    {
                        // 1. حـ/ الصندوق أو العميل (الصافي) [مدين]
                        je.Lines.Add(new JournalEntryLine
                        {
                            LineNumber = lineNum++,
                            AccountId = partyAccId,
                            SubLedgerType = (doc.PartyType == DocumentPartyType.Customer) ? SubLedgerType.Customer : SubLedgerType.None,
                            SubLedgerId = (doc.PartyType == DocumentPartyType.Customer) ? doc.PartyId : null,
                            DebitLocal = netLocal,
                            CreditLocal = 0m,
                            DebitForeign = doc.TotalAmountNet,
                            CreditForeign = 0m,
                            CurrencyId = doc.CurrencyId,
                            ExchangeRate = doc.ExchangeRate,
                            Description = $"{tt.LocalizedName} - {doc.DocumentNumber} (الصافي المقبوض / المستحق)",
                            CreatedAt = DateTime.UtcNow
                        });
                    }

                    // 2. سطور الخصومات الإضافية المخصصة لكل بند [مدين]
                    foreach (var da in discountAdjustments)
                    {
                        decimal daLocal = Math.Round(da.Amount * rate, 4);
                        if (daLocal <= 0) continue;
                        je.Lines.Add(new JournalEntryLine
                        {
                            LineNumber = lineNum++,
                            AccountId = da.GLAccountId,
                            DebitLocal = daLocal,
                            CreditLocal = 0m,
                            DebitForeign = da.Amount,
                            CreditForeign = 0m,
                            CurrencyId = doc.CurrencyId,
                            ExchangeRate = doc.ExchangeRate,
                            Description = $"{tt.LocalizedName} - {doc.DocumentNumber} ({da.DocumentAdjustment?.LocalizedName ?? "خصم إضافي"})",
                            CreatedAt = DateTime.UtcNow
                        });
                    }

                    // 3. خصم الأصناف (إن وُجد متبقي) [مدين]
                    if (itemLinesDiscountLocal > 0)
                    {
                        je.Lines.Add(new JournalEntryLine
                        {
                            LineNumber = lineNum++,
                            AccountId = discountAccId,
                            DebitLocal = itemLinesDiscountLocal,
                            CreditLocal = 0m,
                            DebitForeign = Math.Max(0m, partyTotalDiscountForeign - discountAdjustments.Sum(a => a.Amount)),
                            CreditForeign = 0m,
                            CurrencyId = doc.CurrencyId,
                            ExchangeRate = doc.ExchangeRate,
                            Description = $"{tt.LocalizedName} - {doc.DocumentNumber} (خصم تجاري للأصناف)",
                            CreatedAt = DateTime.UtcNow
                        });
                    }

                    // إلى مذكورين:
                    // 4. حـ/ إيرادات المبيعات [دائن]
                    je.Lines.Add(new JournalEntryLine
                    {
                        LineNumber = lineNum++,
                        AccountId = revenueAccId,
                        DebitLocal = 0m,
                        CreditLocal = beforeTaxLocal,
                        DebitForeign = 0m,
                        CreditForeign = doc.TotalAmountBeforeTax,
                        CurrencyId = doc.CurrencyId,
                        ExchangeRate = doc.ExchangeRate,
                        Description = $"{tt.LocalizedName} - {doc.DocumentNumber} (إيرادات المبيعات)",
                        CreatedAt = DateTime.UtcNow
                    });

                    // 5. سطور الإضافات والمصاريف المخصصة لكل بند [دائن]
                    foreach (var aa in additionAdjustments)
                    {
                        decimal aaLocal = Math.Round(aa.Amount * rate, 4);
                        if (aaLocal <= 0) continue;
                        je.Lines.Add(new JournalEntryLine
                        {
                            LineNumber = lineNum++,
                            AccountId = aa.GLAccountId,
                            DebitLocal = 0m,
                            CreditLocal = aaLocal,
                            DebitForeign = 0m,
                            CreditForeign = aa.Amount,
                            CurrencyId = doc.CurrencyId,
                            ExchangeRate = doc.ExchangeRate,
                            Description = $"{tt.LocalizedName} - {doc.DocumentNumber} ({aa.DocumentAdjustment?.LocalizedName ?? "إضافة / مصاريف"})",
                            CreatedAt = DateTime.UtcNow
                        });
                    }

                    // 6. حـ/ ضريبة القيمة المضافة [دائن]
                    if (doc.TaxAmount > 0)
                    {
                        je.Lines.Add(new JournalEntryLine
                        {
                            LineNumber = lineNum++,
                            AccountId = taxAccId,
                            DebitLocal = 0m,
                            CreditLocal = taxLocal,
                            DebitForeign = 0m,
                            CreditForeign = doc.TaxAmount,
                            CurrencyId = doc.CurrencyId,
                            ExchangeRate = doc.ExchangeRate,
                            Description = $"{tt.LocalizedName} - {doc.DocumentNumber} (ضريبة القيمة المضافة)",
                            CreatedAt = DateTime.UtcNow
                        });
                    }

                    // 7. Automatic COGS Journal Entry: Debit COGS, Credit Inventory (or Credit GDNI clearing account when converted from Delivery Note)
                    async Task<int> ResolveSalesCogsAccountIdAsync()
                    {
                        int accId = tt.DefaultCogsAccountId ?? 0;
                        if (accId <= 0)
                        {
                            var cogsAcc = await _context.GLAccounts.FirstOrDefaultAsync(a => a.Code == "510101" && a.IsActive && !a.IsGroup)
                                       ?? await _context.GLAccounts.FirstOrDefaultAsync(a => a.Code.StartsWith("51") && a.IsActive && !a.IsGroup);
                            accId = cogsAcc?.Id ?? 0;
                        }
                        return accId;
                    }

                    if (tt.AffectsInventory && doc.Lines != null && doc.Lines.Any())
                    {
                        var inventoryLines = doc.Lines
                            .Where(l => (l.Item == null || !l.Item.IsService) && l.TotalCost > 0)
                            .ToList();

                        decimal totalCogsLocal = inventoryLines.Sum(l => l.TotalCost);
                        if (totalCogsLocal > 0)
                        {
                            int cogsAccId = await ResolveSalesCogsAccountIdAsync();
                            if (cogsAccId <= 0)
                            {
                                return (false, $"لا يمكن ترحيل المستند: لم يتم تحديد حساب تكلفة البضاعة المباعة في نوع الحركة ({tt.LocalizedName}) ولا يوجد حساب برمز 510101 في شجرة الحسابات.", null);
                            }

                            // Debit: Cost of Goods Sold
                            je.Lines.Add(new JournalEntryLine
                            {
                                LineNumber = lineNum++,
                                AccountId = cogsAccId,
                                DebitLocal = totalCogsLocal,
                                CreditLocal = 0m,
                                DebitForeign = 0m,
                                CreditForeign = 0m,
                                CurrencyId = doc.CurrencyId,
                                ExchangeRate = doc.ExchangeRate,
                                Description = $"{tt.LocalizedName} - {doc.DocumentNumber} (تكلفة البضاعة المباعة COGS)",
                                CreatedAt = DateTime.UtcNow
                            });

                            // Credit: Inventory by Warehouse
                            var invGroups = inventoryLines.GroupBy(l => l.WarehouseId ?? doc.WarehouseId ?? tt.DefaultWarehouseId ?? 0);
                            foreach (var grp in invGroups)
                            {
                                int whId = grp.Key;
                                var wh = whId > 0 ? await _context.Warehouses.FindAsync(whId) : null;
                                int invAccId = wh?.InventoryAccountId ?? tt.DefaultInventoryAccountId ?? 0;
                                if (invAccId <= 0)
                                {
                                    var invAcc = await _context.GLAccounts.FirstOrDefaultAsync(a => a.Code == "110301" && a.IsActive && !a.IsGroup)
                                              ?? await _context.GLAccounts.FirstOrDefaultAsync(a => a.Code.StartsWith("1103") && a.IsActive && !a.IsGroup)
                                              ?? await _context.GLAccounts.FirstOrDefaultAsync(a => a.Code.StartsWith("11") && a.IsActive && !a.IsGroup);
                                    invAccId = invAcc?.Id ?? 0;
                                }

                                if (invAccId <= 0)
                                {
                                    return (false, $"لا يمكن ترحيل المستند: لم يتم تحديد حساب المخزون للمستودع ولا الحساب الافتراضي في نوع الحركة ({tt.LocalizedName}) ولا حساب برمز 110301 في شجرة الحسابات.", null);
                                }

                                decimal whCostLocal = grp.Sum(l => l.TotalCost);
                                je.Lines.Add(new JournalEntryLine
                                {
                                    LineNumber = lineNum++,
                                    AccountId = invAccId,
                                    DebitLocal = 0m,
                                    CreditLocal = whCostLocal,
                                    DebitForeign = 0m,
                                    CreditForeign = 0m,
                                    CurrencyId = doc.CurrencyId,
                                    ExchangeRate = doc.ExchangeRate,
                                    Description = $"{tt.LocalizedName} - {doc.DocumentNumber} (تخفيض المخزون بتكلفة البضاعة المباعة)",
                                    CreatedAt = DateTime.UtcNow
                                });
                            }
                        }
                    }
                    else if (!tt.AffectsInventory && tt.AccountingEffect == AccountingEffect.FullInvoiceAndCOGS && doc.Lines != null && doc.Lines.Any())
                    {
                        var targetLineIds = doc.Lines.Where(l => l.Id > 0).Select(l => l.Id).ToList();
                        if (targetLineIds.Any())
                        {
                            var sourceLinks = await _context.DocumentLineLinks
                                .AsNoTracking()
                                .Include(ll => ll.SourceDocumentLine!).ThenInclude(sl => sl.Item)
                                .Include(ll => ll.SourceDocumentLine!).ThenInclude(sl => sl.DocumentHeader!).ThenInclude(sh => sh.TransactionType)
                                .Where(ll => targetLineIds.Contains(ll.TargetDocumentLineId))
                                .ToListAsync();

                            var clearingByAccount = new Dictionary<int, decimal>();
                            if (sourceLinks.Any())
                            {
                                foreach (var link in sourceLinks)
                                {
                                    var srcLine = link.SourceDocumentLine;
                                    var srcTt = srcLine?.DocumentHeader?.TransactionType;
                                    if (srcLine == null || srcTt == null) continue;
                                    if (srcTt.Module != TransactionModule.Sales || srcTt.InventoryEffect != InventoryEffect.IssueStock || srcTt.AccountingEffect == AccountingEffect.None) continue;
                                    if (srcLine.Item != null && srcLine.Item.IsService) continue;
                                    if (srcLine.TotalCost <= 0m || srcLine.Quantity <= 0m || link.ConvertedQuantity <= 0m) continue;

                                    int clearingAccId = srcTt.DefaultDebitAccountId ?? srcTt.DefaultCogsAccountId ?? 0;
                                    if (clearingAccId <= 0) continue;

                                    decimal ratio = link.ConvertedQuantity >= srcLine.Quantity
                                        ? 1m
                                        : (link.ConvertedQuantity / srcLine.Quantity);
                                    decimal linkCostLocal = Math.Round(srcLine.TotalCost * ratio, 4);
                                    if (linkCostLocal <= 0m) continue;

                                    clearingByAccount[clearingAccId] = clearingByAccount.GetValueOrDefault(clearingAccId) + linkCostLocal;
                                }
                            }
                            else if (sourceDocumentIds != null && sourceDocumentIds.Any())
                            {
                                // During initial conversion, CreateDocumentAsync posts before DocumentLineLinks are persisted;
                                // match invoice lines against the passed sourceDocumentIds.
                                var srcIdList = sourceDocumentIds.Distinct().ToList();
                                var srcDocs = await _context.DocumentHeaders
                                    .AsNoTracking()
                                    .Include(h => h.TransactionType)
                                    .Include(h => h.Lines).ThenInclude(l => l.Item)
                                    .Where(h => srcIdList.Contains(h.Id))
                                    .ToListAsync();

                                var remainingSourceQty = new Dictionary<int, decimal>();
                                var eligibleSrcLines = new List<(DocumentLine Line, int ClearingAccId)>();
                                foreach (var srcDoc in srcDocs)
                                {
                                    var srcTt = srcDoc.TransactionType;
                                    if (srcTt == null || srcTt.Module != TransactionModule.Sales || srcTt.InventoryEffect != InventoryEffect.IssueStock || srcTt.AccountingEffect == AccountingEffect.None) continue;
                                    int clearingAccId = srcTt.DefaultDebitAccountId ?? srcTt.DefaultCogsAccountId ?? 0;
                                    if (clearingAccId <= 0) continue;

                                    foreach (var sl in srcDoc.Lines.OrderBy(l => l.LineNumber))
                                    {
                                        if (sl.Item != null && sl.Item.IsService) continue;
                                        if (sl.TotalCost <= 0m || sl.Quantity <= 0m) continue;
                                        remainingSourceQty[sl.Id] = sl.Quantity;
                                        eligibleSrcLines.Add((sl, clearingAccId));
                                    }
                                }

                                foreach (var invLine in doc.Lines)
                                {
                                    if (invLine.Item != null && invLine.Item.IsService) continue;
                                    decimal needQty = invLine.Quantity;
                                    if (needQty <= 0m) continue;

                                    foreach (var (sl, clearingAccId) in eligibleSrcLines)
                                    {
                                        if (sl.ItemId != invLine.ItemId) continue;
                                        if (!remainingSourceQty.TryGetValue(sl.Id, out var availQty) || availQty <= 0m) continue;

                                        decimal takeQty = Math.Min(needQty, availQty);
                                        remainingSourceQty[sl.Id] = availQty - takeQty;
                                        needQty -= takeQty;

                                        decimal ratio = takeQty >= sl.Quantity ? 1m : (takeQty / sl.Quantity);
                                        decimal costLocal = Math.Round(sl.TotalCost * ratio, 4);
                                        if (costLocal > 0m)
                                        {
                                            clearingByAccount[clearingAccId] = clearingByAccount.GetValueOrDefault(clearingAccId) + costLocal;
                                        }

                                        if (needQty <= 0m) break;
                                    }
                                }
                            }

                            if (clearingByAccount.Any())
                            {
                                int cogsAccId = await ResolveSalesCogsAccountIdAsync();
                                if (cogsAccId <= 0)
                                {
                                    return (false, $"لا يمكن ترحيل المستند: لم يتم تحديد حساب تكلفة البضاعة المباعة في نوع الحركة ({tt.LocalizedName}) ولا يوجد حساب برمز 510101 في شجرة الحسابات.", null);
                                }

                                // Only clear accounts distinct from COGS (if the DN already debited COGS directly, skip self-canceling entry)
                                var distinctClearing = clearingByAccount
                                    .Where(kv => kv.Key != cogsAccId && kv.Value > 0m)
                                    .ToList();

                                decimal totalCogsToRecognize = distinctClearing.Sum(kv => kv.Value);
                                if (totalCogsToRecognize > 0m)
                                {
                                    je.Lines.Add(new JournalEntryLine
                                    {
                                        LineNumber = lineNum++,
                                        AccountId = cogsAccId,
                                        DebitLocal = totalCogsToRecognize,
                                        CreditLocal = 0m,
                                        DebitForeign = 0m,
                                        CreditForeign = 0m,
                                        CurrencyId = doc.CurrencyId,
                                        ExchangeRate = doc.ExchangeRate,
                                        Description = $"{tt.LocalizedName} - {doc.DocumentNumber} (تكلفة البضاعة المباعة COGS)",
                                        CreatedAt = DateTime.UtcNow
                                    });

                                    foreach (var kv in distinctClearing)
                                    {
                                        je.Lines.Add(new JournalEntryLine
                                        {
                                            LineNumber = lineNum++,
                                            AccountId = kv.Key,
                                            DebitLocal = 0m,
                                            CreditLocal = kv.Value,
                                            DebitForeign = 0m,
                                            CreditForeign = 0m,
                                            CurrencyId = doc.CurrencyId,
                                            ExchangeRate = doc.ExchangeRate,
                                            Description = $"{tt.LocalizedName} - {doc.DocumentNumber} (إقفال بضائع مسلمة بدون فاتورة)",
                                            CreatedAt = DateTime.UtcNow
                                        });
                                    }
                                }
                            }
                        }
                    }
                }
                else
                {
                    // Sales Return:
                    // من مذكورين:
                    // حـ/ مردودات ومسموحات المبيعات [مدين]
                    je.Lines.Add(new JournalEntryLine
                    {
                        LineNumber = lineNum++,
                        AccountId = revenueAccId,
                        DebitLocal = beforeTaxLocal,
                        CreditLocal = 0m,
                        DebitForeign = doc.TotalAmountBeforeTax,
                        CreditForeign = 0m,
                        CurrencyId = doc.CurrencyId,
                        ExchangeRate = doc.ExchangeRate,
                        Description = $"{tt.LocalizedName} - {doc.DocumentNumber} (مردودات مبيعات)",
                        CreatedAt = DateTime.UtcNow
                    });

                    // تسوية الإضافات في المردودات [مدين]
                    foreach (var aa in additionAdjustments)
                    {
                        decimal aaLocal = Math.Round(aa.Amount * rate, 4);
                        if (aaLocal <= 0) continue;
                        je.Lines.Add(new JournalEntryLine
                        {
                            LineNumber = lineNum++,
                            AccountId = aa.GLAccountId,
                            DebitLocal = aaLocal,
                            CreditLocal = 0m,
                            DebitForeign = aa.Amount,
                            CreditForeign = 0m,
                            CurrencyId = doc.CurrencyId,
                            ExchangeRate = doc.ExchangeRate,
                            Description = $"{tt.LocalizedName} - {doc.DocumentNumber} (تسوية {aa.DocumentAdjustment?.LocalizedName ?? "إضافة"})",
                            CreatedAt = DateTime.UtcNow
                        });
                    }

                    // حـ/ ضريبة القيمة المضافة المستردة [مدين]
                    if (doc.TaxAmount > 0)
                    {
                        je.Lines.Add(new JournalEntryLine
                        {
                            LineNumber = lineNum++,
                            AccountId = taxAccId,
                            DebitLocal = taxLocal,
                            CreditLocal = 0m,
                            DebitForeign = doc.TaxAmount,
                            CreditForeign = 0m,
                            CurrencyId = doc.CurrencyId,
                            ExchangeRate = doc.ExchangeRate,
                            Description = $"{tt.LocalizedName} - {doc.DocumentNumber} (تسوية ضريبة المبيعات)",
                            CreatedAt = DateTime.UtcNow
                        });
                    }

                    // إلى مذكورين:
                    if (isCashWithCustomer)
                    {
                        // 1. حـ/ العميل (الصافي المستحق للعميل - مردودات) [دائن]
                        je.Lines.Add(new JournalEntryLine
                        {
                            LineNumber = lineNum++,
                            AccountId = customerAccId,
                            SubLedgerType = SubLedgerType.Customer,
                            SubLedgerId = doc.PartyId,
                            DebitLocal = 0m,
                            CreditLocal = netLocal,
                            DebitForeign = 0m,
                            CreditForeign = doc.TotalAmountNet,
                            CurrencyId = doc.CurrencyId,
                            ExchangeRate = doc.ExchangeRate,
                            Description = $"{tt.LocalizedName} - {doc.DocumentNumber} (الصافي المستحق للعميل - مردودات)",
                            CreatedAt = DateTime.UtcNow
                        });

                        // 2. حـ/ العميل (صرف نقدي فوري للمردودات) [مدين]
                        je.Lines.Add(new JournalEntryLine
                        {
                            LineNumber = lineNum++,
                            AccountId = customerAccId,
                            SubLedgerType = SubLedgerType.Customer,
                            SubLedgerId = doc.PartyId,
                            DebitLocal = netLocal,
                            CreditLocal = 0m,
                            DebitForeign = doc.TotalAmountNet,
                            CreditForeign = 0m,
                            CurrencyId = doc.CurrencyId,
                            ExchangeRate = doc.ExchangeRate,
                            Description = $"{tt.LocalizedName} - {doc.DocumentNumber} (صرف نقدي فوري للمردودات)",
                            CreatedAt = DateTime.UtcNow
                        });

                        // 3. حـ/ الصندوق أو الخزينة (صرف نقدي من الخزينة) [دائن]
                        je.Lines.Add(new JournalEntryLine
                        {
                            LineNumber = lineNum++,
                            AccountId = cashAccId,
                            SubLedgerType = SubLedgerType.None,
                            SubLedgerId = null,
                            DebitLocal = 0m,
                            CreditLocal = netLocal,
                            DebitForeign = 0m,
                            CreditForeign = doc.TotalAmountNet,
                            CurrencyId = doc.CurrencyId,
                            ExchangeRate = doc.ExchangeRate,
                            Description = $"{tt.LocalizedName} - {doc.DocumentNumber} (صرف نقدي من الخزينة)",
                            CreatedAt = DateTime.UtcNow
                        });
                    }
                    else
                    {
                        // حـ/ الصندوق أو العميل [دائن]
                        je.Lines.Add(new JournalEntryLine
                        {
                            LineNumber = lineNum++,
                            AccountId = partyAccId,
                            SubLedgerType = (doc.PartyType == DocumentPartyType.Customer) ? SubLedgerType.Customer : SubLedgerType.None,
                            SubLedgerId = (doc.PartyType == DocumentPartyType.Customer) ? doc.PartyId : null,
                            DebitLocal = 0m,
                            CreditLocal = netLocal,
                            DebitForeign = 0m,
                            CreditForeign = doc.TotalAmountNet,
                            CurrencyId = doc.CurrencyId,
                            ExchangeRate = doc.ExchangeRate,
                            Description = $"{tt.LocalizedName} - {doc.DocumentNumber} (الصافي المستحق للعميل)",
                            CreatedAt = DateTime.UtcNow
                        });
                    }

                    // تسوية الخصومات في المردودات [دائن]
                    foreach (var da in discountAdjustments)
                    {
                        decimal daLocal = Math.Round(da.Amount * rate, 4);
                        if (daLocal <= 0) continue;
                        je.Lines.Add(new JournalEntryLine
                        {
                            LineNumber = lineNum++,
                            AccountId = da.GLAccountId,
                            DebitLocal = 0m,
                            CreditLocal = daLocal,
                            DebitForeign = 0m,
                            CreditForeign = da.Amount,
                            CurrencyId = doc.CurrencyId,
                            ExchangeRate = doc.ExchangeRate,
                            Description = $"{tt.LocalizedName} - {doc.DocumentNumber} (تسوية {da.DocumentAdjustment?.LocalizedName ?? "خصم"})",
                            CreatedAt = DateTime.UtcNow
                        });
                    }

                    if (itemLinesDiscountLocal > 0)
                    {
                        je.Lines.Add(new JournalEntryLine
                        {
                            LineNumber = lineNum++,
                            AccountId = discountAccId,
                            DebitLocal = 0m,
                            CreditLocal = itemLinesDiscountLocal,
                            DebitForeign = 0m,
                            CreditForeign = Math.Max(0m, partyTotalDiscountForeign - discountAdjustments.Sum(a => a.Amount)),
                            CurrencyId = doc.CurrencyId,
                            ExchangeRate = doc.ExchangeRate,
                            Description = $"{tt.LocalizedName} - {doc.DocumentNumber} (تسوية خصم الأصناف)",
                            CreatedAt = DateTime.UtcNow
                        });
                    }

                    // Automatic Sales Return COGS reversal: Debit Inventory, Credit COGS
                    if (tt.AffectsInventory && doc.Lines != null && doc.Lines.Any())
                    {
                        var inventoryLines = doc.Lines
                            .Where(l => (l.Item == null || !l.Item.IsService) && l.TotalCost > 0)
                            .ToList();

                        decimal totalCogsLocal = inventoryLines.Sum(l => l.TotalCost);
                        if (totalCogsLocal > 0)
                        {
                            int cogsAccId = tt.DefaultCogsAccountId ?? 0;
                            if (cogsAccId <= 0)
                            {
                                var cogsAcc = await _context.GLAccounts.FirstOrDefaultAsync(a => a.Code == "510101" && a.IsActive && !a.IsGroup)
                                           ?? await _context.GLAccounts.FirstOrDefaultAsync(a => a.Code.StartsWith("51") && a.IsActive && !a.IsGroup);
                                cogsAccId = cogsAcc?.Id ?? 0;
                            }

                            if (cogsAccId <= 0)
                            {
                                return (false, $"لا يمكن ترحيل المستند: لم يتم تحديد حساب تكلفة البضاعة المباعة في نوع الحركة ({tt.LocalizedName}) ولا يوجد حساب برمز 510101 في شجرة الحسابات.", null);
                            }

                            // Debit: Inventory by Warehouse (restore historical inventory value)
                            var invGroups = inventoryLines.GroupBy(l => l.WarehouseId ?? doc.WarehouseId ?? tt.DefaultWarehouseId ?? 0);
                            foreach (var grp in invGroups)
                            {
                                int whId = grp.Key;
                                var wh = whId > 0 ? await _context.Warehouses.FindAsync(whId) : null;
                                int invAccId = wh?.InventoryAccountId ?? tt.DefaultInventoryAccountId ?? 0;
                                if (invAccId <= 0)
                                {
                                    var invAcc = await _context.GLAccounts.FirstOrDefaultAsync(a => a.Code == "110301" && a.IsActive && !a.IsGroup)
                                              ?? await _context.GLAccounts.FirstOrDefaultAsync(a => a.Code.StartsWith("1103") && a.IsActive && !a.IsGroup)
                                              ?? await _context.GLAccounts.FirstOrDefaultAsync(a => a.Code.StartsWith("11") && a.IsActive && !a.IsGroup);
                                    invAccId = invAcc?.Id ?? 0;
                                }

                                if (invAccId <= 0)
                                {
                                    return (false, $"لا يمكن ترحيل المستند: لم يتم تحديد حساب المخزون للمستودع ولا الحساب الافتراضي في نوع الحركة ({tt.LocalizedName}) ولا حساب برمز 110301 في شجرة الحسابات.", null);
                                }

                                decimal whCostLocal = grp.Sum(l => l.TotalCost);
                                je.Lines.Add(new JournalEntryLine
                                {
                                    LineNumber = lineNum++,
                                    AccountId = invAccId,
                                    DebitLocal = whCostLocal,
                                    CreditLocal = 0m,
                                    DebitForeign = 0m,
                                    CreditForeign = 0m,
                                    CurrencyId = doc.CurrencyId,
                                    ExchangeRate = doc.ExchangeRate,
                                    Description = $"{tt.LocalizedName} - {doc.DocumentNumber} (إعادة إثبات المخزون بالتكلفة التاريخية)",
                                    CreatedAt = DateTime.UtcNow
                                });
                            }

                            // Credit: Cost of Goods Sold (reduce COGS)
                            je.Lines.Add(new JournalEntryLine
                            {
                                LineNumber = lineNum++,
                                AccountId = cogsAccId,
                                DebitLocal = 0m,
                                CreditLocal = totalCogsLocal,
                                DebitForeign = 0m,
                                CreditForeign = 0m,
                                CurrencyId = doc.CurrencyId,
                                ExchangeRate = doc.ExchangeRate,
                                Description = $"{tt.LocalizedName} - {doc.DocumentNumber} (تسوية تكلفة البضاعة المباعة COGS)",
                                CreatedAt = DateTime.UtcNow
                            });
                        }
                    }
                }
            }
            else if (tt.Module == TransactionModule.Purchase)
            {
                // Account Resolution for Purchase
                bool isCashWithVendor = (doc.PaymentMethod == VoucherPaymentMethod.Cash && doc.PartyType == DocumentPartyType.Vendor && doc.PartyId.HasValue);
                int vendorAccId = 0;
                int cashAccId = 0;
                int partyAccId = 0;

                if (isCashWithVendor)
                {
                    var vend = await _context.Vendors
                        .Include(v => v.VendorCategory)
                        .FirstOrDefaultAsync(v => v.Id == doc.PartyId!.Value);
                    vendorAccId = vend?.FinancialAccountId ?? vend?.VendorCategory?.ControlAccountId ?? tt.DefaultCreditAccountId ?? 0;
                    if (vendorAccId <= 0)
                    {
                        return (false, "لا يمكن ترحيل المستند: لم يتم تحديد الحساب المالي للمورد أو الفئة أو الحساب الدائن الافتراضي لنوع الحركة.", null);
                    }

                    if (doc.CashBankAccountId.HasValue && doc.CashBankAccountId.Value > 0)
                    {
                        cashAccId = doc.CashBankAccountId.Value;
                    }
                    else
                    {
                        cashAccId = tt.DefaultCreditAccountId ?? 0;
                    }
                    if (cashAccId <= 0)
                    {
                        return (false, "لا يمكن ترحيل المستند النقدي: لم يتم تحديد حساب الخزينة / البنك للمستند أو الحساب الدائن الافتراضي لنوع الحركة.", null);
                    }
                }
                else
                {
                    if (doc.PaymentMethod == VoucherPaymentMethod.Cash && doc.CashBankAccountId.HasValue)
                    {
                        partyAccId = doc.CashBankAccountId.Value;
                    }
                    else if (doc.PartyType == DocumentPartyType.Vendor && doc.PartyId.HasValue)
                    {
                        var vend = await _context.Vendors
                            .Include(v => v.VendorCategory)
                            .FirstOrDefaultAsync(v => v.Id == doc.PartyId.Value);
                        partyAccId = vend?.FinancialAccountId ?? vend?.VendorCategory?.ControlAccountId ?? 0;
                    }
                    if (partyAccId <= 0) partyAccId = tt.DefaultCreditAccountId ?? 0;
                    if (partyAccId <= 0)
                    {
                        return (false, "لا يمكن ترحيل المستند: لم يتم تحديد الحساب المالي للمورد أو الخزينة أو الحساب الدائن الافتراضي لنوع الحركة.", null);
                    }
                }

                int expenseAccId = tt.DefaultDebitAccountId ?? 0;
                if (expenseAccId <= 0)
                {
                    return (false, $"لا يمكن ترحيل المستند: لم يتم تحديد حساب المشتريات / المخزون (الحساب المدين الافتراضي) في إعدادات نوع الحركة '{tt.LocalizedName}'.", null);
                }

                int taxAccId = tt.DefaultTaxAccountId ?? 0;
                if (doc.TaxAmount > 0 && taxAccId <= 0)
                {
                    var vatAcc = await _context.GLAccounts.FirstOrDefaultAsync(a => a.Code == "210201" && a.IsActive && !a.IsGroup);
                    taxAccId = vatAcc?.Id ?? 0;
                    if (taxAccId <= 0)
                    {
                        return (false, $"لا يمكن ترحيل المستند لوجود ضريبة بدون تحديد حساب الضريبة في إعدادات نوع الحركة '{tt.LocalizedName}'.", null);
                    }
                }

                int discountAccId = tt.DefaultDiscountAccountId ?? 0;
                if (itemLinesDiscountLocal > 0 && discountAccId <= 0)
                {
                    var discAcc = await _context.GLAccounts.FirstOrDefaultAsync(a => a.Code == "510201" && a.IsActive && !a.IsGroup);
                    discountAccId = discAcc?.Id ?? 0;
                    if (discountAccId <= 0)
                    {
                        return (false, $"لا يمكن ترحيل المستند لوجود خصم أصناف بدون تحديد حساب الخصم في إعدادات نوع الحركة '{tt.LocalizedName}'.", null);
                    }
                }

                bool isReturn = tt.BaseNature == DocumentBaseNature.Return;

                if (!isReturn)
                {
                    // Check if this Purchase Invoice (InvoiceARAPOnly) clears linked Goods Receipt(s) that already capitalized additions/discounts into GRNI
                    var grAbsorbedAdditionsByAdjId = new Dictionary<int, decimal>();
                    var grAbsorbedDiscountsByAdjId = new Dictionary<int, decimal>();

                    if (tt.AccountingEffect == AccountingEffect.InvoiceARAPOnly)
                    {
                        var linkedSourceIds = new HashSet<int>();
                        if (sourceDocumentIds != null)
                        {
                            foreach (var sid in sourceDocumentIds) linkedSourceIds.Add(sid);
                        }
                        if (doc.Id > 0)
                        {
                            var dbSourceIds = await _context.DocumentConversionLinks
                                .AsNoTracking()
                                .Where(l => l.TargetDocumentId == doc.Id)
                                .Select(l => l.SourceDocumentId)
                                .ToListAsync();
                            foreach (var sid in dbSourceIds) linkedSourceIds.Add(sid);
                        }

                        if (linkedSourceIds.Any())
                        {
                            var grSources = await _context.DocumentHeaders
                                .AsNoTracking()
                                .Include(h => h.TransactionType)
                                .Include(h => h.Adjustments)
                                .Where(h => linkedSourceIds.Contains(h.Id) &&
                                            (h.TransactionType!.AccountingEffect == AccountingEffect.COGSAndInventoryOnly ||
                                             h.TransactionType.BaseNature == DocumentBaseNature.ReceiptVoucher))
                                .ToListAsync();

                            foreach (var gr in grSources)
                            {
                                foreach (var grAdj in gr.Adjustments)
                                {
                                    if (!grAdj.AffectsPartyBalance || grAdj.Amount <= 0) continue;
                                    if (grAdj.AdjustmentType == AdjustmentType.Addition)
                                    {
                                        grAbsorbedAdditionsByAdjId[grAdj.DocumentAdjustmentId] =
                                            grAbsorbedAdditionsByAdjId.GetValueOrDefault(grAdj.DocumentAdjustmentId) + grAdj.Amount;
                                    }
                                    else if (grAdj.AdjustmentType == AdjustmentType.Discount)
                                    {
                                        grAbsorbedDiscountsByAdjId[grAdj.DocumentAdjustmentId] =
                                            grAbsorbedDiscountsByAdjId.GetValueOrDefault(grAdj.DocumentAdjustmentId) + grAdj.Amount;
                                    }
                                }
                            }
                        }
                    }

                    // Purchase Invoice:
                    // من مذكورين:
                    // 1. حـ/ المشتريات أو المخزون أو بضائع مستلمة بدون فاتورة [مدين]
                    je.Lines.Add(new JournalEntryLine
                    {
                        LineNumber = lineNum++,
                        AccountId = expenseAccId,
                        DebitLocal = beforeTaxLocal,
                        CreditLocal = 0m,
                        DebitForeign = doc.TotalAmountBeforeTax,
                        CreditForeign = 0m,
                        CurrencyId = doc.CurrencyId,
                        ExchangeRate = doc.ExchangeRate,
                        Description = $"{tt.LocalizedName} - {doc.DocumentNumber} (المشتريات / المخزون)",
                        CreatedAt = DateTime.UtcNow
                    });

                    // 2. سطور الإضافات ومصاريف الشحن/النولون [مدين]
                    // إذا كانت الإضافة محملة مسبقاً في إذن الاستلام على حساب GRNI يتم إقفالها في expenseAccId لمنع التكرار
                    foreach (var aa in additionAdjustments)
                    {
                        decimal aaLocal = Math.Round(aa.Amount * rate, 4);
                        if (aaLocal <= 0) continue;

                        decimal absorbedForeign = 0m;
                        if (grAbsorbedAdditionsByAdjId.TryGetValue(aa.DocumentAdjustmentId, out var grCap) && grCap > 0m)
                        {
                            absorbedForeign = Math.Min(aa.Amount, grCap);
                            grAbsorbedAdditionsByAdjId[aa.DocumentAdjustmentId] = grCap - absorbedForeign;
                        }

                        decimal absorbedLocal = absorbedForeign >= aa.Amount
                            ? aaLocal
                            : Math.Round(absorbedForeign * rate, 4);

                        if (absorbedLocal > 0)
                        {
                            je.Lines.Add(new JournalEntryLine
                            {
                                LineNumber = lineNum++,
                                AccountId = expenseAccId,
                                DebitLocal = absorbedLocal,
                                CreditLocal = 0m,
                                DebitForeign = absorbedForeign,
                                CreditForeign = 0m,
                                CurrencyId = doc.CurrencyId,
                                ExchangeRate = doc.ExchangeRate,
                                Description = $"{tt.LocalizedName} - {doc.DocumentNumber} (إقفال مصاريف إذن الاستلام - {aa.DocumentAdjustment?.LocalizedName ?? "مصاريف إضافية"})",
                                CreatedAt = DateTime.UtcNow
                            });
                        }

                        decimal excessForeign = aa.Amount - absorbedForeign;
                        decimal excessLocal = aaLocal - absorbedLocal;
                        if (excessLocal > 0)
                        {
                            je.Lines.Add(new JournalEntryLine
                            {
                                LineNumber = lineNum++,
                                AccountId = aa.GLAccountId,
                                DebitLocal = excessLocal,
                                CreditLocal = 0m,
                                DebitForeign = excessForeign,
                                CreditForeign = 0m,
                                CurrencyId = doc.CurrencyId,
                                ExchangeRate = doc.ExchangeRate,
                                Description = $"{tt.LocalizedName} - {doc.DocumentNumber} ({aa.DocumentAdjustment?.LocalizedName ?? "مصاريف إضافية"})",
                                CreatedAt = DateTime.UtcNow
                            });
                        }
                    }

                    // 3. حـ/ ضريبة القيمة المضافة (مدخلات) [مدين]
                    if (doc.TaxAmount > 0)
                    {
                        je.Lines.Add(new JournalEntryLine
                        {
                            LineNumber = lineNum++,
                            AccountId = taxAccId,
                            DebitLocal = taxLocal,
                            CreditLocal = 0m,
                            DebitForeign = doc.TaxAmount,
                            CreditForeign = 0m,
                            CurrencyId = doc.CurrencyId,
                            ExchangeRate = doc.ExchangeRate,
                            Description = $"{tt.LocalizedName} - {doc.DocumentNumber} (ضريبة القيمة المضافة - مدخلات)",
                            CreatedAt = DateTime.UtcNow
                        });
                    }

                    // إلى مذكورين:
                    if (isCashWithVendor)
                    {
                        // 4.1 حـ/ المورد (الصافي المستحق للمورد) [دائن]
                        je.Lines.Add(new JournalEntryLine
                        {
                            LineNumber = lineNum++,
                            AccountId = vendorAccId,
                            SubLedgerType = SubLedgerType.Vendor,
                            SubLedgerId = doc.PartyId,
                            DebitLocal = 0m,
                            CreditLocal = netLocal,
                            DebitForeign = 0m,
                            CreditForeign = doc.TotalAmountNet,
                            CurrencyId = doc.CurrencyId,
                            ExchangeRate = doc.ExchangeRate,
                            Description = $"{tt.LocalizedName} - {doc.DocumentNumber} (الصافي المستحق للمورد)",
                            CreatedAt = DateTime.UtcNow
                        });

                        // 4.2 حـ/ المورد (سداد نقدي فوري للفاتورة) [مدين]
                        je.Lines.Add(new JournalEntryLine
                        {
                            LineNumber = lineNum++,
                            AccountId = vendorAccId,
                            SubLedgerType = SubLedgerType.Vendor,
                            SubLedgerId = doc.PartyId,
                            DebitLocal = netLocal,
                            CreditLocal = 0m,
                            DebitForeign = doc.TotalAmountNet,
                            CreditForeign = 0m,
                            CurrencyId = doc.CurrencyId,
                            ExchangeRate = doc.ExchangeRate,
                            Description = $"{tt.LocalizedName} - {doc.DocumentNumber} (سداد نقدي فوري للمورد)",
                            CreatedAt = DateTime.UtcNow
                        });

                        // 4.3 حـ/ الصندوق (صرف نقدي من الخزينة) [دائن]
                        je.Lines.Add(new JournalEntryLine
                        {
                            LineNumber = lineNum++,
                            AccountId = cashAccId,
                            SubLedgerType = SubLedgerType.None,
                            SubLedgerId = null,
                            DebitLocal = 0m,
                            CreditLocal = netLocal,
                            DebitForeign = 0m,
                            CreditForeign = doc.TotalAmountNet,
                            CurrencyId = doc.CurrencyId,
                            ExchangeRate = doc.ExchangeRate,
                            Description = $"{tt.LocalizedName} - {doc.DocumentNumber} (صرف نقدي من الخزينة)",
                            CreatedAt = DateTime.UtcNow
                        });
                    }
                    else
                    {
                        // 4. حـ/ المورد أو الصندوق [دائن]
                        je.Lines.Add(new JournalEntryLine
                        {
                            LineNumber = lineNum++,
                            AccountId = partyAccId,
                            SubLedgerType = (doc.PaymentMethod != VoucherPaymentMethod.Cash && doc.PartyType == DocumentPartyType.Vendor) ? SubLedgerType.Vendor : SubLedgerType.None,
                            SubLedgerId = (doc.PaymentMethod != VoucherPaymentMethod.Cash && doc.PartyType == DocumentPartyType.Vendor) ? doc.PartyId : null,
                            DebitLocal = 0m,
                            CreditLocal = netLocal,
                            DebitForeign = 0m,
                            CreditForeign = doc.TotalAmountNet,
                            CurrencyId = doc.CurrencyId,
                            ExchangeRate = doc.ExchangeRate,
                            Description = $"{tt.LocalizedName} - {doc.DocumentNumber} (الصافي المستحق للمورد / المسدد)",
                            CreatedAt = DateTime.UtcNow
                        });
                    }

                    // 5. سطور الخصومات المكتسبة المخصصة [دائن]
                    foreach (var da in discountAdjustments)
                    {
                        decimal daLocal = Math.Round(da.Amount * rate, 4);
                        if (daLocal <= 0) continue;

                        decimal absorbedForeign = 0m;
                        if (grAbsorbedDiscountsByAdjId.TryGetValue(da.DocumentAdjustmentId, out var grCap) && grCap > 0m)
                        {
                            absorbedForeign = Math.Min(da.Amount, grCap);
                            grAbsorbedDiscountsByAdjId[da.DocumentAdjustmentId] = grCap - absorbedForeign;
                        }

                        decimal absorbedLocal = absorbedForeign >= da.Amount
                            ? daLocal
                            : Math.Round(absorbedForeign * rate, 4);

                        if (absorbedLocal > 0)
                        {
                            je.Lines.Add(new JournalEntryLine
                            {
                                LineNumber = lineNum++,
                                AccountId = expenseAccId,
                                DebitLocal = 0m,
                                CreditLocal = absorbedLocal,
                                DebitForeign = 0m,
                                CreditForeign = absorbedForeign,
                                CurrencyId = doc.CurrencyId,
                                ExchangeRate = doc.ExchangeRate,
                                Description = $"{tt.LocalizedName} - {doc.DocumentNumber} (إقفال خصم إذن الاستلام - {da.DocumentAdjustment?.LocalizedName ?? "خصم مكتسب"})",
                                CreatedAt = DateTime.UtcNow
                            });
                        }

                        decimal excessForeign = da.Amount - absorbedForeign;
                        decimal excessLocal = daLocal - absorbedLocal;
                        if (excessLocal > 0)
                        {
                            je.Lines.Add(new JournalEntryLine
                            {
                                LineNumber = lineNum++,
                                AccountId = da.GLAccountId,
                                DebitLocal = 0m,
                                CreditLocal = excessLocal,
                                DebitForeign = 0m,
                                CreditForeign = excessForeign,
                                CurrencyId = doc.CurrencyId,
                                ExchangeRate = doc.ExchangeRate,
                                Description = $"{tt.LocalizedName} - {doc.DocumentNumber} ({da.DocumentAdjustment?.LocalizedName ?? "خصم مكتسب"})",
                                CreatedAt = DateTime.UtcNow
                            });
                        }
                    }

                    // 6. خصم الأصناف (إن وُجد) [دائن]
                    if (itemLinesDiscountLocal > 0)
                    {
                        je.Lines.Add(new JournalEntryLine
                        {
                            LineNumber = lineNum++,
                            AccountId = discountAccId,
                            DebitLocal = 0m,
                            CreditLocal = itemLinesDiscountLocal,
                            DebitForeign = 0m,
                            CreditForeign = Math.Max(0m, partyTotalDiscountForeign - discountAdjustments.Sum(a => a.Amount)),
                            CurrencyId = doc.CurrencyId,
                            ExchangeRate = doc.ExchangeRate,
                            Description = $"{tt.LocalizedName} - {doc.DocumentNumber} (خصم الأصناف)",
                            CreatedAt = DateTime.UtcNow
                        });
                    }
                }
                else
                {
                    // Purchase Return:
                    // من مذكورين:
                    if (isCashWithVendor)
                    {
                        // 1. حـ/ المورد (الصافي المسترد من المورد) [مدين]
                        je.Lines.Add(new JournalEntryLine
                        {
                            LineNumber = lineNum++,
                            AccountId = vendorAccId,
                            SubLedgerType = SubLedgerType.Vendor,
                            SubLedgerId = doc.PartyId,
                            DebitLocal = netLocal,
                            CreditLocal = 0m,
                            DebitForeign = doc.TotalAmountNet,
                            CreditForeign = 0m,
                            CurrencyId = doc.CurrencyId,
                            ExchangeRate = doc.ExchangeRate,
                            Description = $"{tt.LocalizedName} - {doc.DocumentNumber} (الصافي المسترد من المورد)",
                            CreatedAt = DateTime.UtcNow
                        });

                        // 2. حـ/ الصندوق (تحصيل نقدي بالخزينة) [مدين]
                        je.Lines.Add(new JournalEntryLine
                        {
                            LineNumber = lineNum++,
                            AccountId = cashAccId,
                            SubLedgerType = SubLedgerType.None,
                            SubLedgerId = null,
                            DebitLocal = netLocal,
                            CreditLocal = 0m,
                            DebitForeign = doc.TotalAmountNet,
                            CreditForeign = 0m,
                            CurrencyId = doc.CurrencyId,
                            ExchangeRate = doc.ExchangeRate,
                            Description = $"{tt.LocalizedName} - {doc.DocumentNumber} (تحصيل نقدي بالخزينة)",
                            CreatedAt = DateTime.UtcNow
                        });

                        // 3. حـ/ المورد (تسوية المردودات نقداً) [دائن]
                        je.Lines.Add(new JournalEntryLine
                        {
                            LineNumber = lineNum++,
                            AccountId = vendorAccId,
                            SubLedgerType = SubLedgerType.Vendor,
                            SubLedgerId = doc.PartyId,
                            DebitLocal = 0m,
                            CreditLocal = netLocal,
                            DebitForeign = 0m,
                            CreditForeign = doc.TotalAmountNet,
                            CurrencyId = doc.CurrencyId,
                            ExchangeRate = doc.ExchangeRate,
                            Description = $"{tt.LocalizedName} - {doc.DocumentNumber} (تسوية المردودات نقداً)",
                            CreatedAt = DateTime.UtcNow
                        });
                    }
                    else
                    {
                        // حـ/ المورد أو الصندوق [مدين]
                        je.Lines.Add(new JournalEntryLine
                        {
                            LineNumber = lineNum++,
                            AccountId = partyAccId,
                            SubLedgerType = (doc.PartyType == DocumentPartyType.Vendor) ? SubLedgerType.Vendor : SubLedgerType.None,
                            SubLedgerId = (doc.PartyType == DocumentPartyType.Vendor) ? doc.PartyId : null,
                            DebitLocal = netLocal,
                            CreditLocal = 0m,
                            DebitForeign = doc.TotalAmountNet,
                            CreditForeign = 0m,
                            CurrencyId = doc.CurrencyId,
                            ExchangeRate = doc.ExchangeRate,
                            Description = $"{tt.LocalizedName} - {doc.DocumentNumber} (الصافي المسترد من المورد)",
                            CreatedAt = DateTime.UtcNow
                        });
                    }

                    // تسوية الخصومات في المردودات [مدين]
                    foreach (var da in discountAdjustments)
                    {
                        decimal daLocal = Math.Round(da.Amount * rate, 4);
                        if (daLocal <= 0) continue;
                        je.Lines.Add(new JournalEntryLine
                        {
                            LineNumber = lineNum++,
                            AccountId = da.GLAccountId,
                            DebitLocal = daLocal,
                            CreditLocal = 0m,
                            DebitForeign = da.Amount,
                            CreditForeign = 0m,
                            CurrencyId = doc.CurrencyId,
                            ExchangeRate = doc.ExchangeRate,
                            Description = $"{tt.LocalizedName} - {doc.DocumentNumber} (تسوية {da.DocumentAdjustment?.LocalizedName ?? "خصم"})",
                            CreatedAt = DateTime.UtcNow
                        });
                    }

                    if (itemLinesDiscountLocal > 0)
                    {
                        je.Lines.Add(new JournalEntryLine
                        {
                            LineNumber = lineNum++,
                            AccountId = discountAccId,
                            DebitLocal = itemLinesDiscountLocal,
                            CreditLocal = 0m,
                            DebitForeign = Math.Max(0m, partyTotalDiscountForeign - discountAdjustments.Sum(a => a.Amount)),
                            CurrencyId = doc.CurrencyId,
                            ExchangeRate = doc.ExchangeRate,
                            Description = $"{tt.LocalizedName} - {doc.DocumentNumber} (تسوية خصم الأصناف)",
                            CreatedAt = DateTime.UtcNow
                        });
                    }

                    // إلى مذكورين:
                    // حـ/ مردودات المشتريات أو المخزون [دائن]
                    je.Lines.Add(new JournalEntryLine
                    {
                        LineNumber = lineNum++,
                        AccountId = expenseAccId,
                        DebitLocal = 0m,
                        CreditLocal = beforeTaxLocal,
                        DebitForeign = 0m,
                        CreditForeign = doc.TotalAmountBeforeTax,
                        CurrencyId = doc.CurrencyId,
                        ExchangeRate = doc.ExchangeRate,
                        Description = $"{tt.LocalizedName} - {doc.DocumentNumber} (مردودات مشتريات)",
                        CreatedAt = DateTime.UtcNow
                    });

                    // تسوية الإضافات في المردودات [دائن]
                    foreach (var aa in additionAdjustments)
                    {
                        decimal aaLocal = Math.Round(aa.Amount * rate, 4);
                        if (aaLocal <= 0) continue;
                        je.Lines.Add(new JournalEntryLine
                        {
                            LineNumber = lineNum++,
                            AccountId = aa.GLAccountId,
                            DebitLocal = 0m,
                            CreditLocal = aaLocal,
                            DebitForeign = 0m,
                            CreditForeign = aa.Amount,
                            CurrencyId = doc.CurrencyId,
                            ExchangeRate = doc.ExchangeRate,
                            Description = $"{tt.LocalizedName} - {doc.DocumentNumber} (تسوية {aa.DocumentAdjustment?.LocalizedName ?? "إضافة"})",
                            CreatedAt = DateTime.UtcNow
                        });
                    }

                    // حـ/ ضريبة القيمة المضافة [دائن]
                    if (doc.TaxAmount > 0)
                    {
                        je.Lines.Add(new JournalEntryLine
                        {
                            LineNumber = lineNum++,
                            AccountId = taxAccId,
                            DebitLocal = 0m,
                            CreditLocal = taxLocal,
                            DebitForeign = 0m,
                            CreditForeign = doc.TaxAmount,
                            CurrencyId = doc.CurrencyId,
                            ExchangeRate = doc.ExchangeRate,
                            Description = $"{tt.LocalizedName} - {doc.DocumentNumber} (تسوية ضريبة المدخلات)",
                            CreatedAt = DateTime.UtcNow
                        });
                    }
                }
            }
            else
            {
                // Other transaction modules (Inventory Transfer, General, etc.)
                int debitAccId = tt.DefaultDebitAccountId ?? 0;
                int creditAccId = tt.DefaultCreditAccountId ?? 0;

                if (debitAccId <= 0 || creditAccId <= 0)
                {
                    return (false, $"لا يمكن ترحيل المستند: يرجى تحديد الحساب المدين والحساب الدائن الافتراضي في إعدادات نوع الحركة '{tt.LocalizedName}'.", null);
                }

                je.Lines.Add(new JournalEntryLine
                {
                    LineNumber = lineNum++,
                    AccountId = debitAccId,
                    DebitLocal = netLocal,
                    CreditLocal = 0m,
                    DebitForeign = doc.TotalAmountNet,
                    CreditForeign = 0m,
                    CurrencyId = doc.CurrencyId,
                    ExchangeRate = doc.ExchangeRate,
                    Description = $"{tt.LocalizedName} - {doc.DocumentNumber}",
                    CreatedAt = DateTime.UtcNow
                });

                je.Lines.Add(new JournalEntryLine
                {
                    LineNumber = lineNum++,
                    AccountId = creditAccId,
                    DebitLocal = 0m,
                    CreditLocal = netLocal,
                    DebitForeign = 0m,
                    CreditForeign = doc.TotalAmountNet,
                    CurrencyId = doc.CurrencyId,
                    ExchangeRate = doc.ExchangeRate,
                    Description = $"{tt.LocalizedName} - {doc.DocumentNumber}",
                    CreatedAt = DateTime.UtcNow
                });
            }

                // Recalculate totals from lines to ensure strict mathematical balancing
                decimal totalDebits = Math.Round(je.Lines.Sum(l => l.DebitLocal), 4);
                decimal totalCredits = Math.Round(je.Lines.Sum(l => l.CreditLocal), 4);

                if (Math.Abs(totalDebits - totalCredits) > 0.005m)
                {
                    return (false, $"القيد المحاسبي غير متوازن: إجمالي المدين ({totalDebits}) لا يساوي إجمالي الدائن ({totalCredits}).", null);
                }

                // Close tiny multi-currency rounding differences (<= 0.005) so DebitLocal == CreditLocal strictly
                decimal roundingDiff = totalDebits - totalCredits;
                if (roundingDiff != 0m && je.Lines.Any())
                {
                    if (roundingDiff > 0m)
                    {
                        var adjLine = je.Lines.OrderByDescending(l => l.CreditLocal).FirstOrDefault(l => l.CreditLocal > 0m) ?? je.Lines.Last();
                        adjLine.CreditLocal = Math.Round(adjLine.CreditLocal + roundingDiff, 4);
                    }
                    else
                    {
                        var adjLine = je.Lines.OrderByDescending(l => l.DebitLocal).FirstOrDefault(l => l.DebitLocal > 0m) ?? je.Lines.Last();
                        adjLine.DebitLocal = Math.Round(adjLine.DebitLocal + Math.Abs(roundingDiff), 4);
                    }
                    totalDebits = Math.Round(je.Lines.Sum(l => l.DebitLocal), 4);
                    totalCredits = Math.Round(je.Lines.Sum(l => l.CreditLocal), 4);
                }

                je.TotalDebitLocal = totalDebits;
                je.TotalCreditLocal = totalCredits;

                await _journalValidationService.ValidateAsync(je, userId, isManualAction: false);

                _context.JournalEntryHeaders.Add(je);
                await _context.SaveChangesAsync();
                return (true, "تم إنشاء القيد بنجاح.", je.Id);
            }
            catch (Exception ex)
            {
                string msg = ex.InnerException?.Message ?? ex.Message;
                return (false, $"فشل حفظ القيد المحاسبي في قاعدة البيانات: {msg}", null);
            }
            finally
            {
                jvLock.Release();
            }
        }

        private bool ResolveAllowNegativeStock(DocumentHeaderDto dto)
        {
            if (dto.AllowNegativeStock.HasValue)
                return dto.AllowNegativeStock.Value;

            if (_availabilityService != null)
                return !_availabilityService.PreventNegativeStock;

            return false;
        }

        public async Task<(bool Success, string Message, string? EntryNumber, decimal DebitTotal)> RebuildDocumentJournalEntryAsync(
            int documentId, string userId, bool allowClosedPeriod = false)
        {
            var strategy = _context.Database.CreateExecutionStrategy();
            return await strategy.ExecuteAsync(async () =>
            {
                await using var transaction = await _context.Database.BeginTransactionAsync();
                try
                {
                    var doc = await _context.DocumentHeaders
                        .IgnoreQueryFilters()
                        .Include(d => d.TransactionType)
                        .Include(d => d.Lines).ThenInclude(l => l.Item)
                        .Include(d => d.Adjustments)
                        .FirstOrDefaultAsync(d => d.Id == documentId);

                    if (doc == null)
                        return (false, "المستند غير موجود.", (string?)null, 0m);

                    if (doc.Status != DocumentStatus.Posted)
                        return (false, $"المستند ({doc.DocumentNumber}) غير مرحل.", (string?)null, 0m);

                    if (doc.TransactionType == null || doc.TransactionType.AccountingEffect == AccountingEffect.None)
                        return (false, $"نوع الحركة للمستند ({doc.DocumentNumber}) ليس له أثر محاسبي.", (string?)null, 0m);

                    var fy = await _context.FiscalYears.AsNoTracking().FirstOrDefaultAsync(f => f.Id == doc.FiscalYearId);
                    if (fy != null && fy.IsClosed && !allowClosedPeriod)
                        return (false, $"السنة المالية للمستند ({doc.DocumentNumber}) مغلقة.", (string?)null, 0m);

                    if (!allowClosedPeriod)
                    {
                        var (isPeriodAllowed, periodErr) = await _fiscalPeriodService.ValidateDatePeriodAsync(doc.DocumentDate);
                        if (!isPeriodAllowed)
                            return (false, periodErr ?? "الفترة المحاسبية مغلقة.", (string?)null, 0m);
                    }

                    string? preservedEntryNumber = null;
                    var detachedCostAdjRecords = new List<CostAdjustmentRecord>();
                    if (doc.JournalEntryHeaderId.HasValue)
                    {
                        int oldJeId = doc.JournalEntryHeaderId.Value;
                        doc.JournalEntryHeaderId = null;
                        detachedCostAdjRecords = await DetachCostAdjustmentJournalEntryAsync(oldJeId);
                        await _context.SaveChangesAsync();

                        var oldJv = await _context.JournalEntryHeaders
                            .IgnoreQueryFilters()
                            .Include(j => j.Lines)
                            .FirstOrDefaultAsync(j => j.Id == oldJeId);

                        if (oldJv != null)
                        {
                            preservedEntryNumber = oldJv.EntryNumber;
                            _context.JournalEntryLines.RemoveRange(oldJv.Lines);
                            _context.JournalEntryHeaders.Remove(oldJv);
                            await _context.SaveChangesAsync();
                        }
                    }

                    var jvRes = await GenerateJournalEntryAsync(doc, doc.TransactionType, userId);
                    if (!jvRes.Success || !jvRes.JournalEntryId.HasValue)
                    {
                        await transaction.RollbackAsync();
                        return (false, $"المستند ({doc.DocumentNumber}): {jvRes.Message}", (string?)null, 0m);
                    }

                    doc.JournalEntryHeaderId = jvRes.JournalEntryId.Value;
                    if (detachedCostAdjRecords.Any())
                    {
                        foreach (var rec in detachedCostAdjRecords)
                        {
                            rec.AdjustmentJournalEntryId = jvRes.JournalEntryId.Value;
                        }
                    }

                    var newJv = await _context.JournalEntryHeaders
                        .IgnoreQueryFilters()
                        .FirstOrDefaultAsync(j => j.Id == jvRes.JournalEntryId.Value);

                    if (newJv != null && !string.IsNullOrEmpty(preservedEntryNumber))
                    {
                        newJv.EntryNumber = preservedEntryNumber;
                    }

                    await _context.SaveChangesAsync();
                    await transaction.CommitAsync();

                    return (true, $"تم تحديث القيد ({newJv?.EntryNumber}) للمستند ({doc.DocumentNumber}).", newJv?.EntryNumber, newJv?.TotalDebitLocal ?? 0m);
                }
                catch (Exception ex)
                {
                    await transaction.RollbackAsync();
                    string msg = ex.InnerException?.Message ?? ex.Message;
                    return (false, $"فشل إعادة توليد القيد للمستند (#{documentId}): {msg}", (string?)null, 0m);
                }
            });
        }

        private async Task<List<CostAdjustmentRecord>> DetachCostAdjustmentJournalEntryAsync(int journalEntryId)
        {
            var linkedAdjRecords = await _context.CostAdjustmentRecords
                .IgnoreQueryFilters()
                .Where(r => r.AdjustmentJournalEntryId == journalEntryId)
                .ToListAsync();

            foreach (var rec in linkedAdjRecords)
            {
                rec.AdjustmentJournalEntryId = null;
            }

            return linkedAdjRecords;
        }

        private async Task<(bool IsValid, string? ErrorMessage)> ValidateAdditionalDataAsync(
            DocumentHeaderDto dto,
            int branchId,
            DocumentHeader? existing)
        {
            if (dto.CommissionAmount.HasValue && dto.CommissionAmount.Value < 0m)
            {
                return (false, "قيمة العمولة لا يمكن أن تكون سالبة.");
            }

            if (dto.SalesmanId.HasValue)
            {
                if (dto.SalesmanId.Value <= 0)
                    return (false, "المندوب المختار غير صالح.");

                var salesman = await _context.Salesmen
                    .IgnoreQueryFilters()
                    .AsNoTracking()
                    .FirstOrDefaultAsync(s => s.Id == dto.SalesmanId.Value);

                if (salesman == null || salesman.BranchId != branchId)
                    return (false, "المندوب المختار غير موجود أو لا يتبع هذا الفرع.");

                bool unchanged = existing != null && existing.SalesmanId == dto.SalesmanId.Value;
                if (!salesman.IsActive && !unchanged)
                    return (false, "المندوب المختار غير نشط ولا يمكن استخدامه في مستند جديد.");
            }

            if (dto.DriverId.HasValue)
            {
                if (dto.DriverId.Value <= 0)
                    return (false, "السائق المختار غير صالح.");

                var driver = await _context.Drivers
                    .IgnoreQueryFilters()
                    .AsNoTracking()
                    .FirstOrDefaultAsync(d => d.Id == dto.DriverId.Value);

                if (driver == null || driver.BranchId != branchId)
                    return (false, "السائق المختار غير موجود أو لا يتبع هذا الفرع.");

                bool unchanged = existing != null && existing.DriverId == dto.DriverId.Value;
                if (!driver.IsActive && !unchanged)
                    return (false, "السائق المختار غير نشط ولا يمكن استخدامه في مستند جديد.");
            }

            if (dto.VehicleId.HasValue)
            {
                if (dto.VehicleId.Value <= 0)
                    return (false, "السيارة المختارة غير صالحة.");

                var vehicle = await _context.Vehicles
                    .IgnoreQueryFilters()
                    .AsNoTracking()
                    .FirstOrDefaultAsync(v => v.Id == dto.VehicleId.Value);

                if (vehicle == null || vehicle.BranchId != branchId)
                    return (false, "السيارة المختارة غير موجودة أو لا تتبع هذا الفرع.");

                bool unchanged = existing != null && existing.VehicleId == dto.VehicleId.Value;
                if (!vehicle.IsActive && !unchanged)
                    return (false, "السيارة المختارة غير نشطة ولا يمكن استخدامها في مستند جديد.");
            }

            if (dto.CommissionAccountId.HasValue)
            {
                if (dto.CommissionAccountId.Value <= 0)
                    return (false, "حساب مستحق العمولة المختار غير صالح.");

                bool isCommissionCreditor = await CommissionCreditorsAccountResolver
                    .IsValidCommissionCreditorAccountAsync(_context, dto.CommissionAccountId.Value, branchId);

                if (!isCommissionCreditor)
                {
                    return (false, "حساب مستحق العمولة المختار غير مسموح به؛ يجب اختيار حساب فرعي نشط من شجرة دائنون العمولات فقط.");
                }
            }

            return (true, null);
        }
    }
}
