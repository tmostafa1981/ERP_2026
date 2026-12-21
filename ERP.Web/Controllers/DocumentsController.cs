using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using ERP.Application.DTOs;
using ERP.Application.Interfaces;
using ERP.Domain.Entities;
using ERP.Domain.Enums;
using ERP.Infrastructure.Data;
using ERP.Web.Authorization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace ERP.Web.Controllers
{
    [Authorize]
    public class DocumentsController : Controller
    {
        private readonly IUniversalDocumentService _docService;
        private readonly ITransactionTypeService _ttService;
        private readonly ISerialNumberService _serialService;
        private readonly IDocumentConversionService _conversionService;
        private readonly IDocumentAdjustmentService _adjustmentService;
        private readonly ICurrentUserContext _currentUser;
        private readonly IFiscalPeriodService _fiscalPeriodService;
        private readonly IInventoryAvailabilityService _availabilityService;
        private readonly ErpDbContext _context;
        private readonly IMemoryCache? _cache;

        public DocumentsController(
            IUniversalDocumentService docService,
            ITransactionTypeService ttService,
            ISerialNumberService serialService,
            IDocumentConversionService conversionService,
            IDocumentAdjustmentService adjustmentService,
            ICurrentUserContext currentUser,
            IFiscalPeriodService fiscalPeriodService,
            IInventoryAvailabilityService availabilityService,
            ErpDbContext context,
            IMemoryCache? cache = null)
        {
            _docService = docService;
            _ttService = ttService;
            _serialService = serialService;
            _conversionService = conversionService;
            _adjustmentService = adjustmentService;
            _currentUser = currentUser;
            _fiscalPeriodService = fiscalPeriodService;
            _availabilityService = availabilityService;
            _context = context;
            _cache = cache;
        }

        private bool CanViewDocumentModule(TransactionModule module) => module switch
        {
            TransactionModule.Sales => _currentUser.HasPermission("Sales.SalesInvoice.View,Sales.Documents.View"),
            TransactionModule.Purchase => _currentUser.HasPermission("Purchases.PurchaseInvoice.View,Purchases.Documents.View"),
            TransactionModule.Inventory or TransactionModule.Transfer => _currentUser.HasPermission("Inventory.StockTransfer.View,Inventory.Items.View,Inventory.StockBalances.View,Inventory.Documents.View"),
            _ => false
        };

        private bool CanViewPriceForModule(TransactionModule module) => module switch
        {
            TransactionModule.Sales => _currentUser.HasPermission("Sales.SalesInvoice.ViewPrice"),
            TransactionModule.Purchase => _currentUser.HasPermission("Purchases.PurchaseInvoice.ViewPrice"),
            TransactionModule.Inventory or TransactionModule.Transfer => _currentUser.HasPermission("Inventory.Documents.ViewPrice"),
            _ => false
        };

        private bool CanViewCostForModule(TransactionModule module) => module switch
        {
            TransactionModule.Sales => _currentUser.HasPermission("Sales.SalesInvoice.ViewCost"),
            TransactionModule.Purchase => _currentUser.HasPermission("Purchases.PurchaseInvoice.ViewCost"),
            TransactionModule.Inventory or TransactionModule.Transfer => _currentUser.HasPermission("Inventory.Documents.ViewCost"),
            _ => false
        };

        [HttpGet]
        [HasPermission("Sales.SalesInvoice.View,Purchases.PurchaseInvoice.View,Inventory.Items.View,Inventory.StockTransfer.View,Inventory.StockBalances.View")]
        public async Task<IActionResult> Index(
            TransactionModule? module,
            int? transactionTypeId,
            DocumentStatus? status,
            DocumentConversionStatus? conversionStatus,
            int? currencyId,
            string? searchTerm,
            int page = 1,
            int pageSize = 20)
        {
            if (module.HasValue && !CanViewDocumentModule(module.Value))
            {
                return Forbid();
            }

            int branchId = _currentUser.BranchId;
            if (branchId <= 0)
            {
                TempData["ErrorMessage"] = "يجب اختيار فرع صالح أولاً لمتابعة المستندات.";
                return RedirectToAction("Index", "Home");
            }

            // Clamp pagination inputs safely
            int[] allowedPageSizes = new[] { 10, 20, 50, 100 };
            if (!allowedPageSizes.Contains(pageSize)) pageSize = 20;
            page = Math.Max(1, page);

            // Filter dropdown types and creatable types by module when a specific module is selected
            var allowedTypes = (await _ttService.GetAllowedTypesAsync(_currentUser.UserId ?? "", branchId, module))
                .Where(t => CanViewDocumentModule(t.Module))
                .ToList();
            ViewBag.AllCreatableTypes = allowedTypes.Where(t => t.CanCreate).OrderBy(t => t.Module).ThenBy(t => t.Code).ToList();
            ViewBag.AllowedTypes = allowedTypes;
            ViewBag.SelectedModule = module;
            ViewBag.SelectedTransactionTypeId = transactionTypeId;
            ViewBag.SelectedStatus = status;
            ViewBag.SelectedConversionStatus = conversionStatus;
            ViewBag.SelectedCurrencyId = currencyId;
            ViewBag.SearchTerm = searchTerm;
            ViewBag.Currencies = await _context.Currencies.AsNoTracking()
                .Where(c => c.IsActive)
                .OrderBy(c => c.Code)
                .Select(c => new { c.Id, c.Code, c.LocalizedName })
                .ToListAsync();

            var canViewPriceByModule = new Dictionary<TransactionModule, bool>
            {
                [TransactionModule.Sales] = CanViewPriceForModule(TransactionModule.Sales),
                [TransactionModule.Purchase] = CanViewPriceForModule(TransactionModule.Purchase),
                [TransactionModule.Inventory] = CanViewPriceForModule(TransactionModule.Inventory),
                [TransactionModule.Transfer] = CanViewPriceForModule(TransactionModule.Transfer)
            };
            ViewBag.CanViewPriceByModule = canViewPriceByModule;
            ViewBag.CanViewCostByModule = new Dictionary<TransactionModule, bool>
            {
                [TransactionModule.Sales] = CanViewCostForModule(TransactionModule.Sales),
                [TransactionModule.Purchase] = CanViewCostForModule(TransactionModule.Purchase),
                [TransactionModule.Inventory] = CanViewCostForModule(TransactionModule.Inventory),
                [TransactionModule.Transfer] = CanViewCostForModule(TransactionModule.Transfer)
            };

            var viewableTypeIds = allowedTypes.Where(t => t.CanView).Select(t => t.Id).ToList();
            if (!viewableTypeIds.Any())
            {
                ViewBag.CurrentPage = 1;
                ViewBag.PageSize = pageSize;
                ViewBag.TotalPages = 1;
                ViewBag.TotalCount = 0;
                ViewBag.PostedCount = 0;
                ViewBag.PendingConversionCount = 0;
                ViewBag.PostedNetTotal = 0m;
                return View(new List<DocumentHeaderDto>());
            }

            // Build SQL-translatable branch-isolated, RBAC-scoped query (no full-table materialization)
            var query = _context.DocumentHeaders
                .AsNoTracking()
                .Where(h => h.BranchId == branchId && viewableTypeIds.Contains(h.TransactionTypeId));

            if (module.HasValue)
            {
                query = query.Where(h => h.TransactionType != null && h.TransactionType.Module == module.Value);
            }
            if (transactionTypeId.HasValue && transactionTypeId.Value > 0)
            {
                query = query.Where(h => h.TransactionTypeId == transactionTypeId.Value);
            }
            if (status.HasValue)
            {
                query = query.Where(h => h.Status == status.Value);
            }
            if (conversionStatus.HasValue)
            {
                query = query.Where(h => h.ConversionStatus == conversionStatus.Value);
            }
            if (currencyId.HasValue && currencyId.Value > 0)
            {
                query = query.Where(h => h.CurrencyId == currencyId.Value);
            }
            if (!string.IsNullOrWhiteSpace(searchTerm))
            {
                var term = searchTerm.Trim();
                var matchingCustomerIds = _context.Customers.AsNoTracking()
                    .Where(c => c.BranchId == branchId && (c.Code.Contains(term) || c.NameAr.Contains(term) || c.NameEn.Contains(term)))
                    .Select(c => c.Id);
                var matchingVendorIds = _context.Vendors.AsNoTracking()
                    .Where(v => v.BranchId == branchId && (v.Code.Contains(term) || v.NameAr.Contains(term) || v.NameEn.Contains(term)))
                    .Select(v => v.Id);

                query = query.Where(h =>
                    h.DocumentNumber.Contains(term) ||
                    (h.ReferenceNumber != null && h.ReferenceNumber.Contains(term)) ||
                    (h.JournalEntryHeader != null && h.JournalEntryHeader.EntryNumber.Contains(term)) ||
                    (h.TransactionType != null && (h.TransactionType.Code.Contains(term) || h.TransactionType.NameAr.Contains(term) || h.TransactionType.NameEn.Contains(term))) ||
                    (h.PartyType == DocumentPartyType.Customer && h.PartyId.HasValue && matchingCustomerIds.Contains(h.PartyId.Value)) ||
                    (h.PartyType == DocumentPartyType.Vendor && h.PartyId.HasValue && matchingVendorIds.Contains(h.PartyId.Value)));
            }

            // SQL-level aggregate metrics for accurate KPI strip across all filtered records
            int totalCount = await query.CountAsync();
            int totalPages = Math.Max(1, (int)Math.Ceiling(totalCount / (double)pageSize));
            if (page > totalPages) page = totalPages;

            int postedCount = await query.CountAsync(h => h.Status == DocumentStatus.Posted);
            int pendingConversionCount = await query.CountAsync(h =>
                h.Status == DocumentStatus.Posted && h.ConversionStatus != DocumentConversionStatus.FullyConverted);

            var priceVisibleModules = canViewPriceByModule.Where(kv => kv.Value).Select(kv => kv.Key).ToList();
            decimal postedNetTotal = priceVisibleModules.Any()
                ? (await query
                    .Where(h => h.Status == DocumentStatus.Posted && h.TransactionType != null && priceVisibleModules.Contains(h.TransactionType.Module))
                    .SumAsync(h => (decimal?)h.TotalAmountNet)) ?? 0m
                : 0m;

            // Fetch ONLY the requested page via SQL OFFSET / FETCH (Skip / Take)
            var pageEntities = await query
                .Include(h => h.TransactionType)
                .Include(h => h.Branch)
                .Include(h => h.Currency)
                .Include(h => h.JournalEntryHeader)
                .OrderByDescending(h => h.DocumentDate)
                .ThenByDescending(h => h.Id)
                .Skip((page - 1) * pageSize)
                .Take(pageSize)
                .ToListAsync();

            var customerIds = pageEntities
                .Where(h => h.PartyType == DocumentPartyType.Customer && h.PartyId.HasValue)
                .Select(h => h.PartyId!.Value)
                .Distinct()
                .ToList();
            var vendorIds = pageEntities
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

            bool isRtl = System.Globalization.CultureInfo.CurrentUICulture.TextInfo.IsRightToLeft;
            var docs = pageEntities.Select(h =>
            {
                string? partyName = null;
                if (h.PartyType == DocumentPartyType.Customer && h.PartyId.HasValue)
                    customersMap.TryGetValue(h.PartyId.Value, out partyName);
                else if (h.PartyType == DocumentPartyType.Vendor && h.PartyId.HasValue)
                    vendorsMap.TryGetValue(h.PartyId.Value, out partyName);

                return new DocumentHeaderDto
                {
                    Id = h.Id,
                    BranchId = h.BranchId,
                    BranchName = h.Branch?.LocalizedName,
                    FiscalYearId = h.FiscalYearId,
                    TransactionTypeId = h.TransactionTypeId,
                    TransactionTypeCode = h.TransactionType?.Code ?? string.Empty,
                    TransactionTypeName = h.TransactionType != null
                        ? (isRtl ? h.TransactionType.NameAr : (!string.IsNullOrWhiteSpace(h.TransactionType.NameEn) ? h.TransactionType.NameEn : h.TransactionType.NameAr))
                        : string.Empty,
                    Module = h.TransactionType?.Module ?? TransactionModule.Sales,
                    BaseNature = h.TransactionType?.BaseNature ?? default,
                    DocumentNumber = h.DocumentNumber,
                    DocumentDate = h.DocumentDate,
                    DueDate = h.DueDate,
                    PartyType = h.PartyType,
                    PartyId = h.PartyId,
                    PartyName = partyName,
                    PaymentMethod = h.PaymentMethod,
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
                    JournalEntryHeaderId = h.JournalEntryHeaderId,
                    JournalEntryNumber = h.JournalEntryHeader?.EntryNumber,
                    ReferenceNumber = h.ReferenceNumber,
                    Notes = h.Notes
                };
            }).ToList();

            ViewBag.CurrentPage = page;
            ViewBag.PageSize = pageSize;
            ViewBag.TotalPages = totalPages;
            ViewBag.TotalCount = totalCount;
            ViewBag.PostedCount = postedCount;
            ViewBag.PendingConversionCount = pendingConversionCount;
            ViewBag.PostedNetTotal = postedNetTotal;

            return View(docs);
        }

        [HttpGet]
        public async Task<IActionResult> Create(int? transactionTypeId, TransactionModule module = TransactionModule.Sales)
        {
            int branchId = _currentUser.BranchId;
            if (branchId <= 0)
            {
                TempData["ErrorMessage"] = "يجب اختيار فرع صالح أولاً لإنشاء المستندات.";
                return RedirectToAction("Index", "Home");
            }

            var allowedTypes = await _ttService.GetAllowedTypesAsync(_currentUser.UserId ?? "", branchId, module);

            if (!allowedTypes.Any())
            {
                TempData["ErrorMessage"] = "ليس لديك صلاحية لإنشاء أي نوع من أنواع الحركات في هذا القسم.";
                return RedirectToAction(nameof(Index), new { module });
            }

            var selectedType = transactionTypeId.HasValue
                ? allowedTypes.FirstOrDefault(t => t.Id == transactionTypeId.Value)
                : allowedTypes.FirstOrDefault();

            if (selectedType == null)
            {
                selectedType = allowedTypes.First();
            }

            ViewBag.AllowedTypes = allowedTypes;
            ViewBag.SelectedType = selectedType;
            ViewBag.Module = module;
            ViewBag.CanViewPrice = CanViewPriceForModule(selectedType.Module);
            ViewBag.CanViewCost = CanViewCostForModule(selectedType.Module);
            ViewBag.CurrentBranchName = _currentUser.BranchName;
            ViewBag.CurrentBranchId = branchId;

            // Customers and Vendors are loaded lazily via /api/Lookup/customer and /api/Lookup/vendor
            ViewBag.Warehouses = await _context.Warehouses
                .AsNoTracking()
                .Where(w => w.IsActive && w.BranchId == branchId)
                .OrderBy(w => w.Code)
                .Select(w => new { w.Id, w.Code, w.LocalizedName })
                .ToListAsync();

            ViewBag.Currencies = await GetCachedCurrenciesAsync();

            ViewBag.CashAccounts = await _context.GLAccounts
                .AsNoTracking()
                .Where(a => a.IsActive && !a.IsGroup &&
                            (a.SubLedgerType == SubLedgerType.Bank || a.Code.StartsWith("1201")) &&
                            (!a.BranchId.HasValue || a.BranchId == branchId))
                .OrderBy(a => a.Code)
                .Select(a => new { a.Id, a.Code, a.LocalizedName })
                .ToListAsync();

            ViewBag.AllowedAdjustments = await _adjustmentService.GetAllowedAdjustmentsByTransactionTypeAsync(selectedType.Id);

            ViewBag.TaxRates = await GetCachedTaxRatesAsync();

            return View(selectedType);
        }

        private async Task<object> GetCachedCurrenciesAsync()
        {
            if (_cache == null)
            {
                return await _context.Currencies
                    .AsNoTracking()
                    .Where(c => c.IsActive)
                    .OrderBy(c => c.Code)
                    .Select(c => new { c.Id, c.Code, c.LocalizedName, c.ExchangeRate })
                    .ToListAsync();
            }

            var isRtl = System.Globalization.CultureInfo.CurrentUICulture.TextInfo.IsRightToLeft;
            return (await _cache.GetOrCreateAsync($"doc_currencies_{(isRtl ? "ar" : "en")}", async entry =>
            {
                entry.AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(5);
                return await _context.Currencies
                    .AsNoTracking()
                    .Where(c => c.IsActive)
                    .OrderBy(c => c.Code)
                    .Select(c => new { c.Id, c.Code, c.LocalizedName, c.ExchangeRate })
                    .ToListAsync();
            }))!;
        }

        private async Task<object> GetCachedTaxRatesAsync()
        {
            if (_cache == null)
            {
                return await _context.TaxRates
                    .AsNoTracking()
                    .Where(t => t.IsActive)
                    .OrderBy(t => t.SortOrder)
                    .ThenBy(t => t.Rate)
                    .Select(t => new { t.Id, t.Code, Name = t.LocalizedName, t.Rate, t.IsDefault })
                    .ToListAsync();
            }

            var isRtl = System.Globalization.CultureInfo.CurrentUICulture.TextInfo.IsRightToLeft;
            return (await _cache.GetOrCreateAsync($"doc_taxrates_{(isRtl ? "ar" : "en")}", async entry =>
            {
                entry.AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(5);
                return await _context.TaxRates
                    .AsNoTracking()
                    .Where(t => t.IsActive)
                    .OrderBy(t => t.SortOrder)
                    .ThenBy(t => t.Rate)
                    .Select(t => new { t.Id, t.Code, Name = t.LocalizedName, t.Rate, t.IsDefault })
                    .ToListAsync();
            }))!;
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission("Sales.SalesInvoice.Add,Purchases.PurchaseInvoice.Add")]
        public async Task<IActionResult> Create([FromBody] DocumentHeaderDto model, [FromQuery] bool postImmediately = true)
        {
            if (model == null)
                return Json(new { success = false, message = "لم يتم استلام أي بيانات للمستند." });

            try
            {
                if (model.BranchId > 0 && !_currentUser.CanAccessBranch(model.BranchId))
                {
                    return Forbid();
                }
                if (_currentUser.BranchId > 0)
                {
                    model.BranchId = _currentUser.BranchId;
                }

                var res = await _docService.CreateDocumentAsync(model, _currentUser.UserId ?? "", true);
                return Json(new
                {
                    success = res.Success,
                    message = res.Message,
                    documentId = res.DocumentId,
                    documentNumber = res.DocumentNumber
                });
            }
            catch (Exception ex)
            {
                return Json(new
                {
                    success = false,
                    message = $"حدث خطأ غير متوقع أثناء معالجة المستند: {ex.InnerException?.Message ?? ex.Message}"
                });
            }
        }

        [HttpGet]
        [HasPermission("Sales.SalesInvoice.View,Purchases.PurchaseInvoice.View,Inventory.Items.View,Inventory.StockTransfer.View,Inventory.StockBalances.View")]
        public async Task<IActionResult> Details(int id)
        {
            var doc = await _docService.GetDocumentByIdAsync(id);
            if (doc == null)
            {
                TempData["ErrorMessage"] = "المستند غير موجود أو تم حذفه.";
                return RedirectToAction(nameof(Index));
            }

            // Single-Active-Branch isolation check
            if ((_currentUser.BranchId > 0 && doc.BranchId != _currentUser.BranchId) || !_currentUser.CanAccessBranch(doc.BranchId))
            {
                return Forbid();
            }

            // Module-level RBAC check
            var docModule = await _context.TransactionTypes.AsNoTracking()
                .Where(t => t.Id == doc.TransactionTypeId)
                .Select(t => (TransactionModule?)t.Module)
                .FirstOrDefaultAsync();
            if (docModule.HasValue && !CanViewDocumentModule(docModule.Value))
            {
                return Forbid();
            }

            // TransactionType View permission check
            bool canView = await _ttService.HasPermissionAsync(_currentUser.UserId ?? "", doc.TransactionTypeId, "view");
            if (!canView)
            {
                return Forbid();
            }

            bool canCreateSameType = await _ttService.HasPermissionAsync(_currentUser.UserId ?? "", doc.TransactionTypeId, "create");
            ViewBag.CanCreateSameType = canCreateSameType;
            ViewBag.DocumentModule = docModule;

            // Quick Full Return eligibility check (Invoice -> Return conversion + dedicated permission)
            ViewBag.CanQuickFullReturn = false;
            if (doc.Status == DocumentStatus.Posted &&
                doc.ConversionStatus != DocumentConversionStatus.FullyConverted &&
                _currentUser.HasPermission("Documents.Invoice.QuickFullReturn"))
            {
                var docTT = await _context.TransactionTypes.AsNoTracking().FirstOrDefaultAsync(t => t.Id == doc.TransactionTypeId);
                if (docTT != null && docTT.BaseNature == DocumentBaseNature.Invoice)
                {
                    var allowedTargets = await _conversionService.GetAllowedTargetTypesAsync(doc.TransactionTypeId);
                    var explicitReturnTarget = allowedTargets.FirstOrDefault(t => t.BaseNature == DocumentBaseNature.Return);

                    // Get all active Return transaction types in the same module allowed for the user in this branch
                    var allowedModuleTypes = await _ttService.GetAllowedTypesAsync(_currentUser.UserId ?? "", doc.BranchId, docTT.Module);
                    var allowedReturnTypes = allowedModuleTypes
                        .Where(t => t.BaseNature == DocumentBaseNature.Return && (t.CanCreate || t.CanConvert || t.CanView))
                        .OrderBy(t => t.Id)
                        .Select(t => new { t.Id, t.Code, t.LocalizedName })
                        .ToList();

                    if (!allowedReturnTypes.Any())
                    {
                        allowedReturnTypes = await _context.TransactionTypes
                            .AsNoTracking()
                            .Where(t => t.IsActive && t.Module == docTT.Module && t.BaseNature == DocumentBaseNature.Return)
                            .OrderBy(t => t.Id)
                            .Select(t => new { t.Id, t.Code, t.LocalizedName })
                            .ToListAsync();
                    }

                    if (allowedReturnTypes.Any() && doc.Lines != null && doc.Lines.Any(l => l.RemainingQuantity > 0))
                    {
                        var (isOrigPeriodOpen, _) = await _fiscalPeriodService.ValidateDatePeriodAsync(doc.DocumentDate);
                        var resolvedReturnDate = isOrigPeriodOpen ? doc.DocumentDate : DateTime.Today;

                        // Active Fiscal Year date bounds
                        FiscalYear? activeFy = null;
                        if (_currentUser.FiscalYearId > 0)
                        {
                            activeFy = await _context.FiscalYears.AsNoTracking().FirstOrDefaultAsync(f => f.Id == _currentUser.FiscalYearId);
                        }
                        activeFy ??= await _context.FiscalYears.AsNoTracking().FirstOrDefaultAsync(f => f.IsActive && !f.IsClosed);

                        ViewBag.CanQuickFullReturn = true;
                        ViewBag.QuickReturnTypes = allowedReturnTypes;
                        ViewBag.QuickReturnDefaultTypeId = explicitReturnTarget?.Id ?? allowedReturnTypes.First().Id;
                        ViewBag.QuickReturnDate = resolvedReturnDate.ToString("yyyy-MM-dd");
                        ViewBag.QuickReturnUsedTodayFallback = !isOrigPeriodOpen;
                        ViewBag.QuickReturnMinDate = activeFy?.StartDate.ToString("yyyy-MM-dd") ?? "";
                        ViewBag.QuickReturnMaxDate = activeFy?.EndDate.ToString("yyyy-MM-dd") ?? "";
                        ViewBag.QuickReturnFiscalYearName = activeFy?.Name ?? activeFy?.Year ?? "";
                    }
                }
            }

            // Load linked Import Shipments & Landed Cost Journal Entries (direct on PO/GR, or via source GR when viewing Purchase Invoice)
            var sourceDocIds = await _context.DocumentConversionLinks.AsNoTracking()
                .Where(l => l.TargetDocumentId == id)
                .Select(l => l.SourceDocumentId)
                .ToListAsync();
            var docAndSourceIds = new List<int> { id };
            docAndSourceIds.AddRange(sourceDocIds);

            var linkedShipmentsEntities = await _context.ImportShipments
                .AsNoTracking()
                .Include(s => s.Allocations).ThenInclude(a => a.CapitalizationJournalEntry!).ThenInclude(j => j.Lines).ThenInclude(jl => jl.Account)
                .Include(s => s.Allocations).ThenInclude(a => a.CapitalizationJournalEntry!).ThenInclude(j => j.Lines).ThenInclude(jl => jl.Currency)
                .Where(s => s.BranchId == doc.BranchId &&
                            (s.Receipts.Any(r => docAndSourceIds.Contains(r.ReceiptDocumentId)) ||
                             s.PurchaseOrders.Any(p => docAndSourceIds.Contains(p.PurchaseOrderId))))
                .ToListAsync();

            var linkedShipmentsList = linkedShipmentsEntities.Select(s =>
            {
                var curAlloc = s.Allocations
                    .Where(a => a.IsCurrent && a.IsApproved && !a.IsReversed)
                    .OrderByDescending(a => a.RevisionNumber)
                    .FirstOrDefault();
                var je = curAlloc?.CapitalizationJournalEntry;
                return new ERP.Application.DTOs.LandedCost.LinkedShipmentCostInfoDto
                {
                    ShipmentId = s.Id,
                    ShipmentNumber = s.ShipmentNumber,
                    AllocationNumber = curAlloc?.AllocationNumber,
                    RevisionNumber = curAlloc?.RevisionNumber ?? 0,
                    TotalAllocatedLocal = curAlloc?.TotalAllocatedLocal ?? 0m,
                    JournalEntryId = curAlloc?.CapitalizationJournalEntryId,
                    JournalEntryNumber = je?.EntryNumber,
                    JournalLines = je?.Lines.OrderBy(l => l.LineNumber).Select(l => new ERP.Application.DTOs.LandedCost.LinkedShipmentJournalLineDto
                    {
                        LineNumber = l.LineNumber,
                        AccountCode = l.Account?.Code ?? "",
                        AccountName = l.Account?.LocalizedName ?? "",
                        DebitLocal = l.DebitLocal,
                        CreditLocal = l.CreditLocal,
                        DebitForeign = l.DebitForeign,
                        CreditForeign = l.CreditForeign,
                        CurrencyCode = l.Currency?.Code ?? "EGP",
                        Description = l.Description
                    }).ToList() ?? new()
                };
            }).ToList();
            ViewBag.LinkedShipments = linkedShipmentsList;
            ViewBag.CanViewPrice = !docModule.HasValue || CanViewPriceForModule(docModule.Value);
            ViewBag.CanViewCost = !docModule.HasValue || CanViewCostForModule(docModule.Value);

            // Load document creator info for print footer (registration user & timestamp) and driver phone for print header
            var docAuditInfo = await _context.DocumentHeaders.AsNoTracking()
                .Where(d => d.Id == id)
                .Select(d => new
                {
                    d.CreatedByUserId,
                    d.CreatedAt,
                    DriverPhone = d.Driver != null ? d.Driver.Phone : null
                })
                .FirstOrDefaultAsync();
            if (docAuditInfo != null)
            {
                string? creatorName = docAuditInfo.CreatedByUserId;
                if (!string.IsNullOrWhiteSpace(docAuditInfo.CreatedByUserId))
                {
                    var u = await _context.Users.AsNoTracking()
                        .Where(x => x.Id == docAuditInfo.CreatedByUserId || x.UserName == docAuditInfo.CreatedByUserId)
                        .Select(x => new { x.FullNameAr, x.FullName, x.UserName })
                        .FirstOrDefaultAsync();
                    if (u != null)
                    {
                        creatorName = !string.IsNullOrWhiteSpace(u.FullNameAr)
                            ? u.FullNameAr
                            : (!string.IsNullOrWhiteSpace(u.FullName) ? u.FullName : u.UserName);
                    }
                }
                ViewBag.DocumentCreatedBy = creatorName;
                ViewBag.DocumentCreatedAt = docAuditInfo.CreatedAt;
                ViewBag.DriverPhone = docAuditInfo.DriverPhone;
            }

            // Load rich Party (Customer / Vendor) details for flexible print templates
            if (doc.PartyId.HasValue && doc.PartyId.Value > 0)
            {
                if (doc.PartyType == DocumentPartyType.Customer)
                {
                    var cust = await _context.Customers.AsNoTracking()
                        .Include(c => c.City)
                        .Include(c => c.Governorate)
                        .Include(c => c.Salesman)
                        .Include(c => c.CustomerCategory)
                        .FirstOrDefaultAsync(c => c.Id == doc.PartyId.Value && c.BranchId == doc.BranchId);
                    if (cust != null)
                    {
                        var addrParts = new[] { cust.Address, cust.City?.LocalizedName, cust.Governorate?.LocalizedName }
                            .Where(s => !string.IsNullOrWhiteSpace(s));
                        var phoneParts = new[] { cust.Phone, cust.Mobile, cust.Mobile2 }
                            .Where(s => !string.IsNullOrWhiteSpace(s)).Distinct();
                        ViewBag.PrintPartyInfo = new ERP.Application.DTOs.Printing.PrintPartyInfoDto
                        {
                            PartyType = "Customer",
                            SectionTitle = "بيانات العميل",
                            Code = cust.Code,
                            Name = cust.LocalizedName,
                            Phone = string.Join(" / ", phoneParts),
                            Address = string.Join(" - ", addrParts),
                            TaxNumber = cust.TaxNumber,
                            CommercialRegister = cust.CommercialRegister,
                            Email = cust.Email,
                            SalesmanName = cust.Salesman?.LocalizedName,
                            CategoryName = cust.CustomerCategory?.LocalizedName,
                            Notes = cust.Notes
                        };
                    }
                }
                else if (doc.PartyType == DocumentPartyType.Vendor)
                {
                    var vend = await _context.Vendors.AsNoTracking()
                        .Include(v => v.City)
                        .Include(v => v.Governorate)
                        .Include(v => v.VendorCategory)
                        .FirstOrDefaultAsync(v => v.Id == doc.PartyId.Value && v.BranchId == doc.BranchId);
                    if (vend != null)
                    {
                        var addrParts = new[] { vend.Address, vend.City?.LocalizedName, vend.Governorate?.LocalizedName }
                            .Where(s => !string.IsNullOrWhiteSpace(s));
                        var phoneParts = new[] { vend.Phone, vend.Mobile, vend.Mobile2 }
                            .Where(s => !string.IsNullOrWhiteSpace(s)).Distinct();
                        ViewBag.PrintPartyInfo = new ERP.Application.DTOs.Printing.PrintPartyInfoDto
                        {
                            PartyType = "Vendor",
                            SectionTitle = "بيانات المورد",
                            Code = vend.Code,
                            Name = vend.LocalizedName,
                            Phone = string.Join(" / ", phoneParts),
                            Address = string.Join(" - ", addrParts),
                            TaxNumber = vend.TaxNumber,
                            CommercialRegister = vend.CommercialRegister,
                            Email = vend.Email,
                            CategoryName = vend.VendorCategory?.LocalizedName,
                            Notes = vend.Notes
                        };
                    }
                }
            }

            return View(doc);
        }

        [HttpGet]
        public async Task<IActionResult> Edit(int id)
        {
            var doc = await _docService.GetDocumentByIdAsync(id);
            if (doc == null)
            {
                TempData["ErrorMessage"] = "المستند غير موجود أو تم حذفه.";
                return RedirectToAction(nameof(Index));
            }

            // Single-Active-Branch isolation check
            if ((_currentUser.BranchId > 0 && doc.BranchId != _currentUser.BranchId) || !_currentUser.CanAccessBranch(doc.BranchId))
            {
                return Forbid();
            }

            // 1. Fiscal period & year validation strictly on DocumentDate
            var (isAllowed, periodError) = await _fiscalPeriodService.ValidateDatePeriodAsync(doc.DocumentDate);
            if (!isAllowed)
            {
                TempData["ErrorMessage"] = periodError;
                return RedirectToAction(nameof(Details), new { id });
            }

            // 2. Permission check
            bool canEdit = await _ttService.HasPermissionAsync(_currentUser.UserId ?? "", doc.TransactionTypeId, "edit");
            if (!canEdit)
            {
                TempData["ErrorMessage"] = "ليس لديك صلاحية لتعديل هذا المستند.";
                return RedirectToAction(nameof(Details), new { id });
            }

            int branchId = doc.BranchId;
            var targetTT = await _ttService.GetByIdAsync(doc.TransactionTypeId, _currentUser.UserId ?? "");
            if (targetTT == null) return NotFound();

            bool canCreateSameType = await _ttService.HasPermissionAsync(_currentUser.UserId ?? "", doc.TransactionTypeId, "create");
            ViewBag.CanCreateSameType = canCreateSameType;

            ViewBag.SelectedType = targetTT;
            ViewBag.Module = targetTT.Module;
            ViewBag.CurrentBranchName = doc.BranchName ?? _currentUser.BranchName;
            ViewBag.CurrentBranchId = branchId;
            ViewBag.ExistingDocument = doc;

            // Preload Customers, Vendors, Warehouses, Currencies, Cash Accounts, Adjustments
            ViewBag.Customers = await _context.Customers
                .AsNoTracking()
                .Where(c => c.IsActive && (branchId == 0 || c.BranchId == branchId))
                .OrderBy(c => c.Code)
                .Select(c => new { 
                    c.Id, 
                    c.Code, 
                    c.LocalizedName, 
                    c.CurrencyId,
                    CurrencyCode = c.Currency != null ? c.Currency.Code : null,
                    CurrencyName = c.Currency != null ? c.Currency.NameAr : null,
                    c.TaxRateId,
                    TaxRate = c.TaxRate != null ? c.TaxRate.Rate : 0m,
                    Phone = c.Phone ?? c.Mobile,
                    c.TaxNumber
                })
                .ToListAsync();

            ViewBag.Vendors = await _context.Vendors
                .AsNoTracking()
                .Where(v => v.IsActive && (branchId == 0 || v.BranchId == branchId))
                .OrderBy(v => v.Code)
                .Select(v => new { 
                    v.Id, 
                    v.Code, 
                    v.LocalizedName, 
                    v.CurrencyId,
                    CurrencyCode = v.Currency != null ? v.Currency.Code : null,
                    CurrencyName = v.Currency != null ? v.Currency.NameAr : null,
                    v.TaxRateId,
                    TaxRate = v.TaxRate != null ? v.TaxRate.Rate : 0m,
                    Phone = v.Phone ?? v.Mobile,
                    v.TaxNumber
                })
                .ToListAsync();

            ViewBag.Warehouses = await _context.Warehouses
                .AsNoTracking()
                .Where(w => w.IsActive && w.BranchId == branchId)
                .OrderBy(w => w.Code)
                .Select(w => new { w.Id, w.Code, w.LocalizedName })
                .ToListAsync();

            ViewBag.Currencies = await GetCachedCurrenciesAsync();

            ViewBag.CashAccounts = await _context.GLAccounts
                .AsNoTracking()
                .Where(a => a.IsActive && !a.IsGroup &&
                            (a.SubLedgerType == SubLedgerType.Bank || a.Code.StartsWith("1201")) &&
                            (!a.BranchId.HasValue || a.BranchId == branchId))
                .OrderBy(a => a.Code)
                .Select(a => new { a.Id, a.Code, a.LocalizedName })
                .ToListAsync();

            ViewBag.AllowedAdjustments = await _adjustmentService.GetAllowedAdjustmentsByTransactionTypeAsync(targetTT.Id);

            ViewBag.TaxRates = await _context.TaxRates
                .AsNoTracking()
                .Where(t => t.IsActive)
                .OrderBy(t => t.SortOrder)
                .ThenBy(t => t.Rate)
                .Select(t => new { t.Id, t.Code, Name = t.LocalizedName, t.Rate, t.IsDefault })
                .ToListAsync();

            ViewBag.CanViewPrice = CanViewPriceForModule(targetTT.Module);
            ViewBag.CanViewCost = CanViewCostForModule(targetTT.Module);

            return View(targetTT);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission("Sales.SalesInvoice.Edit,Purchases.PurchaseInvoice.Edit")]
        public async Task<IActionResult> Edit(int id, [FromBody] DocumentHeaderDto model)
        {
            if (model == null)
                return Json(new { success = false, message = "لم يتم استلام أي بيانات للمستند." });

            try
            {
                model.Id = id;
                if (model.BranchId > 0 && !_currentUser.CanAccessBranch(model.BranchId))
                {
                    return Forbid();
                }
                if (_currentUser.BranchId > 0)
                {
                    model.BranchId = _currentUser.BranchId;
                }

                var res = await _docService.UpdateDocumentAsync(model, _currentUser.UserId ?? "");
                return Json(new
                {
                    success = res.Success,
                    message = res.Message,
                    documentId = id
                });
            }
            catch (Exception ex)
            {
                return Json(new
                {
                    success = false,
                    message = $"حدث خطأ غير متوقع أثناء تعديل المستند: {ex.InnerException?.Message ?? ex.Message}"
                });
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission("Sales.SalesInvoice.Post,Purchases.PurchaseInvoice.Post")]
        public async Task<IActionResult> Post(int id)
        {
            var res = await _docService.PostDocumentAsync(id, _currentUser.UserId ?? "");
            return Json(new { success = res.Success, message = res.Message, journalEntryId = res.JournalEntryId });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission("Sales.SalesInvoice.Post,Purchases.PurchaseInvoice.Post,Sales.SalesInvoice.Edit,Purchases.PurchaseInvoice.Edit")]
        public async Task<IActionResult> Unpost(int id)
        {
            var res = await _docService.UnpostDocumentAsync(id, _currentUser.UserId ?? "");
            return Json(new { success = res.Success, message = res.Message });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission("Sales.SalesInvoice.Delete,Purchases.PurchaseInvoice.Delete")]
        public async Task<IActionResult> Delete(int id)
        {
            var res = await _docService.DeleteDocumentAsync(id, _currentUser.UserId ?? "");
            return Json(new { success = res.Success, message = res.Message });
        }

        // ─── Document Conversion APIs ──────────────────────────────────────────

        [HttpGet]
        public async Task<IActionResult> Convert(int? targetTransactionTypeId, int? sourceId)
        {
            int branchId = _currentUser.BranchId;

            if ((!targetTransactionTypeId.HasValue || targetTransactionTypeId.Value <= 0) && sourceId.HasValue && sourceId.Value > 0)
            {
                var doc = await _context.DocumentHeaders.AsNoTracking().FirstOrDefaultAsync(d => d.Id == sourceId.Value);
                if (doc != null)
                {
                    var targets = await _conversionService.GetAllowedTargetTypesAsync(doc.TransactionTypeId);
                    if (targets.Any())
                    {
                        targetTransactionTypeId = targets.First().Id;
                    }
                }
            }

            if (!targetTransactionTypeId.HasValue || targetTransactionTypeId.Value <= 0)
            {
                TempData["ErrorMessage"] = "يرجى تحديد نوع المستند المستهدف للتحويل.";
                return RedirectToAction(nameof(Index));
            }

            var targetTT = await _ttService.GetByIdAsync(targetTransactionTypeId.Value, _currentUser.UserId ?? "");
            if (targetTT == null) return NotFound();

            if (!await _ttService.HasPermissionAsync(_currentUser.UserId ?? "", targetTransactionTypeId.Value, "convert") &&
                !await _ttService.HasPermissionAsync(_currentUser.UserId ?? "", targetTransactionTypeId.Value, "create"))
            {
                return Forbid();
            }

            ViewBag.TargetType = targetTT;
            ViewBag.PreSelectedSourceId = sourceId;
            ViewBag.CanViewPrice = CanViewPriceForModule(targetTT.Module);
            ViewBag.CanViewCost = CanViewCostForModule(targetTT.Module);
            ViewBag.Warehouses = await _context.Warehouses
                .Where(w => w.IsActive && w.BranchId == branchId)
                .OrderBy(w => w.Code)
                .Select(w => new { w.Id, w.Code, w.LocalizedName })
                .ToListAsync();
            var sources = await _conversionService.GetAvailableSourceDocumentsAsync(targetTransactionTypeId.Value, branchId);
            return View(sources);
        }

        [HttpGet]
        [HasPermission("Sales.SalesInvoice.View,Purchases.PurchaseInvoice.View,Inventory.Items.View,Inventory.StockTransfer.View")]
        public async Task<IActionResult> GetAllowedTargetsApi(int sourceDocumentId)
        {
            var doc = await _context.DocumentHeaders.AsNoTracking().FirstOrDefaultAsync(d => d.Id == sourceDocumentId);
            if (doc == null) return Json(new { success = false, message = "المستند غير موجود." });

            var targets = await _conversionService.GetAllowedTargetTypesAsync(doc.TransactionTypeId);
            return Json(new { success = true, targets });
        }

        [HttpGet]
        public async Task<IActionResult> GetAvailableSourcesApi(int targetTransactionTypeId, int? partyId)
        {
            if (!await _ttService.HasPermissionAsync(_currentUser.UserId ?? "", targetTransactionTypeId, "convert") &&
                !await _ttService.HasPermissionAsync(_currentUser.UserId ?? "", targetTransactionTypeId, "create"))
            {
                return Forbid();
            }

            int branchId = _currentUser.BranchId;
            var sources = await _conversionService.GetAvailableSourceDocumentsAsync(targetTransactionTypeId, branchId, partyId);
            return Json(new { success = true, data = sources });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission("Documents.Invoice.QuickFullReturn")]
        public async Task<IActionResult> QuickFullReturn(
            int id,
            [FromForm] int? targetTransactionTypeId = null,
            [FromForm] DateTime? returnDate = null,
            [FromForm] string? notes = null)
        {
            var doc = await _context.DocumentHeaders
                .Include(h => h.TransactionType)
                .Include(h => h.Lines)
                    .ThenInclude(l => l.Item)
                .Include(h => h.Lines)
                    .ThenInclude(l => l.Serials)
                        .ThenInclude(s => s.ItemSerialNumber)
                .FirstOrDefaultAsync(h => h.Id == id);

            if (doc == null)
                return Json(new { success = false, message = "الفاتورة غير موجودة." });

            // Single-Active-Branch isolation check
            if ((_currentUser.BranchId > 0 && doc.BranchId != _currentUser.BranchId) || !_currentUser.CanAccessBranch(doc.BranchId))
                return Json(new { success = false, message = "غير مصرح لك بالتعامل مع مستندات فرع آخر." });

            if (doc.Status != DocumentStatus.Posted)
                return Json(new { success = false, message = "لا يمكن عمل مرتجع كامل إلا لفاتورة مرحلة (Posted)." });

            if (doc.ConversionStatus == DocumentConversionStatus.FullyConverted)
                return Json(new { success = false, message = "تم إرجاع هذه الفاتورة بالكامل مسبقاً." });

            if (doc.TransactionType == null || doc.TransactionType.BaseNature != DocumentBaseNature.Invoice)
                return Json(new { success = false, message = "هذا الإجراء متاح لحركات الفواتير فقط." });

            int? returnTargetId = targetTransactionTypeId;
            if (returnTargetId.HasValue && returnTargetId.Value > 0)
            {
                var chosenType = await _context.TransactionTypes
                    .AsNoTracking()
                    .FirstOrDefaultAsync(t => t.Id == returnTargetId.Value && t.IsActive);

                if (chosenType == null || chosenType.Module != doc.TransactionType.Module || chosenType.BaseNature != DocumentBaseNature.Return)
                {
                    return Json(new { success = false, message = "نوع حركة المرتجع المختار غير صالح لهذه الفاتورة." });
                }
            }
            else
            {
                var allowedTargets = await _conversionService.GetAllowedTargetTypesAsync(doc.TransactionTypeId);
                returnTargetId = allowedTargets.FirstOrDefault(t => t.BaseNature == DocumentBaseNature.Return)?.Id;

                if (!returnTargetId.HasValue)
                {
                    returnTargetId = await _context.TransactionTypes
                        .AsNoTracking()
                        .Where(t => t.IsActive && t.Module == doc.TransactionType.Module && t.BaseNature == DocumentBaseNature.Return)
                        .OrderBy(t => t.Id)
                        .Select(t => (int?)t.Id)
                        .FirstOrDefaultAsync();
                }
            }

            if (!returnTargetId.HasValue)
                return Json(new { success = false, message = "لا يوجد نوع حركة مرتجع نشط لهذا القسم في إعدادات أنواع الحركات." });

            // Determine Return Date: user-provided date, or original date if open, else today
            DateTime effectiveReturnDate;
            bool usedTodayFallback = false;
            if (returnDate.HasValue)
            {
                effectiveReturnDate = returnDate.Value.Date;
            }
            else
            {
                var (isOrigPeriodOpen, _) = await _fiscalPeriodService.ValidateDatePeriodAsync(doc.DocumentDate);
                effectiveReturnDate = isOrigPeriodOpen ? doc.DocumentDate : DateTime.Today;
                usedTodayFallback = !isOrigPeriodOpen;
            }

            // Validate against active Fiscal Year
            if (_currentUser.FiscalYearId > 0)
            {
                var activeFy = await _context.FiscalYears.AsNoTracking().FirstOrDefaultAsync(f => f.Id == _currentUser.FiscalYearId);
                if (activeFy != null && (effectiveReturnDate < activeFy.StartDate.Date || effectiveReturnDate > activeFy.EndDate.Date))
                {
                    return Json(new { success = false, message = $"تاريخ المرتجع ({effectiveReturnDate:yyyy-MM-dd}) يقع خارج نطاق السنة المالية النشطة ({activeFy.StartDate:yyyy-MM-dd} إلى {activeFy.EndDate:yyyy-MM-dd})." });
                }
            }

            // Validate open Fiscal Period for effectiveReturnDate
            var (isTargetPeriodOpen, targetPeriodErr) = await _fiscalPeriodService.ValidateDatePeriodAsync(effectiveReturnDate);
            if (!isTargetPeriodOpen)
                return Json(new { success = false, message = targetPeriodErr ?? $"الفترة المالية للتاريخ ({effectiveReturnDate:yyyy-MM-dd}) مغلقة ولا يمكن تسجيل المرتجع فيها." });

            var remainingLines = doc.Lines.Where(l => l.RemainingQuantity > 0).ToList();
            if (!remainingLines.Any())
                return Json(new { success = false, message = "لا توجد كميات متبقية قابلة للإرجاع في هذه الفاتورة." });

            // Exclude any serials already returned in previous partial returns for this invoice
            var remainingLineIds = remainingLines.Select(l => l.Id).ToList();
            var priorReturnedTargetLineIds = await _context.DocumentLineLinks
                .AsNoTracking()
                .Where(ll => remainingLineIds.Contains(ll.SourceDocumentLineId))
                .Select(ll => ll.TargetDocumentLineId)
                .ToListAsync();

            var alreadyReturnedSerials = priorReturnedTargetLineIds.Any()
                ? (await _context.DocumentLineSerials
                    .AsNoTracking()
                    .Include(s => s.ItemSerialNumber)
                    .Where(s => priorReturnedTargetLineIds.Contains(s.DocumentLineId) && s.ItemSerialNumber != null)
                    .Select(s => s.ItemSerialNumber!.SerialNumber)
                    .ToListAsync()).ToHashSet(StringComparer.OrdinalIgnoreCase)
                : new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            var selectedLines = new List<ConvertDocumentLineSelectionDto>();
            foreach (var l in remainingLines)
            {
                var serials = new List<string>();
                if (l.Item != null && l.Item.TrackingType == ItemTrackingType.SerialNumber && l.Serials != null)
                {
                    serials = l.Serials
                        .Where(s => s.ItemSerialNumber != null && !alreadyReturnedSerials.Contains(s.ItemSerialNumber.SerialNumber))
                        .Select(s => s.ItemSerialNumber!.SerialNumber)
                        .Take((int)Math.Ceiling(l.RemainingQuantity))
                        .ToList();
                }

                selectedLines.Add(new ConvertDocumentLineSelectionDto
                {
                    SourceDocumentLineId = l.Id,
                    QuantityToConvert = l.RemainingQuantity,
                    SerialNumbers = serials
                });
            }

            try
            {
                string finalNotes = !string.IsNullOrWhiteSpace(notes)
                    ? notes.Trim()
                    : ($"مرتجع كامل للفاتورة رقم {doc.DocumentNumber}" + (usedTodayFallback ? $" (الفترة الأصلية مغلقة — بتاريخ {effectiveReturnDate:yyyy-MM-dd})" : ""));

                var req = new ConvertDocumentRequestDto
                {
                    TargetTransactionTypeId = returnTargetId.Value,
                    DocumentDate = effectiveReturnDate,
                    WarehouseId = doc.WarehouseId,
                    Notes = finalNotes,
                    SelectedLines = selectedLines
                };

                var res = await _conversionService.ConvertDocumentsAsync(req, _currentUser.UserId ?? "", doc.BranchId);
                return Json(new
                {
                    success = res.Success,
                    message = res.Success
                        ? $"تم إنشاء وترحيل المرتجع الكامل ({res.DocumentNumber}) بالقيد المحاسبي بتاريخ {effectiveReturnDate:yyyy-MM-dd} بنجاح."
                        : res.Message,
                    newDocumentId = res.NewDocumentId,
                    documentNumber = res.DocumentNumber
                });
            }
            catch (Exception ex)
            {
                return Json(new { success = false, message = $"حدث خطأ أثناء تنفيذ المرتجع الكامل: {ex.Message}" });
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Convert([FromBody] ConvertDocumentRequestDto request)
        {
            if (request == null)
            {
                return Json(new { success = false, message = "لم يتم استلام بيانات التحويل." });
            }

            try
            {
                int branchId = _currentUser.BranchId;
                var res = await _conversionService.ConvertDocumentsAsync(request, _currentUser.UserId ?? "", branchId);
                return Json(new
                {
                    success = res.Success,
                    message = res.Message,
                    newDocumentId = res.NewDocumentId,
                    documentNumber = res.DocumentNumber
                });
            }
            catch (Exception ex)
            {
                return Json(new
                {
                    success = false,
                    message = $"حدث خطأ أثناء تحويل المستند: {ex.Message}"
                });
            }
        }

        [HttpGet]
        [HasPermission("Sales.SalesInvoice.View,Purchases.PurchaseInvoice.View,Inventory.Items.View,Inventory.StockTransfer.View,Inventory.StockBalances.View")]
        public async Task<IActionResult> RelationshipMap(int? id, string? documentNumber)
        {
            int branchId = _currentUser.BranchId;
            int? targetDocId = id;

            if ((!targetDocId.HasValue || targetDocId.Value <= 0) && !string.IsNullOrWhiteSpace(documentNumber))
            {
                var term = documentNumber.Trim();
                var docQuery = _context.DocumentHeaders.IgnoreQueryFilters().AsNoTracking()
                    .Where(d => d.DocumentNumber == term);
                if (branchId > 0)
                {
                    docQuery = docQuery.Where(d => d.BranchId == branchId);
                }
                targetDocId = await docQuery.Select(d => (int?)d.Id).FirstOrDefaultAsync();
                if (!targetDocId.HasValue)
                {
                    ViewBag.NotFoundMessage = $"لم يتم العثور على مستند برقم ({term}).";
                }
            }

            ViewBag.SearchDocumentNumber = documentNumber;

            if (!targetDocId.HasValue || targetDocId.Value <= 0)
            {
                return View(null);
            }

            var rootTtInfo = await _context.DocumentHeaders.IgnoreQueryFilters().AsNoTracking()
                .Where(d => d.Id == targetDocId.Value)
                .Select(d => new
                {
                    d.TransactionTypeId,
                    Module = d.TransactionType != null ? (TransactionModule?)d.TransactionType.Module : null
                })
                .FirstOrDefaultAsync();
            if (rootTtInfo != null &&
                ((rootTtInfo.Module.HasValue && !CanViewDocumentModule(rootTtInfo.Module.Value)) ||
                 !await _ttService.HasPermissionAsync(_currentUser.UserId ?? "", rootTtInfo.TransactionTypeId, "view")))
            {
                ViewBag.NotFoundMessage = "المستند غير موجود أو ليس لديك صلاحية لعرضه.";
                return View(null);
            }

            var map = await _conversionService.GetDocumentRelationshipMapAsync(
                targetDocId.Value,
                _currentUser.UserId ?? "",
                branchId,
                _currentUser.HasAllBranches);

            if (map == null)
            {
                ViewBag.NotFoundMessage = "المستند غير موجود أو ليس لديك صلاحية لعرضه.";
                return View(null);
            }

            return View(map);
        }

        // ─── Serial Number Lookups ───────────────────────────────────────────

        [HttpGet]
        [HasPermission("Sales.SalesInvoice.View,Purchases.PurchaseInvoice.View,Inventory.Items.View,Inventory.StockTransfer.View")]
        public async Task<IActionResult> GetAvailableSerialsApi(int itemId, int warehouseId)
        {
            int branchId = _currentUser.BranchId;
            var serials = await _serialService.GetAvailableSerialsAsync(itemId, warehouseId, branchId);
            return Json(new { success = true, data = serials });
        }

        [HttpGet]
        [HasPermission("Sales.SalesInvoice.View,Purchases.PurchaseInvoice.View,Inventory.Items.View,Inventory.StockTransfer.View")]
        public async Task<IActionResult> GetAvailableSerialsPagedApi(
            int itemId,
            int warehouseId,
            string? search = null,
            int page = 1,
            int pageSize = 50,
            int? excludeDocumentId = null)
        {
            int branchId = _currentUser.BranchId;
            var paged = await _serialService.GetAvailableSerialsPagedAsync(new AvailableSerialsQueryDto
            {
                ItemId = itemId,
                WarehouseId = warehouseId,
                BranchId = branchId,
                Search = search,
                PageNumber = page,
                PageSize = pageSize,
                ExcludeDocumentId = excludeDocumentId
            });
            return Json(new { success = true, data = paged });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission("Sales.SalesInvoice.Add,Sales.SalesInvoice.Edit,Purchases.PurchaseInvoice.Add,Purchases.PurchaseInvoice.Edit")]
        public async Task<IActionResult> ValidateSerialsBatchApi([FromBody] SerialBatchValidationRequestDto req)
        {
            req ??= new SerialBatchValidationRequestDto();
            if (req.BranchId > 0 && !_currentUser.CanAccessBranch(req.BranchId))
            {
                return Forbid();
            }
            req.BranchId = _currentUser.BranchId > 0 ? _currentUser.BranchId : req.BranchId;
            var res = await _serialService.ValidateBatchForReceiveAsync(req);
            return Json(new { success = true, data = res });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission("Sales.SalesInvoice.Add,Sales.SalesInvoice.Edit,Purchases.PurchaseInvoice.Add,Purchases.PurchaseInvoice.Edit")]
        public async Task<IActionResult> ValidateSerialForIssueApi([FromBody] SerialValidationRequestDto req)
        {
            int branchId = _currentUser.BranchId;
            var val = await _serialService.ValidateSerialForIssueAsync(req.ItemId, req.WarehouseId, branchId, req.SerialNumber);
            return Json(new { success = val.IsValid, message = val.Message, serialId = val.SerialId });
        }

        // ─── Document Adjustments API ─────────────────────────────────────────

        [HttpGet]
        [HasPermission("Sales.SalesInvoice.View,Purchases.PurchaseInvoice.View,Inventory.Items.View,Inventory.StockTransfer.View")]
        public async Task<IActionResult> GetAllowedAdjustmentsApi(int transactionTypeId)
        {
            var adjustments = await _adjustmentService.GetAllowedAdjustmentsByTransactionTypeAsync(transactionTypeId);
            return Json(new { success = true, data = adjustments });
        }

        // ─── Inventory Availability API ────────────────────────────────────────

        [HttpGet]
        [HasPermission("Sales.SalesInvoice.View,Purchases.PurchaseInvoice.View,Inventory.Items.View,Inventory.StockTransfer.View")]
        public async Task<IActionResult> CheckAvailabilityApi(int itemId, int? warehouseId, int? unitId = null, decimal quantity = 1m, int? excludeDocumentId = null)
        {
            int branchId = _currentUser.BranchId;
            var avail = await _availabilityService.GetAvailabilityAsync(
                itemId, branchId, warehouseId, unitId, quantity, excludeDocumentId);
            return Json(new { success = true, data = avail });
        }
    }
}
