using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using ClosedXML.Excel;
using ERP.Application.DTOs.Reports;
using ERP.Application.Interfaces;
using ERP.Domain.Entities;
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
    public class ReportsController : Controller
    {
        private readonly IAccountingReportService _reportService;
        private readonly ErpDbContext _context;
        private readonly ICurrentUserContext _currentUser;

        public ReportsController(
            IAccountingReportService reportService, 
            ErpDbContext context, 
            ICurrentUserContext currentUser)
        {
            _reportService = reportService;
            _context = context;
            _currentUser = currentUser;
        }

        #region Helper: Populate Common Filters ViewBag
        private async Task PopulateFilterViewBagsAsync(ReportFilterDto filter)
        {
            // 1. Branches based on user permissions
            var branchesQuery = _context.Branches.AsNoTracking().Where(b => b.IsActive);
            if (!_currentUser.HasAllBranches)
            {
                var allowedBranchIds = await _context.UserBranches
                    .Where(ub => ub.UserId == _currentUser.UserId && ub.Branch.IsActive)
                    .Select(ub => ub.BranchId)
                    .ToListAsync();

                if (allowedBranchIds.Any())
                {
                    branchesQuery = branchesQuery.Where(b => allowedBranchIds.Contains(b.Id));
                }
                else if (_currentUser.BranchId > 0)
                {
                    branchesQuery = branchesQuery.Where(b => b.Id == _currentUser.BranchId);
                }
            }
            var branches = await branchesQuery.OrderBy(b => b.Code).ToListAsync();
            ViewBag.Branches = new SelectList(branches, "Id", "LocalizedName", filter.BranchId);

            // 2. Fiscal Years
            var fiscalYears = await _context.FiscalYears
                .AsNoTracking()
                .Where(f => f.IsActive)
                .OrderByDescending(f => f.Year)
                .ToListAsync();
            ViewBag.FiscalYears = new SelectList(fiscalYears, "Id", "LocalizedName", filter.FiscalYearId ?? _currentUser.FiscalYearId);

            // 3. Currencies
            var currencies = await _context.Currencies
                .AsNoTracking()
                .Where(c => c.IsActive)
                .OrderBy(c => c.Code)
                .ToListAsync();
            ViewBag.Currencies = new SelectList(currencies, "Id", "Code", filter.CurrencyId);

            // Validate requested BranchId against user's authorized branches
            if (filter.BranchId.HasValue && filter.BranchId.Value > 0 && !_currentUser.CanAccessBranch(filter.BranchId.Value))
            {
                filter.BranchId = _currentUser.BranchId > 0 ? _currentUser.BranchId : null;
            }

            List<int> userAllowedBranchIds = new List<int>();
            if (!_currentUser.HasAllBranches)
            {
                userAllowedBranchIds = await _context.UserBranches
                    .Where(ub => ub.UserId == _currentUser.UserId && ub.Branch.IsActive)
                    .Select(ub => ub.BranchId)
                    .ToListAsync();
            }

            // 4. Accounts (leaf / posting accounts - scoped to enterprise or authorized branches)
            var accountsQuery = _context.GLAccounts
                .IgnoreQueryFilters()
                .AsNoTracking()
                .Where(a => a.IsActive && !a.IsGroup);

            if (!_currentUser.HasAllBranches)
            {
                if (userAllowedBranchIds.Any())
                    accountsQuery = accountsQuery.Where(a => a.BranchId == null || userAllowedBranchIds.Contains(a.BranchId.Value));
                else if (_currentUser.BranchId > 0)
                    accountsQuery = accountsQuery.Where(a => a.BranchId == null || a.BranchId == _currentUser.BranchId);
            }

            var accounts = await accountsQuery
                .OrderBy(a => a.Code)
                .Select(a => new { a.Id, Display = a.Code + " - " + a.NameAr })
                .ToListAsync();
            ViewBag.Accounts = new SelectList(accounts, "Id", "Display", filter.AccountId);
            ViewBag.AccountsTo = new SelectList(accounts, "Id", "Display", filter.AccountIdTo);

            // 5. Customers (Filtered by selected authorized Branch or user's authorized branches)
            var customersQuery = _context.Customers
                .IgnoreQueryFilters()
                .AsNoTracking()
                .Where(c => c.IsActive);

            if (filter.BranchId.HasValue && filter.BranchId.Value > 0)
            {
                customersQuery = customersQuery.Where(c => c.BranchId == filter.BranchId.Value);
            }
            else if (!_currentUser.HasAllBranches)
            {
                if (userAllowedBranchIds.Any())
                {
                    customersQuery = customersQuery.Where(c => userAllowedBranchIds.Contains(c.BranchId));
                }
                else if (_currentUser.BranchId > 0)
                {
                    customersQuery = customersQuery.Where(c => c.BranchId == _currentUser.BranchId);
                }
            }

            var customers = await customersQuery
                .OrderBy(c => c.Code)
                .Select(c => new { c.Id, Display = c.Code + " - " + c.NameAr })
                .ToListAsync();
            ViewBag.Customers = new SelectList(customers, "Id", "Display", filter.CustomerId);

            if (filter.CustomerId.HasValue && filter.CustomerId.Value > 0)
            {
                var custInfo = await _context.Customers
                    .IgnoreQueryFilters()
                    .AsNoTracking()
                    .Where(c => c.Id == filter.CustomerId.Value)
                    .Select(c => new { c.BranchId, Display = c.Code + " - " + (c.NameAr ?? c.NameEn) })
                    .FirstOrDefaultAsync();
                if (custInfo != null && (_currentUser.HasAllBranches || _currentUser.CanAccessBranch(custInfo.BranchId)))
                {
                    ViewBag.SelectedCustomerDisplay = custInfo.Display;
                }
            }

            // 6. Vendors (Filtered by selected Branch or user's authorized branches)
            var vendorsQuery = _context.Vendors
                .IgnoreQueryFilters()
                .AsNoTracking()
                .Where(v => v.IsActive);

            if (filter.BranchId.HasValue && filter.BranchId.Value > 0)
            {
                vendorsQuery = vendorsQuery.Where(v => v.BranchId == filter.BranchId.Value);
            }
            else if (!_currentUser.HasAllBranches)
            {
                var allowedBranchIds = await _context.UserBranches
                    .Where(ub => ub.UserId == _currentUser.UserId && ub.Branch.IsActive)
                    .Select(ub => ub.BranchId)
                    .ToListAsync();

                if (allowedBranchIds.Any())
                {
                    vendorsQuery = vendorsQuery.Where(v => allowedBranchIds.Contains(v.BranchId));
                }
                else if (_currentUser.BranchId > 0)
                {
                    vendorsQuery = vendorsQuery.Where(v => v.BranchId == _currentUser.BranchId);
                }
            }

            var vendors = await vendorsQuery
                .OrderBy(v => v.Code)
                .Select(v => new { v.Id, Display = v.Code + " - " + v.NameAr })
                .ToListAsync();
            ViewBag.Vendors = new SelectList(vendors, "Id", "Display", filter.VendorId);

            if (filter.VendorId.HasValue && filter.VendorId.Value > 0)
            {
                var vendInfo = await _context.Vendors
                    .IgnoreQueryFilters()
                    .AsNoTracking()
                    .Where(v => v.Id == filter.VendorId.Value)
                    .Select(v => new { v.BranchId, Display = v.Code + " - " + (v.NameAr ?? v.NameEn) })
                    .FirstOrDefaultAsync();
                if (vendInfo != null && (_currentUser.HasAllBranches || _currentUser.CanAccessBranch(vendInfo.BranchId)))
                {
                    ViewBag.SelectedVendorDisplay = vendInfo.Display;
                }
            }
        }

        private void SetDefaultDates(ReportFilterDto filter)
        {
            if (!Request.Query.ContainsKey("IncludeDrafts"))
            {
                filter.IncludeDrafts = false;
            }

            if (!Request.Query.ContainsKey("submitted"))
            {
                filter.OnlyWithTransactions = true;
            }

            if (!filter.FiscalYearId.HasValue)
            {
                if (_currentUser.FiscalYearId > 0)
                {
                    filter.FiscalYearId = _currentUser.FiscalYearId;
                }
                else
                {
                    filter.FiscalYearId = _context.FiscalYears.Where(f => f.IsActive).Select(f => (int?)f.Id).FirstOrDefault();
                }
            }

            if (!filter.DateFrom.HasValue)
            {
                filter.DateFrom = new DateTime(2026, 1, 1);
            }

            if (!filter.DateTo.HasValue)
            {
                filter.DateTo = new DateTime(2026, 12, 31);
            }
        }
        #endregion

        #region AJAX Cascading Lookups
        [HttpGet]
        [HasPermission("Reports.GeneralReports.View,Reports.AccountStatement.View,Reports.CustomerStatement.View,Reports.VendorStatement.View,Reports.TrialBalance.View,Reports.GeneralLedger.View,MasterData.Customers.View")]
        public async Task<IActionResult> GetCustomersByBranch(int? branchId)
        {
            var query = _context.Customers.IgnoreQueryFilters().AsNoTracking().Where(c => c.IsActive);
            if (branchId.HasValue && branchId.Value > 0)
            {
                if (!_currentUser.HasAllBranches && !_currentUser.CanAccessBranch(branchId.Value))
                    return Forbid();
                query = query.Where(c => c.BranchId == branchId.Value);
            }
            else if (!_currentUser.HasAllBranches)
            {
                var allowedBranchIds = await _context.UserBranches
                    .Where(ub => ub.UserId == _currentUser.UserId && ub.Branch.IsActive)
                    .Select(ub => ub.BranchId)
                    .ToListAsync();
                if (allowedBranchIds.Any())
                {
                    query = query.Where(c => allowedBranchIds.Contains(c.BranchId));
                }
                else
                {
                    query = query.Where(c => c.BranchId == _currentUser.BranchId);
                }
            }

            var list = await query
                .OrderBy(c => c.Code)
                .Select(c => new { id = c.Id, text = c.Code + " - " + c.NameAr })
                .ToListAsync();

            return Json(list);
        }

        [HttpGet]
        [HasPermission("Reports.GeneralReports.View,Reports.AccountStatement.View,Reports.CustomerStatement.View,Reports.VendorStatement.View,Reports.TrialBalance.View,Reports.GeneralLedger.View,MasterData.Vendors.View")]
        public async Task<IActionResult> GetVendorsByBranch(int? branchId)
        {
            var query = _context.Vendors.IgnoreQueryFilters().AsNoTracking().Where(v => v.IsActive);
            if (branchId.HasValue && branchId.Value > 0)
            {
                if (!_currentUser.HasAllBranches && !_currentUser.CanAccessBranch(branchId.Value))
                    return Forbid();
                query = query.Where(v => v.BranchId == branchId.Value);
            }
            else if (!_currentUser.HasAllBranches)
            {
                var allowedBranchIds = await _context.UserBranches
                    .Where(ub => ub.UserId == _currentUser.UserId && ub.Branch.IsActive)
                    .Select(ub => ub.BranchId)
                    .ToListAsync();
                if (allowedBranchIds.Any())
                {
                    query = query.Where(v => allowedBranchIds.Contains(v.BranchId));
                }
                else
                {
                    query = query.Where(v => v.BranchId == _currentUser.BranchId);
                }
            }

            var list = await query
                .OrderBy(v => v.Code)
                .Select(v => new { id = v.Id, text = v.Code + " - " + v.NameAr })
                .ToListAsync();

            return Json(list);
        }
        #endregion

        // GET: /Reports
        [HasPermission("Reports.GeneralReports.View,Reports.AccountStatement.View,Reports.CustomerStatement.View,Reports.VendorStatement.View,Reports.TrialBalance.View,Reports.GeneralLedger.View")]
        public IActionResult Index()
        {
            return View();
        }

        #region 1. Account Statement
        [HasPermission("Reports.AccountStatement.View,Reports.GeneralReports.View")]
        public async Task<IActionResult> AccountStatement([FromQuery] ReportFilterDto filter)
        {
            SetDefaultDates(filter);
            await PopulateFilterViewBagsAsync(filter);

            bool isRequested = (Request.Query.ContainsKey("submitted") || filter.AccountId.HasValue) && filter.AccountId.HasValue && filter.AccountId.Value > 0;
            bool isRange = isRequested && filter.AccountIdTo.HasValue && filter.AccountIdTo.Value > 0 && filter.AccountIdTo.Value != filter.AccountId!.Value;
            ViewBag.IsRequested = isRequested;
            ViewBag.IsRange = isRange;
            ViewBag.Filter = filter;

            AccountStatementDto model;
            if (isRange)
            {
                var rangeStatements = await _reportService.GetAccountStatementsRangeAsync(filter);
                ViewBag.RangeStatements = rangeStatements;
                model = new AccountStatementDto
                {
                    DateFrom = filter.DateFrom,
                    DateTo = filter.DateTo,
                    Mode = filter.Mode,
                    BranchName = rangeStatements.FirstOrDefault()?.BranchName ?? (_currentUser.HasAllBranches ? "كافة الفروع" : _currentUser.BranchName),
                    FiscalYearName = rangeStatements.FirstOrDefault()?.FiscalYearName ?? string.Empty
                };
            }
            else if (isRequested)
            {
                model = await _reportService.GetAccountStatementAsync(filter);
            }
            else
            {
                model = new AccountStatementDto
                {
                    DateFrom = filter.DateFrom,
                    DateTo = filter.DateTo,
                    Mode = filter.Mode
                };
            }

            return View(model);
        }
        #endregion

        #region 2. Customer Statement
        [HasPermission("Reports.CustomerStatement.View,Reports.GeneralReports.View")]
        public async Task<IActionResult> CustomerStatement([FromQuery] ReportFilterDto filter)
        {
            SetDefaultDates(filter);
            await PopulateFilterViewBagsAsync(filter);

            bool isRequested = (Request.Query.ContainsKey("submitted") || filter.CustomerId.HasValue) && filter.CustomerId.HasValue && filter.CustomerId.Value > 0;
            ViewBag.IsRequested = isRequested;
            ViewBag.Filter = filter;

            SubLedgerStatementDto model;
            if (isRequested)
            {
                model = await _reportService.GetCustomerStatementAsync(filter);
                if (filter.CustomerId.HasValue && filter.CustomerId.Value > 0)
                {
                    var cust = await _context.Customers.AsNoTracking()
                        .Include(c => c.City)
                        .Include(c => c.Governorate)
                        .Include(c => c.Salesman)
                        .Include(c => c.CustomerCategory)
                        .FirstOrDefaultAsync(c => c.Id == filter.CustomerId.Value);
                    if (cust != null && _currentUser.CanAccessBranch(cust.BranchId))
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
            }
            else
            {
                model = new SubLedgerStatementDto
                {
                    SubLedgerType = "Customer",
                    DateFrom = filter.DateFrom,
                    DateTo = filter.DateTo,
                    Mode = filter.Mode
                };
            }

            return View(model);
        }
        #endregion

        #region 3. Vendor Statement
        [HasPermission("Reports.VendorStatement.View,Reports.GeneralReports.View")]
        public async Task<IActionResult> VendorStatement([FromQuery] ReportFilterDto filter)
        {
            SetDefaultDates(filter);
            await PopulateFilterViewBagsAsync(filter);

            bool isRequested = (Request.Query.ContainsKey("submitted") || filter.VendorId.HasValue) && filter.VendorId.HasValue && filter.VendorId.Value > 0;
            ViewBag.IsRequested = isRequested;
            ViewBag.Filter = filter;

            SubLedgerStatementDto model;
            if (isRequested)
            {
                model = await _reportService.GetVendorStatementAsync(filter);
                if (filter.VendorId.HasValue && filter.VendorId.Value > 0)
                {
                    var vend = await _context.Vendors.AsNoTracking()
                        .Include(v => v.City)
                        .Include(v => v.Governorate)
                        .Include(v => v.VendorCategory)
                        .FirstOrDefaultAsync(v => v.Id == filter.VendorId.Value);
                    if (vend != null && _currentUser.CanAccessBranch(vend.BranchId))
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
            else
            {
                model = new SubLedgerStatementDto
                {
                    SubLedgerType = "Vendor",
                    DateFrom = filter.DateFrom,
                    DateTo = filter.DateTo,
                    Mode = filter.Mode
                };
            }

            return View(model);
        }
        #endregion

        #region 4. Trial Balance
        [HasPermission("Reports.TrialBalance.View,Reports.GeneralReports.View")]
        public async Task<IActionResult> TrialBalance([FromQuery] ReportFilterDto filter)
        {
            SetDefaultDates(filter);
            await PopulateFilterViewBagsAsync(filter);

            bool isRequested = Request.Query.ContainsKey("submitted");
            ViewBag.IsRequested = isRequested;
            ViewBag.Filter = filter;

            TrialBalanceDto model;
            if (isRequested)
            {
                model = await _reportService.GetTrialBalanceAsync(filter);
            }
            else
            {
                model = new TrialBalanceDto
                {
                    DateFrom = filter.DateFrom,
                    DateTo = filter.DateTo,
                    Mode = filter.Mode
                };
            }

            return View(model);
        }
        #endregion

        #region 5. General Ledger
        [HasPermission("Reports.GeneralLedger.View,Reports.GeneralReports.View")]
        public async Task<IActionResult> GeneralLedger([FromQuery] ReportFilterDto filter)
        {
            SetDefaultDates(filter);
            await PopulateFilterViewBagsAsync(filter);

            bool isRequested = Request.Query.ContainsKey("submitted");
            ViewBag.IsRequested = isRequested;
            ViewBag.Filter = filter;

            GeneralLedgerDto model;
            if (isRequested)
            {
                model = await _reportService.GetGeneralLedgerAsync(filter);
            }
            else
            {
                model = new GeneralLedgerDto
                {
                    DateFrom = filter.DateFrom,
                    DateTo = filter.DateTo,
                    Mode = filter.Mode
                };
            }

            return View(model);
        }
        #endregion

        #region 6. Income Statement (قائمة الدخل)
        [HasPermission("Reports.IncomeStatement.View,Reports.GeneralReports.View")]
        public async Task<IActionResult> IncomeStatement([FromQuery] ReportFilterDto filter)
        {
            SetDefaultDates(filter);
            await PopulateFilterViewBagsAsync(filter);

            bool isRequested = Request.Query.ContainsKey("submitted");
            ViewBag.IsRequested = isRequested;
            ViewBag.Filter = filter;

            IncomeStatementDto model;
            if (isRequested)
            {
                model = await _reportService.GetIncomeStatementAsync(filter);
            }
            else
            {
                model = new IncomeStatementDto
                {
                    DateFrom = filter.DateFrom,
                    DateTo = filter.DateTo,
                    Mode = filter.Mode
                };
            }

            return View(model);
        }
        #endregion

        #region 7. Balance Sheet (قائمة المركز المالي)
        [HasPermission("Reports.BalanceSheet.View,Reports.GeneralReports.View")]
        public async Task<IActionResult> BalanceSheet([FromQuery] ReportFilterDto filter)
        {
            SetDefaultDates(filter);
            await PopulateFilterViewBagsAsync(filter);

            bool isRequested = Request.Query.ContainsKey("submitted");
            ViewBag.IsRequested = isRequested;
            ViewBag.Filter = filter;

            BalanceSheetDto model;
            if (isRequested)
            {
                model = await _reportService.GetBalanceSheetAsync(filter);
            }
            else
            {
                model = new BalanceSheetDto
                {
                    AsOfDate = filter.DateTo,
                    Mode = filter.Mode
                };
            }

            return View(model);
        }
        #endregion

        #region 8. SubLedger Summary (إجمالي وأرصدة حسابات العملاء والموردين)
        [HasPermission("Reports.SubLedgerSummary.View,Reports.CustomerStatement.View,Reports.VendorStatement.View,Reports.GeneralReports.View")]
        public async Task<IActionResult> SubLedgerSummary([FromQuery] SubLedgerSummaryFilterDto filter)
        {
            SetDefaultDates(filter);
            await PopulateFilterViewBagsAsync(filter);

            bool isRequested = Request.Query.ContainsKey("submitted");
            ViewBag.IsRequested = isRequested;
            ViewBag.Filter = filter;

            SubLedgerSummaryDto model;
            if (isRequested)
            {
                model = await _reportService.GetSubLedgerSummaryAsync(filter);
            }
            else
            {
                model = new SubLedgerSummaryDto
                {
                    DateFrom = filter.DateFrom,
                    DateTo = filter.DateTo,
                    Mode = filter.Mode,
                    PartyType = filter.PartyType ?? "All"
                };
            }

            return View(model);
        }

        [HttpGet]
        [HasPermission("Reports.SubLedgerSummary.Export,Reports.CustomerStatement.Export,Reports.VendorStatement.Export,Reports.GeneralReports.Export")]
        public async Task<IActionResult> ExportSubLedgerSummaryToExcel([FromQuery] SubLedgerSummaryFilterDto filter)
        {
            SetDefaultDates(filter);
            var summary = await _reportService.GetSubLedgerSummaryAsync(filter);

            using var workbook = new XLWorkbook();
            var ws = workbook.Worksheets.Add("أرصدة العملاء والموردين");
            ws.RightToLeft = true;
            ws.ShowGridLines = true;

            // Report Title and Meta
            ws.Cell(1, 1).Value = "تقرير ميزان وإجمالي أرصدة وحسابات العملاء والموردين";
            ws.Range(1, 1, 1, 13).Merge();
            ws.Row(1).Height = 32;
            ws.Cell(1, 1).Style.Font.Bold = true;
            ws.Cell(1, 1).Style.Font.FontSize = 14;
            ws.Cell(1, 1).Style.Font.FontColor = XLColor.White;
            ws.Cell(1, 1).Style.Fill.BackgroundColor = XLColor.FromArgb(27, 54, 93);
            ws.Cell(1, 1).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
            ws.Cell(1, 1).Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;

            // Filter summary row
            string partyTypeText = filter.PartyType == "Customer" ? "العملاء فقط" : (filter.PartyType == "Vendor" ? "الموردين فقط" : "كافة العملاء والموردين");
            string branchText = string.IsNullOrWhiteSpace(summary.BranchName) ? "كافة الفروع" : summary.BranchName;
            string dateRangeText = $"من: {(summary.DateFrom.HasValue ? summary.DateFrom.Value.ToString("yyyy/MM/dd") : "-")} إلى: {(summary.DateTo.HasValue ? summary.DateTo.Value.ToString("yyyy/MM/dd") : "-")}";

            ws.Cell(2, 1).Value = $"النوع: {partyTypeText} | الفرع: {branchText} | الفترة: {dateRangeText} | تاريخ الاستخراج: {DateTime.Now:yyyy/MM/dd HH:mm}";
            ws.Range(2, 1, 2, 13).Merge();
            ws.Row(2).Height = 22;
            ws.Cell(2, 1).Style.Font.FontSize = 10;
            ws.Cell(2, 1).Style.Font.Italic = true;
            ws.Cell(2, 1).Style.Fill.BackgroundColor = XLColor.FromArgb(240, 244, 248);
            ws.Cell(2, 1).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;

            // Headers
            string[] headers = new[]
            {
                "#",
                "نوع الطرف",
                "الكود",
                "اسم العميل / المورد",
                "الفرع",
                "العملة",
                "حساب المراقبة",
                "رصيد أول مدة (مدين)",
                "رصيد أول مدة (دائن)",
                "حركات الفترة (مدين)",
                "حركات الفترة (دائن)",
                "الرصيد الختامي المحلي",
                "حالة الرصيد"
            };

            int headerRow = 4;
            ws.Row(headerRow).Height = 26;
            for (int col = 0; col < headers.Length; col++)
            {
                var cell = ws.Cell(headerRow, col + 1);
                cell.Value = headers[col];
                cell.Style.Font.Bold = true;
                cell.Style.Font.FontSize = 11;
                cell.Style.Font.FontColor = XLColor.White;
                cell.Style.Fill.BackgroundColor = XLColor.FromArgb(41, 128, 185);
                cell.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
                cell.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
            }

            int row = 5;
            int counter = 1;
            foreach (var item in summary.Items)
            {
                ws.Cell(row, 1).SetValue(counter++);
                ws.Cell(row, 2).SetValue(item.PartyTypeText);
                ws.Cell(row, 3).SetValue(item.Code);
                ws.Cell(row, 4).SetValue(item.NameAr);
                ws.Cell(row, 5).SetValue(item.BranchName);
                ws.Cell(row, 6).SetValue(item.CurrencyCode);
                ws.Cell(row, 7).SetValue($"{item.ControlAccountCode} - {item.ControlAccountName}");

                ws.Cell(row, 8).SetValue((double)item.OpeningDebitLocal);
                ws.Cell(row, 8).Style.NumberFormat.Format = "#,##0.00";

                ws.Cell(row, 9).SetValue((double)item.OpeningCreditLocal);
                ws.Cell(row, 9).Style.NumberFormat.Format = "#,##0.00";

                ws.Cell(row, 10).SetValue((double)item.PeriodDebitLocal);
                ws.Cell(row, 10).Style.NumberFormat.Format = "#,##0.00";

                ws.Cell(row, 11).SetValue((double)item.PeriodCreditLocal);
                ws.Cell(row, 11).Style.NumberFormat.Format = "#,##0.00";

                ws.Cell(row, 12).SetValue((double)item.ClosingBalanceLocal);
                ws.Cell(row, 12).Style.NumberFormat.Format = "#,##0.00";
                ws.Cell(row, 12).Style.Font.Bold = true;

                ws.Cell(row, 13).SetValue(item.BalanceStatusText);

                if (row % 2 == 0)
                {
                    ws.Range(row, 1, row, 13).Style.Fill.BackgroundColor = XLColor.FromArgb(249, 250, 251);
                }

                row++;
            }

            // Totals Row
            ws.Row(row).Height = 24;
            ws.Cell(row, 1).Value = "الإجمالي العام";
            ws.Range(row, 1, row, 7).Merge();
            ws.Range(row, 1, row, 7).Style.Font.Bold = true;
            ws.Range(row, 1, row, 7).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
            ws.Range(row, 1, row, 7).Style.Fill.BackgroundColor = XLColor.FromArgb(230, 235, 245);

            ws.Cell(row, 8).SetValue((double)summary.TotalOpeningDebitLocal);
            ws.Cell(row, 8).Style.NumberFormat.Format = "#,##0.00";
            ws.Cell(row, 8).Style.Font.Bold = true;
            ws.Cell(row, 8).Style.Fill.BackgroundColor = XLColor.FromArgb(230, 235, 245);

            ws.Cell(row, 9).SetValue((double)summary.TotalOpeningCreditLocal);
            ws.Cell(row, 9).Style.NumberFormat.Format = "#,##0.00";
            ws.Cell(row, 9).Style.Font.Bold = true;
            ws.Cell(row, 9).Style.Fill.BackgroundColor = XLColor.FromArgb(230, 235, 245);

            ws.Cell(row, 10).SetValue((double)summary.TotalPeriodDebitLocal);
            ws.Cell(row, 10).Style.NumberFormat.Format = "#,##0.00";
            ws.Cell(row, 10).Style.Font.Bold = true;
            ws.Cell(row, 10).Style.Fill.BackgroundColor = XLColor.FromArgb(230, 235, 245);

            ws.Cell(row, 11).SetValue((double)summary.TotalPeriodCreditLocal);
            ws.Cell(row, 11).Style.NumberFormat.Format = "#,##0.00";
            ws.Cell(row, 11).Style.Font.Bold = true;
            ws.Cell(row, 11).Style.Fill.BackgroundColor = XLColor.FromArgb(230, 235, 245);

            ws.Cell(row, 12).SetValue((double)summary.TotalClosingBalanceLocal);
            ws.Cell(row, 12).Style.NumberFormat.Format = "#,##0.00";
            ws.Cell(row, 12).Style.Font.Bold = true;
            ws.Cell(row, 12).Style.Fill.BackgroundColor = XLColor.FromArgb(230, 235, 245);

            ws.Cell(row, 13).Value = "-";
            ws.Cell(row, 13).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
            ws.Cell(row, 13).Style.Fill.BackgroundColor = XLColor.FromArgb(230, 235, 245);

            ws.Columns(1, 13).AdjustToContents();

            using var ms = new MemoryStream();
            workbook.SaveAs(ms);
            string fileName = $"اجمالي_ارصدة_العملاء_والموردين_{DateTime.Now:yyyyMMdd_HHmm}.xlsx";
            return File(ms.ToArray(), "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", fileName);
        }
        #endregion

        #region Cheque Reports (تقارير الشيكات الـ 12)
        [HttpGet]
        [HasPermission("Cash.Cheque.View,Reports.GeneralReports.View")]
        public async Task<IActionResult> ChequeReports(
            string reportType = "received",
            string? search = null,
            int? bankId = null,
            int? branchId = null,
            ChequeStatus? status = null,
            DateTime? fromDate = null,
            DateTime? toDate = null,
            int? chequeId = null)
        {
            var data = await BuildChequeReportDataAsync(reportType, search, bankId, branchId, status, fromDate, toDate, chequeId);
            return View(data);
        }

        [HttpGet]
        [HasPermission("Cash.Cheque.Export,Reports.GeneralReports.Export")]
        public async Task<IActionResult> ExportChequeReports(
            string reportType = "received",
            string? search = null,
            int? bankId = null,
            int? branchId = null,
            ChequeStatus? status = null,
            DateTime? fromDate = null,
            DateTime? toDate = null,
            int? chequeId = null)
        {
            var model = await BuildChequeReportDataAsync(reportType, search, bankId, branchId, status, fromDate, toDate, chequeId);

            using var workbook = new XLWorkbook();
            workbook.RightToLeft = true;
            var ws = workbook.Worksheets.Add("تقرير الشيكات");

            ws.Cell(1, 1).Value = model.Title;
            ws.Cell(1, 1).Style.Font.Bold = true;
            ws.Cell(1, 1).Style.Font.FontSize = 14;

            int r = 3;
            if (model.IsGrouped)
            {
                string[] headers = { "البيان", "عدد الشيكات", "القيمة الأصلية (محلي)", "المحصل (محلي)", "المرتجع (محلي)", "المتبقي (محلي)" };
                for (int i = 0; i < headers.Length; i++)
                {
                    ws.Cell(r, i + 1).Value = headers[i];
                    ws.Cell(r, i + 1).Style.Font.Bold = true;
                }
                r++;
                foreach (var g in model.GroupedRows)
                {
                    ws.Cell(r, 1).Value = g.GroupName;
                    ws.Cell(r, 2).Value = g.Count;
                    ws.Cell(r, 3).Value = (double)g.OriginalLocal;
                    ws.Cell(r, 4).Value = (double)g.CollectedLocal;
                    ws.Cell(r, 5).Value = (double)g.ReturnedLocal;
                    ws.Cell(r, 6).Value = (double)g.RemainingLocal;
                    r++;
                }
            }
            else if (model.IsHistory)
            {
                string[] headers = { "التاريخ", "العملية", "من حالة", "إلى حالة", "المبلغ", "المرجع", "الحساب", "ملاحظات" };
                for (int i = 0; i < headers.Length; i++)
                {
                    ws.Cell(r, i + 1).Value = headers[i];
                    ws.Cell(r, i + 1).Style.Font.Bold = true;
                }
                r++;
                foreach (var h in model.HistoryRows)
                {
                    ws.Cell(r, 1).Value = h.OperationDate.ToString("yyyy-MM-dd");
                    ws.Cell(r, 2).Value = h.OperationTypeText;
                    ws.Cell(r, 3).Value = h.OldStatusText;
                    ws.Cell(r, 4).Value = h.NewStatusText;
                    ws.Cell(r, 5).Value = (double)h.AmountForeign;
                    ws.Cell(r, 6).Value = h.ReferenceNumber;
                    ws.Cell(r, 7).Value = h.AccountName;
                    ws.Cell(r, 8).Value = h.Notes;
                    r++;
                }
            }
            else
            {
                string[] headers = { "رقم الشيك", "العميل", "البنك المسحوب عليه", "الفرع", "تاريخ الاستحقاق", "سند القبض", "القيمة الأصلية", "المحصل", "المرتجع", "المتبقي", "الحالة" };
                for (int i = 0; i < headers.Length; i++)
                {
                    ws.Cell(r, i + 1).Value = headers[i];
                    ws.Cell(r, i + 1).Style.Font.Bold = true;
                }
                r++;
                foreach (var c in model.ChequeRows)
                {
                    ws.Cell(r, 1).Value = c.ChequeNumber;
                    ws.Cell(r, 2).Value = c.CustomerName ?? c.DrawerName ?? "-";
                    ws.Cell(r, 3).Value = c.BankName ?? "-";
                    ws.Cell(r, 4).Value = c.BranchName;
                    ws.Cell(r, 5).Value = c.DueDate.ToString("yyyy-MM-dd");
                    ws.Cell(r, 6).Value = c.VoucherNumber;
                    ws.Cell(r, 7).Value = (double)c.OriginalAmountForeign;
                    ws.Cell(r, 8).Value = (double)c.CollectedAmountForeign;
                    ws.Cell(r, 9).Value = (double)c.ReturnedAmountForeign;
                    ws.Cell(r, 10).Value = (double)c.RemainingAmountForeign;
                    ws.Cell(r, 11).Value = c.StatusText;
                    r++;
                }
            }

            ws.Columns().AdjustToContents();
            using var ms = new MemoryStream();
            workbook.SaveAs(ms);
            return File(ms.ToArray(), "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", $"ChequeReport_{reportType}_{DateTime.Now:yyyyMMdd_HHmm}.xlsx");
        }

        private async Task<ChequeReportViewModel> BuildChequeReportDataAsync(
            string reportType, string? search, int? bankId, int? branchId, ChequeStatus? status, DateTime? fromDate, DateTime? toDate, int? chequeId)
        {
            var allowedBranchIds = new List<int>();
            if (!_currentUser.HasAllBranches)
            {
                allowedBranchIds = await _context.UserBranches
                    .Where(ub => ub.UserId == _currentUser.UserId)
                    .Select(ub => ub.BranchId)
                    .ToListAsync();
                if (!allowedBranchIds.Any() && _currentUser.BranchId > 0)
                    allowedBranchIds.Add(_currentUser.BranchId);
            }

            ViewBag.Branches = await _context.Branches.AsNoTracking()
                .Where(b => b.IsActive && (_currentUser.HasAllBranches || allowedBranchIds.Contains(b.Id)))
                .OrderBy(b => b.Code).ToListAsync();
            ViewBag.Banks = await _context.Banks.AsNoTracking().Where(b => b.IsActive).OrderBy(b => b.Code).ToListAsync();

            var query = _context.Cheques
                .IgnoreQueryFilters()
                .Include(c => c.Customer)
                .Include(c => c.Bank)
                .Include(c => c.Branch)
                .Include(c => c.Currency)
                .Include(c => c.VoucherHeader)
                .Include(c => c.IncomingChequeReceipt)
                .Include(c => c.DepositBankAccount)
                .AsNoTracking();

            if (branchId.HasValue && branchId.Value > 0 && !_currentUser.CanAccessBranch(branchId.Value))
            {
                branchId = _currentUser.BranchId;
            }

            if (!_currentUser.HasAllBranches)
                query = query.Where(c => allowedBranchIds.Contains(c.BranchId));
            else if (!branchId.HasValue && _currentUser.BranchId > 0)
                query = query.Where(c => c.BranchId == _currentUser.BranchId);

            if (branchId.HasValue && branchId.Value > 0)
                query = query.Where(c => c.BranchId == branchId.Value);

            if (bankId.HasValue && bankId.Value > 0)
                query = query.Where(c => c.BankId == bankId.Value);

            if (!string.IsNullOrWhiteSpace(search))
            {
                var s = search.Trim();
                query = query.Where(c => c.ChequeNumber.Contains(s) ||
                    (c.Customer != null && (c.Customer.Code.Contains(s) || c.Customer.NameAr.Contains(s) || c.Customer.NameEn.Contains(s))) ||
                    (c.BankName != null && c.BankName.Contains(s)));
            }

            if (status.HasValue && status.Value != ChequeStatus.None)
                query = query.Where(c => c.Status == status.Value);

            string title = reportType switch
            {
                "portfolio" => "تقرير الشيكات الموجودة في الحافظة",
                "deposited" => "تقرير الشيكات المودعة بالبنوك ولم يتم تحصيلها",
                "collected" => "تقرير الشيكات المحصلة بالكامل",
                "partial" => "تقرير الشيكات المحصلة جزئياً",
                "returned" => "تقرير الشيكات المرتجعة",
                "history" => "تقرير حركة شيك محدد",
                "byBank" => "تقرير إجمالي الشيكات حسب البنك",
                "byCustomer" => "تقرير إجمالي الشيكات حسب العميل",
                "byBranch" => "تقرير الشيكات حسب الفرع",
                "duePeriod" => "تقرير الشيكات المستحقة خلال فترة",
                "underCollectionBalances" => "تقرير أرصدة الشيكات تحت التحصيل",
                _ => "تقرير الشيكات المستلمة"
            };

            query = reportType switch
            {
                "portfolio" => query.Where(c => c.Status == ChequeStatus.InPortfolio),
                "deposited" => query.Where(c => c.Status == ChequeStatus.Deposited),
                "collected" => query.Where(c => c.Status == ChequeStatus.FullyCollected),
                "partial" => query.Where(c => c.Status == ChequeStatus.PartiallyCollected),
                "returned" => query.Where(c => c.Status == ChequeStatus.Returned),
                "underCollectionBalances" => query.Where(c => c.Status == ChequeStatus.InPortfolio || c.Status == ChequeStatus.Deposited || c.Status == ChequeStatus.PartiallyCollected),
                _ => query
            };

            if (reportType == "duePeriod")
            {
                if (fromDate.HasValue) query = query.Where(c => c.DueDate >= fromDate.Value.Date);
                if (toDate.HasValue) query = query.Where(c => c.DueDate <= toDate.Value.Date);
            }
            else
            {
                if (fromDate.HasValue) query = query.Where(c => (c.ChequeDate ?? c.DueDate) >= fromDate.Value.Date);
                if (toDate.HasValue) query = query.Where(c => (c.ChequeDate ?? c.DueDate) <= toDate.Value.Date);
            }

            var vm = new ChequeReportViewModel
            {
                ReportType = reportType,
                Title = title,
                Search = search,
                BankId = bankId,
                BranchId = branchId,
                Status = status,
                FromDate = fromDate,
                ToDate = toDate,
                ChequeId = chequeId
            };

            if (reportType == "history")
            {
                vm.IsHistory = true;
                var chqList = await query.OrderByDescending(c => c.Id).Take(100).ToListAsync();
                ViewBag.ChequesForHistory = chqList;
                int targetChqId = chequeId ?? chqList.FirstOrDefault()?.Id ?? 0;
                vm.ChequeId = targetChqId;
                if (targetChqId > 0 && await query.AnyAsync(c => c.Id == targetChqId))
                {
                    vm.HistoryRows = await _context.ChequeHistories
                        .IgnoreQueryFilters()
                        .Include(h => h.Account)
                        .Where(h => h.ChequeId == targetChqId)
                        .OrderBy(h => h.OperationDate).ThenBy(h => h.Id)
                        .Select(h => new ERP.Application.DTOs.ChequeHistoryItemDto
                        {
                            Id = h.Id,
                            OperationDate = h.OperationDate,
                            OperationType = h.OperationType,
                            OperationTypeText = ERP.Infrastructure.Services.ChequeService.GetOperationTextAr(h.OperationType),
                            OldStatus = h.OldStatus,
                            NewStatus = h.NewStatus,
                            OldStatusText = ERP.Infrastructure.Services.ChequeService.GetStatusTextAr(h.OldStatus),
                            NewStatusText = ERP.Infrastructure.Services.ChequeService.GetStatusTextAr(h.NewStatus),
                            AmountForeign = h.AmountForeign,
                            AmountLocal = h.AmountLocal,
                            ReferenceNumber = h.ReferenceNumber,
                            AccountName = h.Account != null ? $"{h.Account.Code} - {h.Account.NameAr}" : null,
                            Notes = h.Notes
                        }).ToListAsync();
                }
                return vm;
            }

            var list = await query.OrderByDescending(c => c.DueDate).Take(500).ToListAsync();

            if (reportType == "byBank" || reportType == "byCustomer" || reportType == "byBranch")
            {
                vm.IsGrouped = true;
                vm.GroupedRows = list
                    .GroupBy(c => reportType == "byBank"
                        ? (c.Bank?.LocalizedName ?? c.BankName ?? "غير محدد")
                        : reportType == "byCustomer"
                            ? (c.Customer != null ? $"{c.Customer.Code} - {c.Customer.LocalizedName}" : (c.DrawerName ?? "غير محدد"))
                            : (c.Branch?.LocalizedName ?? "غير محدد"))
                    .Select(g => new ChequeGroupedRow
                    {
                        GroupName = g.Key,
                        Count = g.Count(),
                        OriginalLocal = g.Sum(x => x.OriginalAmountLocal),
                        CollectedLocal = g.Sum(x => x.CollectedAmountLocal),
                        ReturnedLocal = g.Sum(x => x.ReturnedAmountLocal),
                        RemainingLocal = g.Sum(x => x.RemainingAmountLocal)
                    })
                    .OrderByDescending(x => x.OriginalLocal)
                    .ToList();
                return vm;
            }

            vm.ChequeRows = list.Select(c => new ERP.Application.DTOs.ChequeListItemDto
            {
                Id = c.Id,
                ChequeNumber = c.ChequeNumber,
                CustomerCode = c.Customer?.Code,
                CustomerName = c.Customer?.LocalizedName,
                DrawerName = c.DrawerName,
                BankName = c.Bank?.LocalizedName ?? c.BankName,
                ChequeDate = c.ChequeDate,
                DueDate = c.DueDate,
                CurrencyCode = c.Currency?.Code ?? "EGP",
                OriginalAmountForeign = c.OriginalAmountForeign,
                OriginalAmountLocal = c.OriginalAmountLocal,
                CollectedAmountForeign = c.CollectedAmountForeign,
                ReturnedAmountForeign = c.ReturnedAmountForeign,
                RemainingAmountForeign = c.RemainingAmountForeign,
                Status = c.Status,
                StatusText = ERP.Infrastructure.Services.ChequeService.GetStatusTextAr(c.Status),
                BranchName = c.Branch?.LocalizedName ?? "",
                VoucherHeaderId = c.VoucherHeaderId,
                VoucherNumber = c.VoucherHeader?.VoucherNumber ?? c.IncomingChequeReceipt?.ReceiptNumber ?? "",
                IncomingChequeReceiptId = c.IncomingChequeReceiptId,
                ReceiptNumber = c.IncomingChequeReceipt?.ReceiptNumber,
                DepositBankAccountName = c.DepositBankAccount != null ? $"{c.DepositBankAccount.Code} - {c.DepositBankAccount.LocalizedName}" : null
            }).ToList();

            return vm;
        }
        #endregion
    }

    public class ChequeReportViewModel
    {
        public string ReportType { get; set; } = "received";
        public string Title { get; set; } = "";
        public string? Search { get; set; }
        public int? BankId { get; set; }
        public int? BranchId { get; set; }
        public ChequeStatus? Status { get; set; }
        public DateTime? FromDate { get; set; }
        public DateTime? ToDate { get; set; }
        public int? ChequeId { get; set; }
        public bool IsGrouped { get; set; }
        public bool IsHistory { get; set; }
        public List<ERP.Application.DTOs.ChequeListItemDto> ChequeRows { get; set; } = new();
        public List<ChequeGroupedRow> GroupedRows { get; set; } = new();
        public List<ERP.Application.DTOs.ChequeHistoryItemDto> HistoryRows { get; set; } = new();
    }

    public class ChequeGroupedRow
    {
        public string GroupName { get; set; } = "";
        public int Count { get; set; }
        public decimal OriginalLocal { get; set; }
        public decimal CollectedLocal { get; set; }
        public decimal ReturnedLocal { get; set; }
        public decimal RemainingLocal { get; set; }
    }
}
