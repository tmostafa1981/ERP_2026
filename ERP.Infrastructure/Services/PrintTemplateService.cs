using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using ERP.Application.DTOs.Printing;
using ERP.Application.Interfaces;
using ERP.Application.Models;
using ERP.Domain.Entities;
using ERP.Domain.Enums;
using ERP.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace ERP.Infrastructure.Services
{
    public class PrintTemplateService : IPrintTemplateService
    {
        private readonly ErpDbContext _context;
        private readonly ICurrentUserContext _currentUser;
        private readonly IAuditService _auditService;

        private const string AuditScreenCode = "SystemSettings.PrintTemplates";
        private const string AuditScreenName = "قوالب الطباعة والتقارير";
        private const string AuditModuleName = "SystemSettings";
        private const string AuditEntityName = "PrintTemplate";

        private const int MaxConfigJsonBytes = 64 * 1024; // 64 KB
        private const int MaxColumnsCount = 50;
        private const int MaxSignaturesCount = 10;
        private const int MaxPartyFieldsCount = 20;

        private static readonly Regex HexColorRegex = new("^#[0-9a-fA-F]{6}$", RegexOptions.Compiled);
        private static readonly Regex SafeColumnWidthRegex = new(@"^\d{1,3}(%|px|mm)$", RegexOptions.Compiled);

        private static readonly HashSet<string> AllowedFonts = new(StringComparer.OrdinalIgnoreCase)
        {
            "Cairo", "Tajawal", "Segoe UI", "Arial", "Tahoma", "Times New Roman", "Almarai"
        };

        private static readonly HashSet<string> AllowedPaperSizes = new(StringComparer.OrdinalIgnoreCase)
        {
            "A4", "A5", "Letter", "Thermal80"
        };

        private static readonly HashSet<string> AllowedOrientations = new(StringComparer.OrdinalIgnoreCase)
        {
            "portrait", "landscape"
        };

        private static readonly HashSet<string> AllowedThemes = new(StringComparer.OrdinalIgnoreCase)
        {
            "classic", "modern", "compact", "minimal"
        };

        private static readonly HashSet<string> AllowedBorderStyles = new(StringComparer.OrdinalIgnoreCase)
        {
            "full", "horizontal", "none"
        };

        private static readonly HashSet<string> AllowedLogoPositions = new(StringComparer.OrdinalIgnoreCase)
        {
            "right", "center", "left"
        };

        private static readonly HashSet<string> AllowedPartyLayouts = new(StringComparer.OrdinalIgnoreCase)
        {
            "1", "2", "3", "inline"
        };

        private static readonly HashSet<string> AllowedPartyPlacements = new(StringComparer.OrdinalIgnoreCase)
        {
            "full", "side-by-side-meta", "right", "left"
        };

        private static readonly HashSet<string> AllowedAlignments = new(StringComparer.OrdinalIgnoreCase)
        {
            "auto", "right", "center", "left"
        };

        private static readonly HashSet<string> AllowedPartySpans = new(StringComparer.OrdinalIgnoreCase)
        {
            "1", "2", "full"
        };

        private static readonly HashSet<string> AllowedSections = new(StringComparer.OrdinalIgnoreCase)
        {
            "header", "party", "meta", "table", "summary", "notes", "signatures", "footer"
        };

        private static readonly string[] AllowedLogoPathPrefixes = { "/uploads/print-logos/", "/images/" };
        private static readonly string[] AllowedLogoExtensions = { ".png", ".jpg", ".jpeg", ".webp" };

        private static readonly HashSet<string> PriceRestrictedKeys = new(StringComparer.OrdinalIgnoreCase)
        {
            "سعر الوحدة", "unitPrice", "الخصم", "discount", "ض.ق.م (%)", "vatRate",
            "قيمة الضريبة", "vatAmount", "الإجمالي الصافي", "netTotal", "الإجمالي",
            "total", "الصافي", "الضريبة", "السعر", "سعر البيع", "سعر الشراء"
        };

        private static readonly HashSet<string> CostRestrictedKeys = new(StringComparer.OrdinalIgnoreCase)
        {
            "التكلفة", "cost", "متوسط التكلفة", "avgCost", "تكلفة الوحدة", "unitCost",
            "إجمالي القيمة", "totalValue", "تكلفة البضاعة", "cogs", "الربح",
            "هامش الربح", "margin", "profit", "تكلفة الشراء"
        };

        private static readonly JsonSerializerOptions JsonOptions = new()
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            PropertyNameCaseInsensitive = true,
            WriteIndented = false
        };

        private static readonly IReadOnlyList<ReportDefinitionDto> Catalog = new List<ReportDefinitionDto>
        {
            new()
            {
                ReportKey = "GLOBAL_DEFAULT",
                ScopeKind = "Global",
                NameAr = "القالب العام الافتراضي (لكل التقارير)",
                NameEn = "Global Default Template",
                CategoryAr = "عام",
                DefaultColumns = new()
            },
            // ── Accounting Reports ──
            new()
            {
                ReportKey = "Reports.AccountStatement",
                ScopeKind = "Report",
                ReportType = "AccountStatement",
                NameAr = "كشف حساب مالي",
                NameEn = "Account Statement",
                CategoryAr = "التقارير المحاسبية",
                DefaultColumns = new()
                {
                    new() { Key = "date", Label = "التاريخ", Order = 0 },
                    new() { Key = "entryNo", Label = "رقم القيد", Order = 1 },
                    new() { Key = "description", Label = "البيان", Order = 2 },
                    new() { Key = "debit", Label = "مدين", Order = 3 },
                    new() { Key = "credit", Label = "دائن", Order = 4 },
                    new() { Key = "balance", Label = "الرصيد", Order = 5 }
                }
            },
            new()
            {
                ReportKey = "Reports.TrialBalance",
                NameAr = "ميزان المراجعة",
                NameEn = "Trial Balance",
                CategoryAr = "التقارير المحاسبية",
                DefaultColumns = new()
                {
                    new() { Key = "code", Label = "كود الحساب", Order = 0 },
                    new() { Key = "name", Label = "اسم الحساب", Order = 1 },
                    new() { Key = "openDebit", Label = "أول المدة مدين", Order = 2 },
                    new() { Key = "openCredit", Label = "أول المدة دائن", Order = 3 },
                    new() { Key = "periodDebit", Label = "حركة مدين", Order = 4 },
                    new() { Key = "periodCredit", Label = "حركة دائن", Order = 5 },
                    new() { Key = "endDebit", Label = "رصيد مدين", Order = 6 },
                    new() { Key = "endCredit", Label = "رصيد دائن", Order = 7 }
                }
            },
            new()
            {
                ReportKey = "Reports.GeneralLedger",
                NameAr = "الأستاذ العام",
                NameEn = "General Ledger",
                CategoryAr = "التقارير المحاسبية",
                DefaultColumns = new()
                {
                    new() { Key = "التاريخ", Label = "التاريخ", Order = 0 },
                    new() { Key = "رقم القيد", Label = "رقم القيد", Order = 1 },
                    new() { Key = "كود الحساب", Label = "كود الحساب", Order = 2 },
                    new() { Key = "اسم الحساب", Label = "اسم الحساب", Order = 3 },
                    new() { Key = "البيان", Label = "البيان", Order = 4 },
                    new() { Key = "مدين", Label = "مدين", Order = 5 },
                    new() { Key = "دائن", Label = "دائن", Order = 6 },
                    new() { Key = "الرصيد", Label = "الرصيد", Order = 7 }
                }
            },
            new()
            {
                ReportKey = "Reports.BalanceSheet",
                NameAr = "الميزانية العمومية",
                NameEn = "Balance Sheet",
                CategoryAr = "التقارير المحاسبية",
                DefaultColumns = new()
                {
                    new() { Key = "كود الحساب", Label = "كود الحساب", Order = 0 },
                    new() { Key = "البند / الحساب", Label = "البند / الحساب", Order = 1 },
                    new() { Key = "الرصيد الحالي", Label = "الرصيد الحالي", Order = 2 },
                    new() { Key = "رصيد المقارنة", Label = "رصيد المقارنة", Order = 3 }
                }
            },
            new()
            {
                ReportKey = "Reports.IncomeStatement",
                NameAr = "قائمة الدخل",
                NameEn = "Income Statement",
                CategoryAr = "التقارير المحاسبية",
                DefaultColumns = new()
                {
                    new() { Key = "كود الحساب", Label = "كود الحساب", Order = 0 },
                    new() { Key = "البند / الحساب", Label = "البند / الحساب", Order = 1 },
                    new() { Key = "المبلغ", Label = "المبلغ", Order = 2 },
                    new() { Key = "النسبة %", Label = "النسبة %", Order = 3 }
                }
            },
            new()
            {
                ReportKey = "Reports.CustomerStatement",
                NameAr = "كشف حساب عميل",
                NameEn = "Customer Statement",
                CategoryAr = "التقارير المحاسبية",
                DefaultColumns = new()
                {
                    new() { Key = "التاريخ", Label = "التاريخ", Order = 0 },
                    new() { Key = "رقم المستند", Label = "رقم المستند", Order = 1 },
                    new() { Key = "نوع الحركة", Label = "نوع الحركة", Order = 2 },
                    new() { Key = "البيان", Label = "البيان", Order = 3 },
                    new() { Key = "مدين", Label = "مدين", Order = 4 },
                    new() { Key = "دائن", Label = "دائن", Order = 5 },
                    new() { Key = "الرصيد", Label = "الرصيد", Order = 6 }
                }
            },
            new()
            {
                ReportKey = "Reports.VendorStatement",
                NameAr = "كشف حساب مورد",
                NameEn = "Vendor Statement",
                CategoryAr = "التقارير المحاسبية",
                DefaultColumns = new()
                {
                    new() { Key = "التاريخ", Label = "التاريخ", Order = 0 },
                    new() { Key = "رقم المستند", Label = "رقم المستند", Order = 1 },
                    new() { Key = "نوع الحركة", Label = "نوع الحركة", Order = 2 },
                    new() { Key = "البيان", Label = "البيان", Order = 3 },
                    new() { Key = "مدين", Label = "مدين", Order = 4 },
                    new() { Key = "دائن", Label = "دائن", Order = 5 },
                    new() { Key = "الرصيد", Label = "الرصيد", Order = 6 }
                }
            },
            new()
            {
                ReportKey = "Reports.ChequeReports",
                NameAr = "تقارير الشيكات",
                NameEn = "Cheque Reports",
                CategoryAr = "التقارير المحاسبية",
                DefaultColumns = new()
                {
                    new() { Key = "رقم الشيك", Label = "رقم الشيك", Order = 0 },
                    new() { Key = "تاريخ الاستحقاق", Label = "تاريخ الاستحقاق", Order = 1 },
                    new() { Key = "البنك", Label = "البنك", Order = 2 },
                    new() { Key = "الطرف", Label = "الطرف", Order = 3 },
                    new() { Key = "المبلغ", Label = "المبلغ", Order = 4 },
                    new() { Key = "العملة", Label = "العملة", Order = 5 },
                    new() { Key = "الحالة", Label = "الحالة", Order = 6 }
                }
            },
            // ── Sales & Purchases Reports ──
            new()
            {
                ReportKey = "SalesReports.InvoiceDetails",
                NameAr = "تفاصيل فواتير المبيعات",
                NameEn = "Sales Invoice Details",
                CategoryAr = "تقارير المبيعات والمشتريات",
                DefaultColumns = new()
                {
                    new() { Key = "رقم الفاتورة", Label = "رقم الفاتورة", Order = 0 },
                    new() { Key = "التاريخ", Label = "التاريخ", Order = 1 },
                    new() { Key = "العميل", Label = "العميل", Order = 2 },
                    new() { Key = "المندوب", Label = "المندوب", Order = 3 },
                    new() { Key = "الإجمالي", Label = "الإجمالي", Order = 4 },
                    new() { Key = "الخصم", Label = "الخصم", Order = 5 },
                    new() { Key = "الضريبة", Label = "الضريبة", Order = 6 },
                    new() { Key = "الصافي", Label = "الصافي", Order = 7 }
                }
            },
            new()
            {
                ReportKey = "PurchaseReports.InvoiceDetails",
                NameAr = "تفاصيل فواتير المشتريات",
                NameEn = "Purchase Invoice Details",
                CategoryAr = "تقارير المبيعات والمشتريات",
                DefaultColumns = new()
                {
                    new() { Key = "رقم الفاتورة", Label = "رقم الفاتورة", Order = 0 },
                    new() { Key = "التاريخ", Label = "التاريخ", Order = 1 },
                    new() { Key = "المورد", Label = "المورد", Order = 2 },
                    new() { Key = "الإجمالي", Label = "الإجمالي", Order = 3 },
                    new() { Key = "الخصم", Label = "الخصم", Order = 4 },
                    new() { Key = "الضريبة", Label = "الضريبة", Order = 5 },
                    new() { Key = "الصافي", Label = "الصافي", Order = 6 }
                }
            },
            // ── Inventory Reports ──
            new()
            {
                ReportKey = "InventoryReports.StockBalances",
                NameAr = "أرصدة المخازن",
                NameEn = "Stock Balances",
                CategoryAr = "تقارير المخازن",
                DefaultColumns = new()
                {
                    new() { Key = "كود الصنف", Label = "كود الصنف", Order = 0 },
                    new() { Key = "اسم الصنف", Label = "اسم الصنف", Order = 1 },
                    new() { Key = "المخزن", Label = "المخزن", Order = 2 },
                    new() { Key = "الوحدة", Label = "الوحدة", Order = 3 },
                    new() { Key = "الكمية المتاحة", Label = "الكمية المتاحة", Order = 4 },
                    new() { Key = "متوسط التكلفة", Label = "متوسط التكلفة", Order = 5 },
                    new() { Key = "إجمالي القيمة", Label = "إجمالي القيمة", Order = 6 }
                }
            },
            new()
            {
                ReportKey = "InventoryReports.ItemStockCard",
                NameAr = "كارت صنف",
                NameEn = "Item Stock Card",
                CategoryAr = "تقارير المخازن",
                DefaultColumns = new()
                {
                    new() { Key = "التاريخ", Label = "التاريخ", Order = 0 },
                    new() { Key = "رقم المستند", Label = "رقم المستند", Order = 1 },
                    new() { Key = "نوع الحركة", Label = "نوع الحركة", Order = 2 },
                    new() { Key = "المخزن", Label = "المخزن", Order = 3 },
                    new() { Key = "وارد", Label = "وارد", Order = 4 },
                    new() { Key = "منصرف", Label = "منصرف", Order = 5 },
                    new() { Key = "الرصيد", Label = "الرصيد", Order = 6 }
                }
            },
            // ── Fixed Assets Reports ──
            new()
            {
                ReportKey = "FixedAssetReports.RegisterReport",
                NameAr = "سجل الأصول الثابتة",
                NameEn = "Fixed Assets Register",
                CategoryAr = "الأصول الثابتة",
                DefaultColumns = new()
                {
                    new() { Key = "كود الأصل", Label = "كود الأصل", Order = 0 },
                    new() { Key = "اسم الأصل", Label = "اسم الأصل", Order = 1 },
                    new() { Key = "التصنيف", Label = "التصنيف", Order = 2 },
                    new() { Key = "تاريخ الشراء", Label = "تاريخ الشراء", Order = 3 },
                    new() { Key = "تكلفة الشراء", Label = "تكلفة الشراء", Order = 4 },
                    new() { Key = "مجمع الإهلاك", Label = "مجمع الإهلاك", Order = 5 },
                    new() { Key = "القيمة الدفترية", Label = "القيمة الدفترية", Order = 6 }
                }
            },
            // ── Documents & Vouchers ──
            new()
            {
                ReportKey = "CashBankVouchers.Print",
                ScopeKind = "Document",
                DocumentType = "CashBankVoucher",
                NameAr = "سند قبض / صرف نقدي وبنكي",
                NameEn = "Cash/Bank Voucher",
                CategoryAr = "المستندات والسندات",
                DefaultColumns = new()
                {
                    new() { Key = "#", Label = "#", Order = 0 },
                    new() { Key = "نوع الطرف", Label = "نوع الطرف", Order = 1 },
                    new() { Key = "اسم الطرف / الحساب المالي", Label = "اسم الطرف / الحساب المالي", Order = 2 },
                    new() { Key = "طريقة الدفع والتفاصيل", Label = "طريقة الدفع والتفاصيل", Order = 3 },
                    new() { Key = "المبلغ بالعملة", Label = "المبلغ بالعملة", Order = 4 },
                    new() { Key = "المبلغ بالمحلي", Label = "المبلغ بالمحلي", Order = 5 },
                    new() { Key = "البيان والتفاصيل", Label = "البيان والتفاصيل", Order = 6 }
                }
            },
            new()
            {
                ReportKey = "Cheques.PrintReceipt",
                NameAr = "إيصال استلام شيك",
                NameEn = "Incoming Cheque Receipt",
                CategoryAr = "المستندات والسندات",
                DefaultColumns = new()
                {
                    new() { Key = "#", Label = "#", Order = 0 },
                    new() { Key = "رقم الشيك", Label = "رقم الشيك", Order = 1 },
                    new() { Key = "البنك المسحوب عليه", Label = "البنك المسحوب عليه", Order = 2 },
                    new() { Key = "تاريخ الاستحقاق", Label = "تاريخ الاستحقاق", Order = 3 },
                    new() { Key = "المبلغ", Label = "المبلغ", Order = 4 },
                    new() { Key = "ملاحظات", Label = "ملاحظات", Order = 5 }
                }
            },
            new()
            {
                ReportKey = "OutgoingCheques.PrintIssue",
                NameAr = "إذن صرف شيك",
                NameEn = "Outgoing Cheque Issue",
                CategoryAr = "المستندات والسندات",
                DefaultColumns = new()
                {
                    new() { Key = "#", Label = "#", Order = 0 },
                    new() { Key = "رقم الشيك", Label = "رقم الشيك", Order = 1 },
                    new() { Key = "البنك", Label = "البنك", Order = 2 },
                    new() { Key = "تاريخ الاستحقاق", Label = "تاريخ الاستحقاق", Order = 3 },
                    new() { Key = "المستفيد", Label = "المستفيد", Order = 4 },
                    new() { Key = "المبلغ", Label = "المبلغ", Order = 5 }
                }
            },
            new()
            {
                ReportKey = "Documents.Details",
                ScopeKind = "Document",
                DocumentType = "UniversalDocument",
                NameAr = "طباعة الفواتير والمستندات",
                NameEn = "Invoices & Universal Documents",
                CategoryAr = "المستندات والسندات",
                DefaultColumns = new()
                {
                    new() { Key = "#", Label = "#", Order = 0 },
                    new() { Key = "كود الصنف", Label = "كود الصنف", Order = 1 },
                    new() { Key = "اسم الصنف", Label = "اسم الصنف", Order = 2 },
                    new() { Key = "التتبع", Label = "التتبع", Order = 3, Visible = false },
                    new() { Key = "الوحدة", Label = "الوحدة", Order = 4 },
                    new() { Key = "الكمية", Label = "الكمية", Order = 5 },
                    new() { Key = "محول", Label = "محول", Order = 6, Visible = false },
                    new() { Key = "متبقي", Label = "متبقي", Order = 7, Visible = false },
                    new() { Key = "سعر الوحدة", Label = "سعر الوحدة", Order = 8 },
                    new() { Key = "الخصم", Label = "الخصم", Order = 9 },
                    new() { Key = "ض.ق.م (%)", Label = "ض.ق.م (%)", Order = 10 },
                    new() { Key = "قيمة الضريبة", Label = "قيمة الضريبة", Order = 11 },
                    new() { Key = "الإجمالي الصافي", Label = "الإجمالي الصافي", Order = 12 },
                    new() { Key = "المستودع", Label = "المستودع", Order = 13, Visible = false },
                    new() { Key = "مركز التكلفة", Label = "مركز التكلفة", Order = 14, Visible = false }
                }
            },
            new()
            {
                ReportKey = "JournalEntries.Details",
                ScopeKind = "Document",
                DocumentType = "JournalEntry",
                NameAr = "قيد يومية محاسبي",
                NameEn = "Journal Entry",
                CategoryAr = "المستندات والسندات",
                DefaultColumns = new()
                {
                    new() { Key = "#", Label = "#", Order = 0 },
                    new() { Key = "كود الحساب", Label = "كود الحساب", Order = 1 },
                    new() { Key = "اسم الحساب", Label = "اسم الحساب", Order = 2 },
                    new() { Key = "مدين", Label = "مدين", Order = 3 },
                    new() { Key = "دائن", Label = "دائن", Order = 4 },
                    new() { Key = "مركز التكلفة", Label = "مركز التكلفة", Order = 5 },
                    new() { Key = "البيان", Label = "البيان", Order = 6 }
                }
            }
        };

        public PrintTemplateService(
            ErpDbContext context,
            ICurrentUserContext currentUser,
            IAuditService auditService)
        {
            _context = context;
            _currentUser = currentUser;
            _auditService = auditService;
        }

        // ═══════════ SCOPE OWNERSHIP HELPERS ═══════════

        private bool CanManageGlobalScope()
        {
            return _currentUser.HasAllBranches
                && (_currentUser.HasPermission("SystemSettings.Roles.Edit")
                    || _currentUser.HasPermission("SystemSettings.PrintTemplates.ManageGlobal"));
        }

        private bool CanManageCompanyScope(int targetCompanyId)
        {
            if (targetCompanyId <= 0) return CanManageGlobalScope();
            return _currentUser.HasAllBranches
                && (_currentUser.CompanyId == targetCompanyId || _currentUser.CanAccessCompany(targetCompanyId));
        }

        private bool CanManageBranchScope(int? targetCompanyId, int targetBranchId)
        {
            if (targetBranchId <= 0) return false;
            if (targetCompanyId.HasValue && targetCompanyId.Value > 0
                && _currentUser.CompanyId != targetCompanyId.Value
                && !_currentUser.CanAccessCompany(targetCompanyId.Value))
            {
                return false;
            }

            if (_currentUser.HasAllBranches) return true;
            return _currentUser.BranchId == targetBranchId && _currentUser.CanAccessBranch(targetBranchId);
        }

        private bool CanManageTemplate(PrintTemplate entity)
        {
            if (entity.CompanyId == null)
                return CanManageGlobalScope();

            if (entity.BranchId == null)
                return CanManageCompanyScope(entity.CompanyId.Value);

            return CanManageBranchScope(entity.CompanyId, entity.BranchId.Value);
        }

        // ═══════════ FINANCIAL FIELD-LEVEL SECURITY ═══════════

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

        private bool CanViewModuleDocuments(TransactionModule module) => module switch
        {
            TransactionModule.Sales => _currentUser.HasPermission("Sales.SalesInvoice.View,Sales.SalesReturn.View,Sales.Quotations.View,Sales.SalesOrders.View"),
            TransactionModule.Purchase => _currentUser.HasPermission("Purchases.PurchaseInvoice.View,Purchases.PurchaseReturn.View,Purchases.PurchaseOrders.View"),
            TransactionModule.Inventory or TransactionModule.Transfer => _currentUser.HasPermission("Inventory.StockTransfer.View,Inventory.Items.View,Inventory.StockBalances.View,Inventory.Documents.View"),
            _ => false
        };

        private HashSet<string> ComputeRestrictedColumns(
            string reportKey,
            TransactionModule? module,
            out bool canViewPrice,
            out bool canViewCost)
        {
            var rk = reportKey ?? string.Empty;
            if (module.HasValue)
            {
                canViewPrice = CanViewPriceForModule(module.Value);
                canViewCost = CanViewCostForModule(module.Value);
            }
            else if (rk.StartsWith("SalesReports.", StringComparison.OrdinalIgnoreCase))
            {
                canViewPrice = _currentUser.HasPermission("Sales.SalesInvoice.ViewPrice");
                canViewCost = _currentUser.HasPermission("Sales.SalesInvoice.ViewCost");
            }
            else if (rk.StartsWith("PurchaseReports.", StringComparison.OrdinalIgnoreCase))
            {
                canViewPrice = _currentUser.HasPermission("Purchases.PurchaseInvoice.ViewPrice");
                canViewCost = _currentUser.HasPermission("Purchases.PurchaseInvoice.ViewCost");
            }
            else if (rk.StartsWith("InventoryReports.", StringComparison.OrdinalIgnoreCase)
                  || rk.StartsWith("InventoryCosting.", StringComparison.OrdinalIgnoreCase))
            {
                canViewPrice = _currentUser.HasPermission("Inventory.Documents.ViewPrice");
                canViewCost = _currentUser.HasPermission("Inventory.Documents.ViewCost");
            }
            else if (rk.Equals("Documents.Details", StringComparison.OrdinalIgnoreCase))
            {
                canViewPrice = _currentUser.HasPermission("Sales.SalesInvoice.ViewPrice")
                            || _currentUser.HasPermission("Purchases.PurchaseInvoice.ViewPrice")
                            || _currentUser.HasPermission("Inventory.Documents.ViewPrice");
                canViewCost = _currentUser.HasPermission("Sales.SalesInvoice.ViewCost")
                           || _currentUser.HasPermission("Purchases.PurchaseInvoice.ViewCost")
                           || _currentUser.HasPermission("Inventory.Documents.ViewCost");
            }
            else
            {
                canViewPrice = true;
                canViewCost = true;
            }

            var restricted = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (!canViewPrice)
            {
                foreach (var k in PriceRestrictedKeys) restricted.Add(k);
            }
            if (!canViewCost)
            {
                foreach (var k in CostRestrictedKeys) restricted.Add(k);
            }
            return restricted;
        }

        private static bool IsColumnRestricted(PrintColumnConfigDto col, HashSet<string> restricted)
        {
            if (restricted.Count == 0) return false;
            var key = (col.Key ?? string.Empty).Trim();
            var label = (col.Label ?? string.Empty).Trim();
            return restricted.Contains(key) || restricted.Contains(label);
        }

        private static void FilterRestrictedColumns(PrintTemplateConfigDto cfg, HashSet<string> restricted)
        {
            if (restricted.Count == 0 || cfg.Columns == null || cfg.Columns.Count == 0) return;
            cfg.Columns = cfg.Columns
                .Where(c => !IsColumnRestricted(c, restricted))
                .ToList();
        }

        // ═══════════ DOCUMENT / REPORT SCOPE HELPERS ═══════════

        public static string DeriveDocumentType(TransactionModule module, DocumentBaseNature nature)
        {
            return (module, nature) switch
            {
                (TransactionModule.Sales, DocumentBaseNature.Invoice) => "SalesInvoice",
                (TransactionModule.Sales, DocumentBaseNature.Return) => "SalesReturn",
                (TransactionModule.Sales, DocumentBaseNature.Order) => "SalesOrder",
                (TransactionModule.Sales, DocumentBaseNature.Quotation) => "SalesQuotation",
                (TransactionModule.Sales, DocumentBaseNature.IssueVoucher) => "DeliveryNote",
                (TransactionModule.Purchase, DocumentBaseNature.Invoice) => "PurchaseInvoice",
                (TransactionModule.Purchase, DocumentBaseNature.Return) => "PurchaseReturn",
                (TransactionModule.Purchase, DocumentBaseNature.Order) => "PurchaseOrder",
                (TransactionModule.Purchase, DocumentBaseNature.ReceiptVoucher) => "GoodsReceipt",
                (TransactionModule.Inventory, DocumentBaseNature.ReceiptVoucher) => "InventoryReceipt",
                (TransactionModule.Inventory, DocumentBaseNature.IssueVoucher) => "InventoryIssue",
                (TransactionModule.Inventory, DocumentBaseNature.Adjustment) => "InventoryAdjustment",
                (TransactionModule.Transfer, _) => "StockTransfer",
                _ => $"{module}_{nature}"
            };
        }

        private static string? DeriveReportTypeFromKey(string reportKey)
        {
            if (string.IsNullOrWhiteSpace(reportKey)) return null;
            if (reportKey.Equals("GLOBAL_DEFAULT", StringComparison.OrdinalIgnoreCase)) return null;
            if (reportKey.Equals("Documents.Details", StringComparison.OrdinalIgnoreCase)
                || reportKey.Equals("CashBankVouchers.Print", StringComparison.OrdinalIgnoreCase)
                || reportKey.Equals("JournalEntries.Details", StringComparison.OrdinalIgnoreCase)
                || reportKey.Equals("Cheques.PrintReceipt", StringComparison.OrdinalIgnoreCase)
                || reportKey.Equals("OutgoingCheques.PrintIssue", StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }
            var parts = reportKey.Split('.', StringSplitOptions.RemoveEmptyEntries);
            return parts.Length == 2 ? parts[1] : reportKey;
        }

        public static string? BuildDefaultScopeKey(PrintTemplate t)
        {
            if (!t.IsDefault || !t.IsActive) return null;
            return string.Join("|",
                $"R={(t.ReportKey ?? "GLOBAL_DEFAULT").Trim().ToUpperInvariant()}",
                $"DT={(t.DocumentType ?? string.Empty).Trim().ToUpperInvariant()}",
                $"TT={t.TransactionTypeId?.ToString() ?? string.Empty}",
                $"ST={(t.DocumentSubType ?? string.Empty).Trim().ToUpperInvariant()}",
                $"RT={(t.ReportType ?? string.Empty).Trim().ToUpperInvariant()}",
                $"P={t.PrintProfileId?.ToString() ?? string.Empty}",
                $"C={t.CompanyId?.ToString() ?? string.Empty}",
                $"B={t.BranchId?.ToString() ?? string.Empty}");
        }

        private bool IsProfileAuthorized(PrintProfile profile)
        {
            if (!profile.IsActive) return false;
            if (string.IsNullOrWhiteSpace(profile.RequiredPermissionCode)) return true;
            return _currentUser.HasPermission(profile.RequiredPermissionCode);
        }

        // ═══════════ CATALOG & QUERIES ═══════════

        public IReadOnlyList<ReportDefinitionDto> GetReportCatalog(int? transactionTypeId = null)
        {
            TransactionModule? module = null;
            if (transactionTypeId.HasValue && transactionTypeId.Value > 0)
            {
                var tt = _context.TransactionTypes.AsNoTracking()
                    .FirstOrDefault(t => t.Id == transactionTypeId.Value);
                module = tt?.Module;
            }

            return Catalog.Select(def =>
            {
                var restricted = ComputeRestrictedColumns(
                    def.ReportKey,
                    def.ReportKey.Equals("Documents.Details", StringComparison.OrdinalIgnoreCase) ? module : null,
                    out _, out _);

                return new ReportDefinitionDto
                {
                    ReportKey = def.ReportKey,
                    ScopeKind = def.ScopeKind,
                    DocumentType = def.DocumentType,
                    ReportType = def.ReportType ?? DeriveReportTypeFromKey(def.ReportKey),
                    NameAr = def.NameAr,
                    NameEn = def.NameEn,
                    CategoryAr = def.CategoryAr,
                    DefaultColumns = def.DefaultColumns
                        .Where(c => !IsColumnRestricted(c, restricted))
                        .Select(c => new PrintColumnConfigDto
                        {
                            Key = c.Key,
                            Label = c.Label,
                            Visible = c.Visible,
                            Order = c.Order,
                            Width = c.Width,
                            Align = c.Align
                        })
                        .ToList()
                };
            }).ToList();
        }

        public async Task<List<PrintProfileDto>> GetAuthorizedProfilesAsync(CancellationToken ct = default)
        {
            var profiles = await _context.PrintProfiles
                .AsNoTracking()
                .Where(p => p.IsActive)
                .OrderBy(p => p.SortOrder)
                .ThenBy(p => p.Id)
                .ToListAsync(ct);

            return profiles
                .Where(IsProfileAuthorized)
                .Select(p => new PrintProfileDto
                {
                    Id = p.Id,
                    Code = p.Code,
                    NameAr = p.NameAr,
                    NameEn = p.NameEn,
                    Description = p.Description,
                    HidePricesByDefault = p.HidePricesByDefault,
                    HideCostByDefault = p.HideCostByDefault
                })
                .ToList();
        }

        public async Task<List<TransactionTypeOptionDto>> GetTransactionTypesAsync(CancellationToken ct = default)
        {
            var list = await _context.TransactionTypes
                .AsNoTracking()
                .Where(t => t.IsActive)
                .OrderBy(t => t.Module)
                .ThenBy(t => t.Id)
                .ToListAsync(ct);

            return list.Select(t => new TransactionTypeOptionDto
            {
                Id = t.Id,
                Code = t.Code,
                NameAr = t.NameAr,
                NameEn = t.NameEn,
                ModuleName = t.Module.ToString(),
                DocumentType = DeriveDocumentType(t.Module, t.BaseNature)
            }).ToList();
        }

        public async Task<List<PrintColumnConfigDto>> GetColumnsForScopeAsync(
            string reportKey,
            string? documentType = null,
            int? transactionTypeId = null,
            string? documentSubType = null,
            string? reportType = null,
            int? printProfileId = null,
            CancellationToken ct = default)
        {
            var rk = string.IsNullOrWhiteSpace(reportKey) ? "GLOBAL_DEFAULT" : reportKey.Trim();
            TransactionModule? module = null;
            DocumentBaseNature? nature = null;

            if (transactionTypeId.HasValue && transactionTypeId.Value > 0)
            {
                var tt = await _context.TransactionTypes.AsNoTracking()
                    .FirstOrDefaultAsync(t => t.Id == transactionTypeId.Value, ct);
                if (tt != null)
                {
                    module = tt.Module;
                    nature = tt.BaseNature;
                }
            }

            List<PrintColumnConfigDto> baseCols;
            if (rk.Equals("Documents.Details", StringComparison.OrdinalIgnoreCase) && module.HasValue)
            {
                // Tailored valid columns per actual ERP TransactionType / Module
                if (module == TransactionModule.Inventory || module == TransactionModule.Transfer
                    || nature == DocumentBaseNature.IssueVoucher || nature == DocumentBaseNature.ReceiptVoucher)
                {
                    baseCols = new List<PrintColumnConfigDto>
                    {
                        new() { Key = "#", Label = "#", Order = 0 },
                        new() { Key = "كود الصنف", Label = "كود الصنف", Order = 1 },
                        new() { Key = "اسم الصنف", Label = "اسم الصنف", Order = 2 },
                        new() { Key = "التتبع", Label = "التتبع / السيريال", Order = 3 },
                        new() { Key = "الوحدة", Label = "الوحدة", Order = 4 },
                        new() { Key = "الكمية", Label = "الكمية", Order = 5 },
                        new() { Key = "المستودع", Label = "المستودع", Order = 6 },
                        new() { Key = "تكلفة الوحدة", Label = "تكلفة الوحدة", Order = 7 },
                        new() { Key = "إجمالي القيمة", Label = "إجمالي القيمة", Order = 8 },
                        new() { Key = "مركز التكلفة", Label = "مركز التكلفة", Order = 9, Visible = false }
                    };
                }
                else
                {
                    // Sales / Purchase Invoices, Returns, Orders, Quotations
                    baseCols = new List<PrintColumnConfigDto>
                    {
                        new() { Key = "#", Label = "#", Order = 0 },
                        new() { Key = "كود الصنف", Label = "كود الصنف", Order = 1 },
                        new() { Key = "اسم الصنف", Label = "اسم الصنف", Order = 2 },
                        new() { Key = "التتبع", Label = "التتبع", Order = 3, Visible = false },
                        new() { Key = "الوحدة", Label = "الوحدة", Order = 4 },
                        new() { Key = "الكمية", Label = "الكمية", Order = 5 },
                        new() { Key = "سعر الوحدة", Label = "سعر الوحدة", Order = 6 },
                        new() { Key = "الخصم", Label = "الخصم", Order = 7 },
                        new() { Key = "ض.ق.م (%)", Label = "ض.ق.م (%)", Order = 8 },
                        new() { Key = "قيمة الضريبة", Label = "قيمة الضريبة", Order = 9 },
                        new() { Key = "الإجمالي الصافي", Label = "الإجمالي الصافي", Order = 10 },
                        new() { Key = "المستودع", Label = "المستودع", Order = 11, Visible = false },
                        new() { Key = "مركز التكلفة", Label = "مركز التكلفة", Order = 12, Visible = false }
                    };
                }
            }
            else
            {
                var def = Catalog.FirstOrDefault(c => c.ReportKey.Equals(rk, StringComparison.OrdinalIgnoreCase));
                baseCols = def?.DefaultColumns
                    .Select(c => new PrintColumnConfigDto
                    {
                        Key = c.Key, Label = c.Label, Visible = c.Visible, Order = c.Order, Width = c.Width, Align = c.Align
                    }).ToList() ?? new List<PrintColumnConfigDto>();
            }

            var restricted = ComputeRestrictedColumns(rk, module, out _, out _);

            if (printProfileId.HasValue && printProfileId.Value > 0)
            {
                var profile = await _context.PrintProfiles.AsNoTracking()
                    .FirstOrDefaultAsync(p => p.Id == printProfileId.Value && p.IsActive, ct);
                if (profile != null)
                {
                    if (profile.HidePricesByDefault)
                        foreach (var k in PriceRestrictedKeys) restricted.Add(k);
                    if (profile.HideCostByDefault)
                        foreach (var k in CostRestrictedKeys) restricted.Add(k);
                }
            }

            return baseCols.Where(c => !IsColumnRestricted(c, restricted)).ToList();
        }

        public async Task<List<PrintTemplateListItemDto>> GetAllAsync(
            string? reportKey = null,
            int? transactionTypeId = null,
            int? printProfileId = null,
            CancellationToken ct = default)
        {
            int companyId = _currentUser.CompanyId;
            int branchId = _currentUser.BranchId;

            var query = _context.PrintTemplates
                .AsNoTracking()
                .Include(t => t.Company)
                .Include(t => t.Branch)
                .Include(t => t.TransactionType)
                .Include(t => t.PrintProfile)
                .Where(t => (t.CompanyId == null || t.CompanyId == companyId)
                         && (t.BranchId == null || t.BranchId == branchId));

            if (!string.IsNullOrWhiteSpace(reportKey))
            {
                var rk = reportKey.Trim();
                query = query.Where(t => t.ReportKey == rk);
            }
            if (transactionTypeId.HasValue && transactionTypeId.Value > 0)
            {
                query = query.Where(t => t.TransactionTypeId == transactionTypeId.Value);
            }
            if (printProfileId.HasValue && printProfileId.Value > 0)
            {
                query = query.Where(t => t.PrintProfileId == printProfileId.Value);
            }

            var entities = await query
                .OrderByDescending(t => t.IsActive)
                .ThenBy(t => t.ReportKey)
                .ThenByDescending(t => t.IsDefault)
                .ThenBy(t => t.NameAr)
                .ToListAsync(ct);

            var catalogMap = Catalog.ToDictionary(c => c.ReportKey, StringComparer.OrdinalIgnoreCase);

            return entities.Select(t =>
            {
                var cfg = DeserializeConfig(t.ConfigJson);
                catalogMap.TryGetValue(t.ReportKey, out var def);
                return new PrintTemplateListItemDto
                {
                    Id = t.Id,
                    RowVersionBase64 = t.RowVersion != null && t.RowVersion.Length > 0 ? Convert.ToBase64String(t.RowVersion) : null,
                    ReportKey = t.ReportKey,
                    DocumentType = t.DocumentType,
                    TransactionTypeId = t.TransactionTypeId,
                    TransactionTypeCode = t.TransactionType?.Code,
                    TransactionTypeName = t.TransactionType?.LocalizedName,
                    DocumentSubType = t.DocumentSubType,
                    ReportType = t.ReportType,
                    PrintProfileId = t.PrintProfileId,
                    PrintProfileName = t.PrintProfile?.NameAr,
                    ReportDisplayNameAr = def?.NameAr ?? t.ReportKey,
                    ReportCategoryAr = def?.CategoryAr ?? "مخصص",
                    NameAr = t.NameAr,
                    NameEn = t.NameEn,
                    Description = t.Description,
                    CompanyId = t.CompanyId,
                    CompanyName = t.Company?.LocalizedName,
                    BranchId = t.BranchId,
                    BranchName = t.Branch?.LocalizedName,
                    IsDefault = t.IsDefault,
                    IsActive = t.IsActive,
                    IsApproved = t.IsApproved,
                    ApprovedAt = t.ApprovedAt,
                    PaperSize = cfg.PaperSize,
                    Orientation = cfg.Orientation,
                    Theme = cfg.Theme,
                    CreatedAt = t.CreatedAt,
                    UpdatedAt = t.UpdatedAt
                };
            }).ToList();
        }

        public async Task<PrintTemplateDetailDto?> GetByIdAsync(int id, CancellationToken ct = default)
        {
            int companyId = _currentUser.CompanyId;
            int branchId = _currentUser.BranchId;

            var entity = await _context.PrintTemplates
                .AsNoTracking()
                .FirstOrDefaultAsync(t => t.Id == id
                    && (t.CompanyId == null || t.CompanyId == companyId)
                    && (t.BranchId == null || t.BranchId == branchId), ct);

            if (entity == null) return null;

            var dto = ToDetailDto(entity);
            var restricted = ComputeRestrictedColumns(entity.ReportKey, null, out _, out _);
            FilterRestrictedColumns(dto.Config, restricted);
            return dto;
        }

        public async Task<ResolvePrintTemplatesResponseDto> ResolveForReportAsync(
            string reportKey,
            int? templateId = null,
            int? documentId = null,
            int? transactionTypeId = null,
            string? documentType = null,
            string? documentSubType = null,
            string? reportType = null,
            int? printProfileId = null,
            CancellationToken ct = default)
        {
            var normalizedKey = string.IsNullOrWhiteSpace(reportKey) ? "GLOBAL_DEFAULT" : reportKey.Trim();
            int companyId = _currentUser.CompanyId;
            int branchId = _currentUser.BranchId;
            TransactionModule? resolvedModule = null;
            int? effectiveTransactionTypeId = transactionTypeId > 0 ? transactionTypeId : null;
            string? effectiveDocumentType = string.IsNullOrWhiteSpace(documentType) ? null : documentType.Trim();
            string? effectiveDocumentSubType = string.IsNullOrWhiteSpace(documentSubType) ? null : documentSubType.Trim();
            string? effectiveReportType = string.IsNullOrWhiteSpace(reportType) ? DeriveReportTypeFromKey(normalizedKey) : reportType.Trim();

            // ── Server-Side Document & Branch Authorization ──
            if (documentId.HasValue && documentId.Value > 0)
            {
                if (normalizedKey.Equals("Documents.Details", StringComparison.OrdinalIgnoreCase))
                {
                    var doc = await _context.DocumentHeaders
                        .IgnoreQueryFilters()
                        .AsNoTracking()
                        .Include(d => d.TransactionType)
                        .Include(d => d.Branch)
                        .FirstOrDefaultAsync(d => d.Id == documentId.Value, ct);

                    if (doc == null)
                    {
                        await _auditService.LogFailedAsync(AuditScreenCode, AuditScreenName, AuditModuleName,
                            "DocumentHeader", documentId.Value.ToString(), AuditAction.Print,
                            "محاولة طباعة مستند غير موجود.");
                        return new ResolvePrintTemplatesResponseDto
                        {
                            IsAuthorized = false,
                            HttpStatusCode = 404,
                            ErrorMessage = "المستند المطلوب غير موجود.",
                            ReportKey = normalizedKey
                        };
                    }

                    bool companyAllowed = doc.Branch == null
                        || _currentUser.HasAllBranches
                        || _currentUser.CompanyId == doc.Branch.CompanyId
                        || _currentUser.CanAccessCompany(doc.Branch.CompanyId);
                    bool branchAllowed = _currentUser.HasAllBranches
                        || (_currentUser.BranchId == doc.BranchId && _currentUser.CanAccessBranch(doc.BranchId));

                    if (!companyAllowed || !branchAllowed)
                    {
                        await _auditService.LogFailedAsync(AuditScreenCode, AuditScreenName, AuditModuleName,
                            "DocumentHeader", doc.Id.ToString(), AuditAction.Print,
                            $"رفض طباعة مستند خارج نطاق الفرع/الشركة (DocumentBranchId={doc.BranchId}).");
                        return new ResolvePrintTemplatesResponseDto
                        {
                            IsAuthorized = false,
                            HttpStatusCode = 403,
                            ErrorMessage = "غير مصرح بالوصول إلى مستندات هذا الفرع.",
                            ReportKey = normalizedKey
                        };
                    }

                    if (transactionTypeId.HasValue && transactionTypeId.Value > 0 && doc.TransactionTypeId != transactionTypeId.Value)
                    {
                        await _auditService.LogFailedAsync(AuditScreenCode, AuditScreenName, AuditModuleName,
                            "DocumentHeader", doc.Id.ToString(), AuditAction.Print,
                            $"تضارب نوع الحركة المرسل ({transactionTypeId}) مع الفعلي ({doc.TransactionTypeId}).");
                        return new ResolvePrintTemplatesResponseDto
                        {
                            IsAuthorized = false,
                            HttpStatusCode = 403,
                            ErrorMessage = "نوع الحركة غير متطابق مع المستند المطلوب.",
                            ReportKey = normalizedKey
                        };
                    }

                    if (doc.TransactionType != null)
                    {
                        resolvedModule = doc.TransactionType.Module;
                        effectiveTransactionTypeId = doc.TransactionTypeId;
                        effectiveDocumentType = DeriveDocumentType(doc.TransactionType.Module, doc.TransactionType.BaseNature);
                        effectiveDocumentSubType ??= doc.PaymentMethod == VoucherPaymentMethod.Cash ? "Cash" : "Credit";
                        if (!CanViewModuleDocuments(doc.TransactionType.Module))
                        {
                            await _auditService.LogFailedAsync(AuditScreenCode, AuditScreenName, AuditModuleName,
                                "DocumentHeader", doc.Id.ToString(), AuditAction.Print,
                                $"عدم توفر صلاحية عرض مستندات الوحدة ({doc.TransactionType.Module}).");
                            return new ResolvePrintTemplatesResponseDto
                            {
                                IsAuthorized = false,
                                HttpStatusCode = 403,
                                ErrorMessage = "لا تملك صلاحية عرض أو طباعة هذا النوع من المستندات.",
                                ReportKey = normalizedKey
                            };
                        }
                    }
                }
                else if (normalizedKey.Equals("CashBankVouchers.Print", StringComparison.OrdinalIgnoreCase))
                {
                    var voucher = await _context.VoucherHeaders
                        .IgnoreQueryFilters()
                        .AsNoTracking()
                        .Include(v => v.Branch)
                        .FirstOrDefaultAsync(v => v.Id == documentId.Value, ct);

                    if (voucher == null)
                    {
                        return new ResolvePrintTemplatesResponseDto
                        {
                            IsAuthorized = false,
                            HttpStatusCode = 404,
                            ErrorMessage = "السند المطلوب غير موجود.",
                            ReportKey = normalizedKey
                        };
                    }

                    bool allowed = _currentUser.HasAllBranches
                        || (_currentUser.BranchId == voucher.BranchId && _currentUser.CanAccessBranch(voucher.BranchId));
                    if (!allowed)
                    {
                        await _auditService.LogFailedAsync(AuditScreenCode, AuditScreenName, AuditModuleName,
                            "VoucherHeader", voucher.Id.ToString(), AuditAction.Print,
                            $"رفض طباعة سند خارج نطاق الفرع (VoucherBranchId={voucher.BranchId}).");
                        return new ResolvePrintTemplatesResponseDto
                        {
                            IsAuthorized = false,
                            HttpStatusCode = 403,
                            ErrorMessage = "غير مصرح بالوصول إلى سندات هذا الفرع.",
                            ReportKey = normalizedKey
                        };
                    }

                    effectiveDocumentType = "CashBankVoucher";
                    effectiveDocumentSubType = voucher.VoucherType == VoucherType.Receipt ? "Receipt" : "Payment";
                }
                else if (normalizedKey.Equals("JournalEntries.Details", StringComparison.OrdinalIgnoreCase))
                {
                    var jv = await _context.JournalEntryHeaders
                        .IgnoreQueryFilters()
                        .AsNoTracking()
                        .FirstOrDefaultAsync(j => j.Id == documentId.Value, ct);

                    if (jv == null)
                    {
                        return new ResolvePrintTemplatesResponseDto
                        {
                            IsAuthorized = false,
                            HttpStatusCode = 404,
                            ErrorMessage = "القيد المطلوب غير موجود.",
                            ReportKey = normalizedKey
                        };
                    }

                    bool allowed = _currentUser.HasAllBranches
                        || (_currentUser.BranchId == jv.BranchId && _currentUser.CanAccessBranch(jv.BranchId));
                    if (!allowed)
                    {
                        await _auditService.LogFailedAsync(AuditScreenCode, AuditScreenName, AuditModuleName,
                            "JournalEntryHeader", jv.Id.ToString(), AuditAction.Print,
                            $"رفض طباعة قيد خارج نطاق الفرع (JVBranchId={jv.BranchId}).");
                        return new ResolvePrintTemplatesResponseDto
                        {
                            IsAuthorized = false,
                            HttpStatusCode = 403,
                            ErrorMessage = "غير مصرح بالوصول إلى قيود هذا الفرع.",
                            ReportKey = normalizedKey
                        };
                    }
                }
            }
            else if (transactionTypeId.HasValue && transactionTypeId.Value > 0)
            {
                var tt = await _context.TransactionTypes.AsNoTracking()
                    .FirstOrDefaultAsync(t => t.Id == transactionTypeId.Value, ct);
                if (tt != null)
                {
                    resolvedModule = tt.Module;
                    effectiveTransactionTypeId = tt.Id;
                    effectiveDocumentType ??= DeriveDocumentType(tt.Module, tt.BaseNature);
                }
            }

            // ── Authorized Print Profiles & Profile-level Field Hiding ──
            var authorizedProfiles = await GetAuthorizedProfilesAsync(ct);
            PrintProfileDto? activeProfile = null;
            if (printProfileId.HasValue && printProfileId.Value > 0)
            {
                activeProfile = authorizedProfiles.FirstOrDefault(p => p.Id == printProfileId.Value);
                if (activeProfile == null)
                {
                    await _auditService.LogFailedAsync(AuditScreenCode, AuditScreenName, AuditModuleName,
                        "PrintProfile", printProfileId.Value.ToString(), AuditAction.Print,
                        "محاولة استخدام نسخة طباعة (PrintProfile) غير مصرح بها.");
                    return new ResolvePrintTemplatesResponseDto
                    {
                        IsAuthorized = false,
                        HttpStatusCode = 403,
                        ErrorMessage = "لا تملك صلاحية استخدام نسخة الطباعة المطلوبة.",
                        ReportKey = normalizedKey
                    };
                }
            }

            var restrictedColumns = ComputeRestrictedColumns(normalizedKey, resolvedModule, out bool canViewPrice, out bool canViewCost);
            if (activeProfile != null)
            {
                if (activeProfile.HidePricesByDefault)
                {
                    canViewPrice = false;
                    foreach (var k in PriceRestrictedKeys) restrictedColumns.Add(k);
                }
                if (activeProfile.HideCostByDefault)
                {
                    canViewCost = false;
                    foreach (var k in CostRestrictedKeys) restrictedColumns.Add(k);
                }
            }

            var company = companyId > 0
                ? await _context.Companies.AsNoTracking().FirstOrDefaultAsync(c => c.Id == companyId, ct)
                : null;
            var branch = branchId > 0
                ? await _context.Branches.AsNoTracking().FirstOrDefaultAsync(b => b.Id == branchId, ct)
                : null;

            var templates = await _context.PrintTemplates
                .AsNoTracking()
                .Where(t => t.IsActive
                         && (t.CompanyId == null || t.CompanyId == companyId)
                         && (t.BranchId == null || t.BranchId == branchId)
                         && (t.ReportKey == normalizedKey
                             || (effectiveDocumentType != null && t.DocumentType == effectiveDocumentType)
                             || (effectiveTransactionTypeId != null && t.TransactionTypeId == effectiveTransactionTypeId)
                             || (effectiveReportType != null && t.ReportType == effectiveReportType)
                             || t.ReportKey == "GLOBAL_DEFAULT"))
                .OrderByDescending(t => t.TransactionTypeId == effectiveTransactionTypeId && effectiveTransactionTypeId != null)
                .ThenByDescending(t => t.PrintProfileId == printProfileId && printProfileId != null)
                .ThenByDescending(t => t.ReportKey == normalizedKey)
                .ThenByDescending(t => t.BranchId == branchId)
                .ThenByDescending(t => t.IsDefault)
                .ThenBy(t => t.NameAr)
                .ToListAsync(ct);

            bool MatchesScope(PrintTemplate t)
            {
                if (t.ReportKey.Equals("GLOBAL_DEFAULT", StringComparison.OrdinalIgnoreCase)) return false;
                if (t.TransactionTypeId.HasValue && t.TransactionTypeId != effectiveTransactionTypeId) return false;
                if (!string.IsNullOrWhiteSpace(t.DocumentSubType)
                    && !t.DocumentSubType.Equals(effectiveDocumentSubType, StringComparison.OrdinalIgnoreCase)) return false;
                if (!string.IsNullOrWhiteSpace(t.ReportType)
                    && !t.ReportType.Equals(effectiveReportType, StringComparison.OrdinalIgnoreCase)) return false;
                return true;
            }

            int? effProfileId = activeProfile?.Id;
            PrintTemplate? PickAtOrgLevel(int? targetCompany, int? targetBranch)
            {
                var pool = templates.Where(t => t.CompanyId == targetCompany && t.BranchId == targetBranch && MatchesScope(t)).ToList();
                if (pool.Count == 0) return null;

                // Deterministic specificity: TransactionType + SubType + Profile -> TransactionType + Profile -> TransactionType -> SubType + Profile -> SubType -> Profile -> Generic
                return (effectiveTransactionTypeId.HasValue && !string.IsNullOrWhiteSpace(effectiveDocumentSubType) && effProfileId.HasValue
                        ? pool.FirstOrDefault(t => t.TransactionTypeId == effectiveTransactionTypeId && string.Equals(t.DocumentSubType, effectiveDocumentSubType, StringComparison.OrdinalIgnoreCase) && t.PrintProfileId == effProfileId && t.IsDefault) : null)
                    ?? (effectiveTransactionTypeId.HasValue && effProfileId.HasValue
                        ? pool.FirstOrDefault(t => t.TransactionTypeId == effectiveTransactionTypeId && string.IsNullOrWhiteSpace(t.DocumentSubType) && t.PrintProfileId == effProfileId && t.IsDefault) : null)
                    ?? (effectiveTransactionTypeId.HasValue
                        ? pool.FirstOrDefault(t => t.TransactionTypeId == effectiveTransactionTypeId && t.PrintProfileId == null && t.IsDefault) : null)
                    ?? (effectiveTransactionTypeId.HasValue
                        ? pool.FirstOrDefault(t => t.TransactionTypeId == effectiveTransactionTypeId && t.PrintProfileId == null) : null)
                    ?? (!string.IsNullOrWhiteSpace(effectiveDocumentSubType) && effProfileId.HasValue
                        ? pool.FirstOrDefault(t => t.TransactionTypeId == null && string.Equals(t.DocumentSubType, effectiveDocumentSubType, StringComparison.OrdinalIgnoreCase) && t.PrintProfileId == effProfileId && t.IsDefault) : null)
                    ?? (!string.IsNullOrWhiteSpace(effectiveDocumentSubType)
                        ? pool.FirstOrDefault(t => t.TransactionTypeId == null && string.Equals(t.DocumentSubType, effectiveDocumentSubType, StringComparison.OrdinalIgnoreCase) && t.PrintProfileId == null && t.IsDefault) : null)
                    ?? (effProfileId.HasValue
                        ? pool.FirstOrDefault(t => t.TransactionTypeId == null && string.IsNullOrWhiteSpace(t.DocumentSubType) && t.PrintProfileId == effProfileId && t.IsDefault) : null)
                    ?? pool.FirstOrDefault(t => t.TransactionTypeId == null && string.IsNullOrWhiteSpace(t.DocumentSubType) && t.PrintProfileId == null && t.IsDefault)
                    ?? pool.FirstOrDefault(t => t.TransactionTypeId == null && string.IsNullOrWhiteSpace(t.DocumentSubType) && t.PrintProfileId == null);
            }

            PrintTemplate? selected = null;
            if (templateId.HasValue && templateId.Value > 0)
            {
                selected = templates.FirstOrDefault(t => t.Id == templateId.Value);
            }

            // 1. Branch -> 2. Company -> 3. Global (exact scope) -> 4. GLOBAL_DEFAULT (Branch -> Company -> Global)
            selected ??= (branchId > 0 ? PickAtOrgLevel(companyId > 0 ? companyId : null, branchId) : null)
                      ?? (companyId > 0 ? PickAtOrgLevel(companyId, null) : null)
                      ?? PickAtOrgLevel(null, null)
                      ?? templates.FirstOrDefault(t => t.ReportKey == "GLOBAL_DEFAULT" && t.CompanyId == companyId && t.BranchId == branchId && t.IsDefault)
                      ?? templates.FirstOrDefault(t => t.ReportKey == "GLOBAL_DEFAULT" && t.CompanyId == companyId && t.BranchId == null && t.IsDefault)
                      ?? templates.FirstOrDefault(t => t.ReportKey == "GLOBAL_DEFAULT" && t.CompanyId == null && t.BranchId == null && t.IsDefault)
                      ?? templates.FirstOrDefault(t => t.ReportKey == "GLOBAL_DEFAULT");

            var effectiveConfig = selected != null
                ? DeserializeConfig(selected.ConfigJson)
                : PrintTemplateConfigDto.CreateDefault();
            FilterRestrictedColumns(effectiveConfig, restrictedColumns);

            var availableDtos = templates
                .Where(t => !t.PrintProfileId.HasValue || authorizedProfiles.Any(p => p.Id == t.PrintProfileId.Value))
                .Select(t =>
                {
                    var dto = ToDetailDto(t);
                    FilterRestrictedColumns(dto.Config, restrictedColumns);
                    return dto;
                }).ToList();

            return new ResolvePrintTemplatesResponseDto
            {
                IsAuthorized = true,
                HttpStatusCode = 200,
                ReportKey = normalizedKey,
                DocumentType = effectiveDocumentType,
                TransactionTypeId = effectiveTransactionTypeId,
                DocumentSubType = effectiveDocumentSubType,
                ReportType = effectiveReportType,
                ActiveProfileId = activeProfile?.Id,
                ActiveTemplateId = selected?.Id,
                CompanyName = company?.LocalizedName ?? _currentUser.CompanyName ?? "ERP 2026",
                BranchName = branch?.LocalizedName ?? _currentUser.BranchName ?? "",
                CompanyAddress = company?.LocalizedAddress,
                CompanyPhone = company?.Phone,
                CompanyTaxNumber = company?.TaxNumber,
                PrintedBy = _currentUser.Username ?? "",
                CanQuickCustomize = _currentUser.HasPermission("SystemSettings.PrintTemplates.QuickCustomize")
                                 || _currentUser.HasPermission("SystemSettings.PrintTemplates.Edit"),
                CanDesign = _currentUser.HasPermission("SystemSettings.PrintTemplates.Edit"),
                CanManageCompanyScope = CanManageCompanyScope(companyId),
                CanManageGlobalScope = CanManageGlobalScope(),
                CanViewPrice = canViewPrice,
                CanViewCost = canViewCost,
                RestrictedColumnKeys = restrictedColumns.ToList(),
                AvailableProfiles = authorizedProfiles,
                EffectiveConfig = effectiveConfig,
                AvailableTemplates = availableDtos
            };
        }

        public async Task<(bool Success, string Message, int Id, string? RowVersionBase64)> SaveAsync(
            SavePrintTemplateRequestDto request,
            CancellationToken ct = default)
        {
            if (request == null || string.IsNullOrWhiteSpace(request.NameAr))
                return (false, "يرجى إدخال اسم القالب.", 0, null);

            if (string.IsNullOrWhiteSpace(request.ReportKey))
                request.ReportKey = "GLOBAL_DEFAULT";

            int companyId = _currentUser.CompanyId;
            int branchId = _currentUser.BranchId;
            int? requestedBranchId = request.ScopeToCurrentBranchOnly && branchId > 0 ? branchId : null;
            string userId = _currentUser.UserId ?? "system";

            // Normalize DocumentType / TransactionTypeId / DocumentSubType / ReportType / PrintProfileId
            int? normalizedTxTypeId = request.TransactionTypeId.HasValue && request.TransactionTypeId.Value > 0 ? request.TransactionTypeId.Value : null;
            string? normalizedDocType = string.IsNullOrWhiteSpace(request.DocumentType) ? null : request.DocumentType.Trim();
            string? normalizedSubType = string.IsNullOrWhiteSpace(request.DocumentSubType) ? null : request.DocumentSubType.Trim();
            string? normalizedReportType = string.IsNullOrWhiteSpace(request.ReportType) ? DeriveReportTypeFromKey(request.ReportKey) : request.ReportType.Trim();
            int? normalizedProfileId = request.PrintProfileId.HasValue && request.PrintProfileId.Value > 0 ? request.PrintProfileId.Value : null;

            if (normalizedTxTypeId.HasValue)
            {
                var tt = await _context.TransactionTypes.AsNoTracking()
                    .FirstOrDefaultAsync(t => t.Id == normalizedTxTypeId.Value, ct);
                if (tt == null)
                    return (false, "نوع الحركة المحدد غير موجود.", request.Id, null);
                normalizedDocType = DeriveDocumentType(tt.Module, tt.BaseNature);
                normalizedReportType = null;
            }
            else if (request.ReportKey.Equals("CashBankVouchers.Print", StringComparison.OrdinalIgnoreCase))
            {
                normalizedDocType ??= "CashBankVoucher";
                normalizedReportType = null;
            }
            else if (request.ReportKey.Equals("JournalEntries.Details", StringComparison.OrdinalIgnoreCase))
            {
                normalizedDocType ??= "JournalEntry";
                normalizedReportType = null;
            }
            else if (request.ReportKey.Equals("Documents.Details", StringComparison.OrdinalIgnoreCase))
            {
                normalizedDocType ??= "UniversalDocument";
                normalizedReportType = null;
            }

            if (normalizedProfileId.HasValue)
            {
                var prof = await _context.PrintProfiles.AsNoTracking()
                    .FirstOrDefaultAsync(p => p.Id == normalizedProfileId.Value && p.IsActive, ct);
                if (prof == null || !IsProfileAuthorized(prof))
                    return (false, "نسخة الطباعة (PrintProfile) غير موجودة أو غير مصرح بها.", request.Id, null);
            }

            // ── Strict Configuration Validation & Sanitization ──
            var (isValidConfig, configError, sanitizedConfig) = ValidateAndSanitizeConfig(
                request.Config ?? PrintTemplateConfigDto.CreateDefault());
            if (!isValidConfig)
            {
                await _auditService.LogFailedAsync(AuditScreenCode, AuditScreenName, AuditModuleName,
                    AuditEntityName, request.Id > 0 ? request.Id.ToString() : null,
                    request.Id > 0 ? AuditAction.Update : AuditAction.Create,
                    configError ?? "إعدادات القالب غير آمنة.");
                return (false, configError ?? "تحتوي إعدادات القالب على قيم غير آمنة.", request.Id, null);
            }

            var configJson = JsonSerializer.Serialize(sanitizedConfig, JsonOptions);
            if (Encoding.UTF8.GetByteCount(configJson) > MaxConfigJsonBytes)
            {
                return (false, "حجم إعدادات القالب يتجاوز الحد المسموح (64 كيلوبايت).", request.Id, null);
            }

            bool isInMemory = string.Equals(
                _context.Database.ProviderName,
                "Microsoft.EntityFrameworkCore.InMemory",
                StringComparison.Ordinal);

            try
            {
                PrintTemplate entity;
                object? oldAuditSnapshot = null;
                bool isUpdate = request.Id > 0;

                if (isUpdate)
                {
                    // ── Mandatory RowVersion Validation on Edit ──
                    if (string.IsNullOrWhiteSpace(request.RowVersionBase64))
                    {
                        await _auditService.LogFailedAsync(AuditScreenCode, AuditScreenName, AuditModuleName,
                            AuditEntityName, request.Id.ToString(), AuditAction.Update,
                            "محاولة تعديل قالب بدون RowVersionBase64.");
                        return (false, "بيانات التزامن (RowVersion) مطلوبة لتحديث القالب.", request.Id, null);
                    }

                    byte[] clientRv;
                    try
                    {
                        clientRv = Convert.FromBase64String(request.RowVersionBase64.Trim());
                    }
                    catch (FormatException)
                    {
                        return (false, "قيمة التزامن (RowVersion) غير صالحة.", request.Id, null);
                    }

                    if (clientRv.Length != 8)
                    {
                        return (false, "قيمة التزامن (RowVersion) غير صالحة.", request.Id, null);
                    }

                    entity = await _context.PrintTemplates
                        .FirstOrDefaultAsync(t => t.Id == request.Id, ct);

                    if (entity == null || !CanManageTemplate(entity))
                    {
                        await _auditService.LogFailedAsync(AuditScreenCode, AuditScreenName, AuditModuleName,
                            AuditEntityName, request.Id.ToString(), AuditAction.Update,
                            "محاولة غير مصرح بها لتعديل قالب خارج نطاق الصلاحية.");
                        return (false, "القالب المطلوب غير موجود أو لا تملك صلاحية تعديله.", 0, null);
                    }

                    // Validate scope change authorization (never silently overwrite CompanyId or BranchId)
                    if (entity.CompanyId == null)
                    {
                        // Global template stays global; only global admin can reach here
                        if (request.ScopeToCurrentBranchOnly)
                        {
                            return (false, "لا يمكن تحويل القالب العام إلى قالب فرع أثناء التعديل؛ يمكنك نسخه بدلاً من ذلك.", entity.Id, null);
                        }
                    }
                    else
                    {
                        int? targetBranchId = requestedBranchId;
                        if (targetBranchId != entity.BranchId)
                        {
                            bool canMoveToTarget = targetBranchId == null
                                ? CanManageCompanyScope(entity.CompanyId.Value)
                                : CanManageBranchScope(entity.CompanyId, targetBranchId.Value);

                            if (!canMoveToTarget)
                            {
                                await _auditService.LogFailedAsync(AuditScreenCode, AuditScreenName, AuditModuleName,
                                    AuditEntityName, entity.Id.ToString(), AuditAction.Update,
                                    $"محاولة غير مصرح بها لتغيير نطاق القالب من BranchId={entity.BranchId} إلى {targetBranchId}.");
                                return (false, "لا تملك صلاحية تغيير نطاق هذا القالب.", entity.Id, null);
                            }
                            entity.BranchId = targetBranchId;
                        }
                    }

                    // Explicit concurrency verification (works on both SQL Server and EF InMemory)
                    if (entity.RowVersion != null && entity.RowVersion.Length > 0 && !entity.RowVersion.SequenceEqual(clientRv))
                    {
                        await _auditService.LogFailedAsync(AuditScreenCode, AuditScreenName, AuditModuleName,
                            AuditEntityName, entity.Id.ToString(), AuditAction.Update,
                            "تعارض تزامن (RowVersion mismatch) أثناء تعديل القالب.");
                        return (false, "تم تعديل السجل بواسطة مستخدم آخر. يرجى إعادة التحميل.", entity.Id, null);
                    }

                    _context.Entry(entity).Property(x => x.RowVersion).OriginalValue = clientRv;

                    oldAuditSnapshot = new
                    {
                        entity.Id,
                        entity.ReportKey,
                        entity.DocumentType,
                        entity.TransactionTypeId,
                        entity.DocumentSubType,
                        entity.ReportType,
                        entity.PrintProfileId,
                        entity.NameAr,
                        entity.NameEn,
                        entity.CompanyId,
                        entity.BranchId,
                        entity.IsDefault,
                        entity.IsActive,
                        entity.IsApproved
                    };

                    entity.ReportKey = request.ReportKey.Trim();
                    entity.DocumentType = normalizedDocType;
                    entity.TransactionTypeId = normalizedTxTypeId;
                    entity.DocumentSubType = normalizedSubType;
                    entity.ReportType = normalizedReportType;
                    entity.PrintProfileId = normalizedProfileId;
                    entity.NameAr = request.NameAr.Trim();
                    entity.NameEn = string.IsNullOrWhiteSpace(request.NameEn) ? null : request.NameEn.Trim();
                    entity.Description = string.IsNullOrWhiteSpace(request.Description) ? null : request.Description.Trim();
                    // Never silently overwrite entity.CompanyId
                    entity.IsActive = request.IsActive;
                    entity.IsDefault = request.IsActive && request.IsDefault;
                    entity.DefaultScopeKey = BuildDefaultScopeKey(entity);
                    entity.ConfigJson = configJson;
                    entity.UpdatedAt = DateTime.UtcNow;
                    entity.UpdatedByUserId = userId;

                    if (isInMemory)
                    {
                        entity.RowVersion = GenerateInMemoryRowVersion();
                    }
                }
                else
                {
                    // ── Create Scope Authorization ──
                    int? targetCompanyId = companyId > 0 ? companyId : null;
                    int? targetBranchId = requestedBranchId;

                    if (targetCompanyId == null)
                    {
                        if (!CanManageGlobalScope())
                        {
                            await _auditService.LogFailedAsync(AuditScreenCode, AuditScreenName, AuditModuleName,
                                AuditEntityName, null, AuditAction.Create,
                                "محاولة غير مصرح بها لإنشاء قالب عام.");
                            return (false, "لا تملك صلاحية إنشاء قالب عام للنظام.", 0, null);
                        }
                        targetBranchId = null;
                    }
                    else if (targetBranchId == null)
                    {
                        if (!CanManageCompanyScope(targetCompanyId.Value))
                        {
                            await _auditService.LogFailedAsync(AuditScreenCode, AuditScreenName, AuditModuleName,
                                AuditEntityName, null, AuditAction.Create,
                                "محاولة غير مصرح بها لإنشاء قالب على مستوى الشركة من مستخدم مقيد بفرع.");
                            return (false, "لا تملك صلاحية إنشاء قالب على مستوى الشركة؛ يرجى تفعيل خيار تخصيص للفرع الحالي فقط.", 0, null);
                        }
                    }
                    else if (!CanManageBranchScope(targetCompanyId, targetBranchId.Value))
                    {
                        await _auditService.LogFailedAsync(AuditScreenCode, AuditScreenName, AuditModuleName,
                            AuditEntityName, null, AuditAction.Create,
                            $"محاولة غير مصرح بها لإنشاء قالب للفرع {targetBranchId}.");
                        return (false, "لا تملك صلاحية إنشاء قالب لهذا الفرع.", 0, null);
                    }

                    entity = new PrintTemplate
                    {
                        ReportKey = request.ReportKey.Trim(),
                        DocumentType = normalizedDocType,
                        TransactionTypeId = normalizedTxTypeId,
                        DocumentSubType = normalizedSubType,
                        ReportType = normalizedReportType,
                        PrintProfileId = normalizedProfileId,
                        NameAr = request.NameAr.Trim(),
                        NameEn = string.IsNullOrWhiteSpace(request.NameEn) ? null : request.NameEn.Trim(),
                        Description = string.IsNullOrWhiteSpace(request.Description) ? null : request.Description.Trim(),
                        CompanyId = targetCompanyId,
                        BranchId = targetBranchId,
                        IsActive = request.IsActive,
                        IsDefault = request.IsActive && request.IsDefault,
                        ConfigJson = configJson,
                        CreatedAt = DateTime.UtcNow,
                        CreatedByUserId = userId
                    };
                    entity.DefaultScopeKey = BuildDefaultScopeKey(entity);

                    if (isInMemory)
                    {
                        entity.RowVersion = GenerateInMemoryRowVersion();
                    }

                    _context.PrintTemplates.Add(entity);
                }

                if (entity.IsDefault && entity.IsActive)
                {
                    var others = await _context.PrintTemplates
                        .Where(t => t.Id != entity.Id
                                 && t.ReportKey == entity.ReportKey
                                 && t.DocumentType == entity.DocumentType
                                 && t.TransactionTypeId == entity.TransactionTypeId
                                 && t.DocumentSubType == entity.DocumentSubType
                                 && t.ReportType == entity.ReportType
                                 && t.PrintProfileId == entity.PrintProfileId
                                 && t.CompanyId == entity.CompanyId
                                 && t.BranchId == entity.BranchId
                                 && t.IsDefault)
                        .ToListAsync(ct);

                    foreach (var other in others)
                    {
                        other.IsDefault = false;
                        other.DefaultScopeKey = null;
                        other.UpdatedAt = DateTime.UtcNow;
                        other.UpdatedByUserId = userId;
                    }
                    entity.DefaultScopeKey = BuildDefaultScopeKey(entity);
                }
                else
                {
                    entity.DefaultScopeKey = null;
                }

                await _context.SaveChangesAsync(ct);

                var newAuditSnapshot = new
                {
                    entity.Id,
                    entity.ReportKey,
                    entity.NameAr,
                    entity.NameEn,
                    entity.CompanyId,
                    entity.BranchId,
                    entity.IsDefault,
                    entity.IsActive
                };

                if (isUpdate)
                {
                    await _auditService.LogUpdateAsync(AuditScreenCode, AuditScreenName, AuditModuleName,
                        AuditEntityName, entity.Id.ToString(), oldAuditSnapshot!, newAuditSnapshot,
                        $"تحديث قالب الطباعة: {entity.NameAr}");
                }
                else
                {
                    await _auditService.LogCreateAsync(AuditScreenCode, AuditScreenName, AuditModuleName,
                        AuditEntityName, entity.Id.ToString(), newAuditSnapshot,
                        $"إنشاء قالب طباعة جديد: {entity.NameAr}");
                }

                var rv = entity.RowVersion != null && entity.RowVersion.Length > 0
                    ? Convert.ToBase64String(entity.RowVersion)
                    : null;

                return (true, "تم حفظ قالب الطباعة بنجاح.", entity.Id, rv);
            }
            catch (DbUpdateConcurrencyException)
            {
                await _auditService.LogFailedAsync(AuditScreenCode, AuditScreenName, AuditModuleName,
                    AuditEntityName, request.Id.ToString(), AuditAction.Update,
                    "تعارض تزامن (DbUpdateConcurrencyException) أثناء تعديل القالب.");
                return (false, "تم تعديل السجل بواسطة مستخدم آخر. يرجى إعادة التحميل.", request.Id, null);
            }
        }

        public async Task<(bool Success, string Message)> SetDefaultAsync(int id, CancellationToken ct = default)
        {
            string userId = _currentUser.UserId ?? "system";

            var entity = await _context.PrintTemplates
                .FirstOrDefaultAsync(t => t.Id == id, ct);

            if (entity == null || !CanManageTemplate(entity))
            {
                await _auditService.LogFailedAsync(AuditScreenCode, AuditScreenName, AuditModuleName,
                    AuditEntityName, id.ToString(), AuditAction.Update,
                    "محاولة غير مصرح بها لتعيين قالب كافتراضي.");
                return (false, "القالب غير موجود أو لا تملك صلاحية تعديله.");
            }

            if (!entity.IsActive)
            {
                return (false, "لا يمكن تعيين قالب مؤرشف كافتراضي.");
            }

            var oldSnapshot = new { entity.Id, entity.ReportKey, entity.IsDefault, entity.IsActive };

            var others = await _context.PrintTemplates
                .Where(t => t.Id != entity.Id
                         && t.ReportKey == entity.ReportKey
                         && t.DocumentType == entity.DocumentType
                         && t.TransactionTypeId == entity.TransactionTypeId
                         && t.DocumentSubType == entity.DocumentSubType
                         && t.ReportType == entity.ReportType
                         && t.PrintProfileId == entity.PrintProfileId
                         && t.CompanyId == entity.CompanyId
                         && t.BranchId == entity.BranchId
                         && t.IsDefault)
                .ToListAsync(ct);

            foreach (var other in others)
            {
                other.IsDefault = false;
                other.DefaultScopeKey = null;
                other.UpdatedAt = DateTime.UtcNow;
                other.UpdatedByUserId = userId;
            }

            entity.IsDefault = true;
            entity.DefaultScopeKey = BuildDefaultScopeKey(entity);
            entity.UpdatedAt = DateTime.UtcNow;
            entity.UpdatedByUserId = userId;

            await _context.SaveChangesAsync(ct);

            await _auditService.LogUpdateAsync(AuditScreenCode, AuditScreenName, AuditModuleName,
                AuditEntityName, entity.Id.ToString(), oldSnapshot,
                new { entity.Id, entity.ReportKey, entity.TransactionTypeId, entity.PrintProfileId, entity.IsDefault, entity.IsActive },
                $"تعيين القالب كافتراضي: {entity.NameAr}");

            return (true, "تم تعيين القالب كافتراضي بنجاح.");
        }

        public async Task<(bool Success, string Message, string? RowVersionBase64)> ApproveAsync(
            int id,
            string? rowVersionBase64,
            CancellationToken ct = default)
        {
            string userId = _currentUser.UserId ?? "system";

            if (string.IsNullOrWhiteSpace(rowVersionBase64))
                return (false, "بيانات التزامن (RowVersion) مطلوبة لاعتماد القالب.", null);

            byte[] clientRv;
            try
            {
                clientRv = Convert.FromBase64String(rowVersionBase64.Trim());
            }
            catch (FormatException)
            {
                return (false, "قيمة التزامن (RowVersion) غير صالحة.", null);
            }
            if (clientRv.Length != 8)
                return (false, "قيمة التزامن (RowVersion) غير صالحة.", null);

            var entity = await _context.PrintTemplates.FirstOrDefaultAsync(t => t.Id == id, ct);
            if (entity == null || !CanManageTemplate(entity))
            {
                await _auditService.LogFailedAsync(AuditScreenCode, AuditScreenName, AuditModuleName,
                    AuditEntityName, id.ToString(), AuditAction.Approve,
                    "محاولة غير مصرح بها لاعتماد قالب خارج نطاق الصلاحية.");
                return (false, "القالب غير موجود أو لا تملك صلاحية اعتماده.", null);
            }

            if (!entity.IsActive)
                return (false, "لا يمكن اعتماد قالب مؤرشف.", null);

            if (entity.RowVersion != null && entity.RowVersion.Length > 0 && !entity.RowVersion.SequenceEqual(clientRv))
                return (false, "تم تعديل السجل بواسطة مستخدم آخر. يرجى إعادة التحميل.", null);

            _context.Entry(entity).Property(x => x.RowVersion).OriginalValue = clientRv;

            var oldSnapshot = new { entity.Id, entity.NameAr, entity.IsApproved, entity.ApprovedAt, entity.ApprovedByUserId };
            entity.IsApproved = true;
            entity.ApprovedAt = DateTime.UtcNow;
            entity.ApprovedByUserId = userId;
            entity.UpdatedAt = DateTime.UtcNow;
            entity.UpdatedByUserId = userId;

            if (string.Equals(_context.Database.ProviderName, "Microsoft.EntityFrameworkCore.InMemory", StringComparison.Ordinal))
            {
                entity.RowVersion = GenerateInMemoryRowVersion();
            }

            try
            {
                await _context.SaveChangesAsync(ct);
            }
            catch (DbUpdateConcurrencyException)
            {
                return (false, "تم تعديل السجل بواسطة مستخدم آخر. يرجى إعادة التحميل.", null);
            }

            await _auditService.LogAsync(new AuditLogEntry
            {
                ScreenCode = AuditScreenCode,
                ScreenName = AuditScreenName,
                ModuleName = AuditModuleName,
                EntityName = AuditEntityName,
                EntityId = entity.Id.ToString(),
                Action = AuditAction.Approve,
                Description = $"اعتماد قالب الطباعة: {entity.NameAr}",
                OldValues = oldSnapshot,
                NewValues = new { entity.Id, entity.NameAr, entity.IsApproved, entity.ApprovedAt, entity.ApprovedByUserId },
                Success = true
            });

            var rv = entity.RowVersion != null && entity.RowVersion.Length > 0
                ? Convert.ToBase64String(entity.RowVersion)
                : null;
            return (true, "تم اعتماد قالب الطباعة بنجاح.", rv);
        }

        public async Task<(bool Success, string Message, int NewId)> CloneAsync(int id, string? newNameAr = null, CancellationToken ct = default)
        {
            int companyId = _currentUser.CompanyId;
            int branchId = _currentUser.BranchId;
            string userId = _currentUser.UserId ?? "system";

            var source = await _context.PrintTemplates
                .AsNoTracking()
                .FirstOrDefaultAsync(t => t.Id == id
                    && (t.CompanyId == null || t.CompanyId == companyId)
                    && (t.BranchId == null || t.BranchId == branchId), ct);

            if (source == null)
                return (false, "القالب المصدر غير موجود.", 0);

            // Cloned template always lands in the user's own authorized scope
            int? targetCompanyId = companyId > 0 ? companyId : (CanManageGlobalScope() ? null : source.CompanyId);
            int? targetBranchId = _currentUser.HasAllBranches
                ? source.BranchId
                : (branchId > 0 ? branchId : source.BranchId);

            if (targetBranchId == null && targetCompanyId.HasValue && !CanManageCompanyScope(targetCompanyId.Value))
            {
                targetBranchId = branchId > 0 ? branchId : null;
            }

            var copy = new PrintTemplate
            {
                ReportKey = source.ReportKey,
                DocumentType = source.DocumentType,
                TransactionTypeId = source.TransactionTypeId,
                DocumentSubType = source.DocumentSubType,
                ReportType = source.ReportType,
                PrintProfileId = source.PrintProfileId,
                NameAr = string.IsNullOrWhiteSpace(newNameAr) ? $"{source.NameAr} (نسخة)" : newNameAr.Trim(),
                NameEn = string.IsNullOrWhiteSpace(source.NameEn) ? null : $"{source.NameEn} (Copy)",
                Description = source.Description,
                CompanyId = targetCompanyId,
                BranchId = targetBranchId,
                IsDefault = false,
                DefaultScopeKey = null,
                IsActive = true,
                IsApproved = false,
                ConfigJson = source.ConfigJson,
                CreatedAt = DateTime.UtcNow,
                CreatedByUserId = userId
            };

            if (string.Equals(_context.Database.ProviderName, "Microsoft.EntityFrameworkCore.InMemory", StringComparison.Ordinal))
            {
                copy.RowVersion = GenerateInMemoryRowVersion();
            }

            _context.PrintTemplates.Add(copy);
            await _context.SaveChangesAsync(ct);

            await _auditService.LogCreateAsync(AuditScreenCode, AuditScreenName, AuditModuleName,
                AuditEntityName, copy.Id.ToString(),
                new { copy.Id, SourceId = source.Id, copy.ReportKey, copy.NameAr, copy.CompanyId, copy.BranchId },
                $"نسخ قالب الطباعة من #{source.Id}: {copy.NameAr}");

            return (true, "تم نسخ القالب بنجاح.", copy.Id);
        }

        public async Task<(bool Success, string Message)> DeleteAsync(int id, CancellationToken ct = default)
        {
            string userId = _currentUser.UserId ?? "system";

            var entity = await _context.PrintTemplates
                .FirstOrDefaultAsync(t => t.Id == id, ct);

            if (entity == null || !CanManageTemplate(entity))
            {
                await _auditService.LogFailedAsync(AuditScreenCode, AuditScreenName, AuditModuleName,
                    AuditEntityName, id.ToString(), AuditAction.Delete,
                    "محاولة غير مصرح بها لأرشفة/حذف قالب خارج نطاق الصلاحية.");
                return (false, "القالب غير موجود أو لا تملك صلاحية أرشفته.");
            }

            var oldSnapshot = new
            {
                entity.Id,
                entity.ReportKey,
                entity.NameAr,
                entity.CompanyId,
                entity.BranchId,
                entity.IsDefault,
                entity.IsActive
            };

            // Archive instead of physical deletion using existing IsActive & IsDefault fields
            entity.IsActive = false;
            entity.IsDefault = false;
            entity.DefaultScopeKey = null;
            entity.UpdatedAt = DateTime.UtcNow;
            entity.UpdatedByUserId = userId;

            if (string.Equals(_context.Database.ProviderName, "Microsoft.EntityFrameworkCore.InMemory", StringComparison.Ordinal))
            {
                entity.RowVersion = GenerateInMemoryRowVersion();
            }

            await _context.SaveChangesAsync(ct);

            await _auditService.LogDeleteAsync(AuditScreenCode, AuditScreenName, AuditModuleName,
                AuditEntityName, entity.Id.ToString(), oldSnapshot,
                $"أرشفة قالب الطباعة: {entity.NameAr}");

            return (true, "تم أرشفة القالب وإلغاء تفعيله بنجاح.");
        }

        public async Task LogPrintAsync(
            string reportKey,
            int? templateId = null,
            int? documentId = null,
            bool isReprint = false,
            CancellationToken ct = default)
        {
            await _auditService.LogAsync(new AuditLogEntry
            {
                ScreenCode = AuditScreenCode,
                ScreenName = AuditScreenName,
                ModuleName = AuditModuleName,
                EntityName = documentId.HasValue ? "DocumentPrint" : AuditEntityName,
                EntityId = (documentId ?? templateId)?.ToString(),
                Action = AuditAction.Print,
                Description = isReprint
                    ? $"إعادة طباعة ({reportKey}) باستخدام القالب #{templateId?.ToString() ?? "default"}"
                    : $"طباعة ({reportKey}) باستخدام القالب #{templateId?.ToString() ?? "default"}",
                NewValues = new
                {
                    ReportKey = reportKey,
                    TemplateId = templateId,
                    DocumentId = documentId,
                    IsReprint = isReprint,
                    CompanyId = _currentUser.CompanyId,
                    BranchId = _currentUser.BranchId,
                    TimestampUtc = DateTime.UtcNow
                },
                Success = true
            });
        }

        // ═══════════ DTO MAPPING & STRICT SANITIZATION ═══════════

        private static byte[] GenerateInMemoryRowVersion()
        {
            return Guid.NewGuid().ToByteArray().Take(8).ToArray();
        }

        private static PrintTemplateDetailDto ToDetailDto(PrintTemplate entity) => new()
        {
            Id = entity.Id,
            RowVersionBase64 = entity.RowVersion != null && entity.RowVersion.Length > 0
                ? Convert.ToBase64String(entity.RowVersion)
                : null,
            ReportKey = entity.ReportKey,
            DocumentType = entity.DocumentType,
            TransactionTypeId = entity.TransactionTypeId,
            DocumentSubType = entity.DocumentSubType,
            ReportType = entity.ReportType,
            PrintProfileId = entity.PrintProfileId,
            NameAr = entity.NameAr,
            NameEn = entity.NameEn,
            Description = entity.Description,
            CompanyId = entity.CompanyId,
            BranchId = entity.BranchId,
            IsDefault = entity.IsDefault,
            IsActive = entity.IsActive,
            IsApproved = entity.IsApproved,
            ApprovedAt = entity.ApprovedAt,
            Config = DeserializeConfig(entity.ConfigJson)
        };

        private static PrintTemplateConfigDto DeserializeConfig(string? json)
        {
            if (string.IsNullOrWhiteSpace(json))
                return PrintTemplateConfigDto.CreateDefault();

            try
            {
                var parsed = JsonSerializer.Deserialize<PrintTemplateConfigDto>(json, JsonOptions)
                    ?? PrintTemplateConfigDto.CreateDefault();
                return CoerceSafeDefaults(parsed);
            }
            catch
            {
                return PrintTemplateConfigDto.CreateDefault();
            }
        }

        public static bool IsSafeLogoUrl(string? url)
        {
            if (string.IsNullOrWhiteSpace(url)) return true;
            var trimmed = url.Trim();
            if (trimmed.Length > 300) return false;
            if (trimmed.Contains("..") || trimmed.Contains('\\') || trimmed.Contains(':')
                || trimmed.Contains('?') || trimmed.Contains('#') || trimmed.Any(char.IsWhiteSpace)
                || trimmed.Any(char.IsControl))
            {
                return false;
            }

            bool hasAllowedPrefix = AllowedLogoPathPrefixes.Any(p => trimmed.StartsWith(p, StringComparison.OrdinalIgnoreCase));
            if (!hasAllowedPrefix) return false;

            return AllowedLogoExtensions.Any(ext => trimmed.EndsWith(ext, StringComparison.OrdinalIgnoreCase));
        }

        private static bool ContainsUnsafeCssToken(string? val)
        {
            if (string.IsNullOrEmpty(val)) return false;
            return val.Contains('<') || val.Contains('>') || val.Contains(';')
                || val.Contains('"') || val.Contains('\'') || val.Contains('(')
                || val.Contains(')') || val.Contains("url", StringComparison.OrdinalIgnoreCase)
                || val.Contains("expression", StringComparison.OrdinalIgnoreCase)
                || val.Contains("javascript", StringComparison.OrdinalIgnoreCase);
        }

        private static (bool IsValid, string? Error, PrintTemplateConfigDto Sanitized) ValidateAndSanitizeConfig(PrintTemplateConfigDto cfg)
        {
            if (string.IsNullOrWhiteSpace(cfg.PrimaryColor) || !HexColorRegex.IsMatch(cfg.PrimaryColor.Trim()))
                return (false, "قيمة اللون الأساسي (PrimaryColor) غير صالحة. يجب أن تكون بصيغة #RRGGBB.", cfg);
            if (string.IsNullOrWhiteSpace(cfg.AccentColor) || !HexColorRegex.IsMatch(cfg.AccentColor.Trim()))
                return (false, "قيمة اللون الثانوي (AccentColor) غير صالحة. يجب أن تكون بصيغة #RRGGBB.", cfg);
            if (string.IsNullOrWhiteSpace(cfg.HeaderBgColor) || !HexColorRegex.IsMatch(cfg.HeaderBgColor.Trim()))
                return (false, "قيمة لون خلفية الترويسة (HeaderBgColor) غير صالحة. يجب أن تكون بصيغة #RRGGBB.", cfg);

            if (string.IsNullOrWhiteSpace(cfg.FontFamily) || !AllowedFonts.Contains(cfg.FontFamily.Trim()))
                return (false, "نوع الخط غير مدعوم أو غير مسموح به.", cfg);

            if (!IsSafeLogoUrl(cfg.LogoUrl))
                return (false, "رابط الشعار (LogoUrl) غير صالح أو غير آمن. يُسمح فقط بملفات PNG/JPG/WebP المحلية.", cfg);

            if (ContainsUnsafeCssToken(cfg.PaperSize) || ContainsUnsafeCssToken(cfg.Orientation)
                || ContainsUnsafeCssToken(cfg.Theme) || ContainsUnsafeCssToken(cfg.TableBorderStyle)
                || ContainsUnsafeCssToken(cfg.LogoPosition) || ContainsUnsafeCssToken(cfg.PartyLayoutColumns)
                || ContainsUnsafeCssToken(cfg.PartyBoxPlacement))
            {
                return (false, "إعدادات القالب تحتوي على رموز غير مسموح بها.", cfg);
            }

            if (cfg.Columns != null)
            {
                if (cfg.Columns.Count > MaxColumnsCount)
                    return (false, $"عدد الأعمدة يتجاوز الحد المسموح ({MaxColumnsCount}).", cfg);

                foreach (var col in cfg.Columns)
                {
                    if (!string.IsNullOrWhiteSpace(col.Width) && !SafeColumnWidthRegex.IsMatch(col.Width.Trim()))
                        return (false, $"عرض العمود ({col.Width}) غير صالح.", cfg);
                    if (!string.IsNullOrWhiteSpace(col.Align) && !AllowedAlignments.Contains(col.Align.Trim()))
                        return (false, $"محاذاة العمود ({col.Align}) غير صالحة.", cfg);
                }
            }

            if (cfg.Signatures != null && cfg.Signatures.Count > MaxSignaturesCount)
                return (false, $"عدد خانات التوقيع يتجاوز الحد المسموح ({MaxSignaturesCount}).", cfg);

            if (cfg.PartyFields != null && cfg.PartyFields.Count > MaxPartyFieldsCount)
                return (false, $"عدد حقول الطرف التجاري يتجاوز الحد المسموح ({MaxPartyFieldsCount}).", cfg);

            return (true, null, CoerceSafeDefaults(cfg));
        }

        private static PrintTemplateConfigDto CoerceSafeDefaults(PrintTemplateConfigDto cfg)
        {
            cfg.PrimaryColor = !string.IsNullOrWhiteSpace(cfg.PrimaryColor) && HexColorRegex.IsMatch(cfg.PrimaryColor.Trim())
                ? cfg.PrimaryColor.Trim() : "#0d6efd";
            cfg.AccentColor = !string.IsNullOrWhiteSpace(cfg.AccentColor) && HexColorRegex.IsMatch(cfg.AccentColor.Trim())
                ? cfg.AccentColor.Trim() : "#1e293b";
            cfg.HeaderBgColor = !string.IsNullOrWhiteSpace(cfg.HeaderBgColor) && HexColorRegex.IsMatch(cfg.HeaderBgColor.Trim())
                ? cfg.HeaderBgColor.Trim() : "#f1f5f9";

            cfg.FontFamily = !string.IsNullOrWhiteSpace(cfg.FontFamily) && AllowedFonts.Contains(cfg.FontFamily.Trim())
                ? AllowedFonts.First(f => f.Equals(cfg.FontFamily.Trim(), StringComparison.OrdinalIgnoreCase))
                : "Cairo";
            cfg.PaperSize = !string.IsNullOrWhiteSpace(cfg.PaperSize) && AllowedPaperSizes.Contains(cfg.PaperSize.Trim())
                ? AllowedPaperSizes.First(p => p.Equals(cfg.PaperSize.Trim(), StringComparison.OrdinalIgnoreCase))
                : "A4";
            cfg.Orientation = !string.IsNullOrWhiteSpace(cfg.Orientation) && AllowedOrientations.Contains(cfg.Orientation.Trim())
                ? cfg.Orientation.Trim().ToLowerInvariant() : "portrait";
            cfg.Theme = !string.IsNullOrWhiteSpace(cfg.Theme) && AllowedThemes.Contains(cfg.Theme.Trim())
                ? cfg.Theme.Trim().ToLowerInvariant() : "classic";
            cfg.TableBorderStyle = !string.IsNullOrWhiteSpace(cfg.TableBorderStyle) && AllowedBorderStyles.Contains(cfg.TableBorderStyle.Trim())
                ? cfg.TableBorderStyle.Trim().ToLowerInvariant() : "full";
            cfg.LogoPosition = !string.IsNullOrWhiteSpace(cfg.LogoPosition) && AllowedLogoPositions.Contains(cfg.LogoPosition.Trim())
                ? cfg.LogoPosition.Trim().ToLowerInvariant() : "right";
            cfg.PartyLayoutColumns = !string.IsNullOrWhiteSpace(cfg.PartyLayoutColumns) && AllowedPartyLayouts.Contains(cfg.PartyLayoutColumns.Trim())
                ? cfg.PartyLayoutColumns.Trim().ToLowerInvariant() : "3";
            cfg.PartyBoxPlacement = !string.IsNullOrWhiteSpace(cfg.PartyBoxPlacement) && AllowedPartyPlacements.Contains(cfg.PartyBoxPlacement.Trim())
                ? cfg.PartyBoxPlacement.Trim().ToLowerInvariant() : "full";
            cfg.LogoUrl = IsSafeLogoUrl(cfg.LogoUrl) ? cfg.LogoUrl?.Trim() : null;

            cfg.FontSizePx = Math.Clamp(cfg.FontSizePx, 8, 18);
            cfg.MarginTopMm = Math.Clamp(cfg.MarginTopMm, 0, 60);
            cfg.MarginRightMm = Math.Clamp(cfg.MarginRightMm, 0, 60);
            cfg.MarginBottomMm = Math.Clamp(cfg.MarginBottomMm, 0, 60);
            cfg.MarginLeftMm = Math.Clamp(cfg.MarginLeftMm, 0, 60);
            cfg.LetterheadTopMm = Math.Clamp(cfg.LetterheadTopMm, 0, 100);
            cfg.LetterheadBottomMm = Math.Clamp(cfg.LetterheadBottomMm, 0, 100);
            cfg.LogoHeightPx = Math.Clamp(cfg.LogoHeightPx, 24, 140);

            var cleanSections = (cfg.SectionOrder ?? new List<string>())
                .Where(s => !string.IsNullOrWhiteSpace(s) && AllowedSections.Contains(s.Trim()))
                .Select(s => s.Trim().ToLowerInvariant())
                .Distinct()
                .ToList();
            cfg.SectionOrder = cleanSections.Count > 0
                ? cleanSections
                : PrintTemplateConfigDto.CreateDefault().SectionOrder;

            cfg.Signatures = (cfg.Signatures ?? new List<PrintSignatureBoxDto>())
                .Take(MaxSignaturesCount)
                .ToList();

            cfg.Columns = (cfg.Columns ?? new List<PrintColumnConfigDto>())
                .Take(MaxColumnsCount)
                .Select(c => new PrintColumnConfigDto
                {
                    Key = (c.Key ?? string.Empty).Trim(),
                    Label = (c.Label ?? string.Empty).Trim(),
                    Visible = c.Visible,
                    Order = c.Order,
                    Width = !string.IsNullOrWhiteSpace(c.Width) && SafeColumnWidthRegex.IsMatch(c.Width.Trim()) ? c.Width.Trim() : null,
                    Align = !string.IsNullOrWhiteSpace(c.Align) && AllowedAlignments.Contains(c.Align.Trim()) ? c.Align.Trim().ToLowerInvariant() : "auto"
                })
                .ToList();

            cfg.PartyFields = (cfg.PartyFields ?? new List<PrintPartyFieldConfigDto>())
                .Take(MaxPartyFieldsCount)
                .Select(f => new PrintPartyFieldConfigDto
                {
                    Key = (f.Key ?? string.Empty).Trim(),
                    Label = f.Label?.Trim(),
                    Visible = f.Visible,
                    Span = !string.IsNullOrWhiteSpace(f.Span) && AllowedPartySpans.Contains(f.Span.Trim()) ? f.Span.Trim().ToLowerInvariant() : "1"
                })
                .ToList();

            return cfg;
        }
    }
}
