using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using ERP.Application.DTOs;
using ERP.Application.DTOs.FixedAssets;
using ERP.Application.DTOs.Reports;
using ERP.Application.DTOs.Revaluation;
using ERP.Application.Interfaces;
using ERP.Domain.Entities;
using ERP.Domain.Enums;
using ERP.Infrastructure.Data;
using ERP.Infrastructure.Identity;
using ERP.Infrastructure.Services;
using ERP.Web.Controllers;
using ERP.Web.Models;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Caching.Memory;
using Moq;
using Xunit;
using UnitEntity = ERP.Domain.Entities.Unit;

namespace ERP.Tests.Unit
{
    public class AuditP0RemediationTests
    {
        private static ErpDbContext CreateDbContext(string dbName, int branchId = 1, bool isSuperAdmin = true)
        {
            var userMock = new Mock<ICurrentUserService>();
            userMock.Setup(u => u.BranchId).Returns(branchId);
            userMock.Setup(u => u.IsSuperAdmin).Returns(isSuperAdmin);
            userMock.Setup(u => u.IsAuthenticated).Returns(true);

            var options = new DbContextOptionsBuilder<ErpDbContext>()
                .UseInMemoryDatabase(dbName)
                .ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning))
                .Options;

            return new ErpDbContext(options, userMock.Object);
        }

        private static Mock<ICurrentUserContext> CreateUserContext(int branchId = 1, int companyId = 1, bool hasAllBranches = false, string userId = "usr-b1")
        {
            var mock = new Mock<ICurrentUserContext>();
            mock.Setup(u => u.IsAuthenticated).Returns(true);
            mock.Setup(u => u.UserId).Returns(userId);
            mock.Setup(u => u.Username).Returns("tester");
            mock.Setup(u => u.BranchId).Returns(branchId);
            mock.Setup(u => u.CompanyId).Returns(companyId);
            mock.Setup(u => u.FiscalYearId).Returns(1);
            mock.Setup(u => u.HasAllBranches).Returns(hasAllBranches);
            mock.Setup(u => u.CanAccessBranch(It.IsAny<int>())).Returns<int>(b => hasAllBranches || b == branchId);
            mock.Setup(u => u.CanAccessCompany(It.IsAny<int>())).Returns<int>(c => hasAllBranches || c == companyId);
            return mock;
        }

        private static Mock<UserManager<ApplicationUser>> CreateUserManagerMock()
        {
            var store = new Mock<IUserStore<ApplicationUser>>();
            return new Mock<UserManager<ApplicationUser>>(store.Object, null!, null!, null!, null!, null!, null!, null!, null!);
        }

        private static Mock<RoleManager<ApplicationRole>> CreateRoleManagerMock()
        {
            var store = new Mock<IRoleStore<ApplicationRole>>();
            return new Mock<RoleManager<ApplicationRole>>(store.Object, null!, null!, null!, null!);
        }

        private static async Task SeedOrgAndAccountsAsync(ErpDbContext db)
        {
            db.Companies.AddRange(
                new Company { Id = 1, Code = "C1", Name = "Co1", NameAr = "شركة 1", NameEn = "Co1", IsActive = true },
                new Company { Id = 2, Code = "C2", Name = "Co2", NameAr = "شركة 2", NameEn = "Co2", IsActive = true });
            db.Branches.AddRange(
                new Branch { Id = 1, CompanyId = 1, Code = "B1", BranchCode = "B1", Name = "Br1", NameAr = "فرع 1", NameEn = "Br1", IsActive = true },
                new Branch { Id = 2, CompanyId = 2, Code = "B2", BranchCode = "B2", Name = "Br2", NameAr = "فرع 2", NameEn = "Br2", IsActive = true });
            db.Currencies.AddRange(
                new Currency { Id = 1, Code = "EGP", NameAr = "جنيه", NameEn = "EGP", ExchangeRate = 1m, IsBaseCurrency = true, IsActive = true },
                new Currency { Id = 2, Code = "USD", NameAr = "دولار", NameEn = "USD", ExchangeRate = 50m, IsBaseCurrency = false, IsActive = true });
            db.FiscalYears.Add(new FiscalYear
            {
                Id = 1, Year = "2026", Name = "2026", NameAr = "2026",
                StartDate = new DateTime(2026, 1, 1), EndDate = new DateTime(2026, 12, 31),
                IsActive = true, IsClosed = false
            });
            for (int m = 1; m <= 12; m++)
            {
                db.FiscalPeriods.Add(new FiscalPeriod
                {
                    Id = m, FiscalYearId = 1, PeriodNumber = m,
                    NameAr = $"فترة {m}", NameEn = $"Period {m}",
                    StartDate = new DateTime(2026, m, 1),
                    EndDate = new DateTime(2026, m, DateTime.DaysInMonth(2026, m)),
                    IsClosed = false
                });
            }
            db.GLAccounts.AddRange(
                new GLAccount { Id = 1, Code = "110201", NameAr = "العملاء", NameEn = "AR", AccountCategory = AccountCategory.Assets, AccountNature = AccountNature.Debit, IsControlAccount = true, IsReconciliationAccount = true, SubLedgerType = SubLedgerType.Customer, IsActive = true },
                new GLAccount { Id = 2, Code = "210101", NameAr = "الموردون", NameEn = "AP", AccountCategory = AccountCategory.Liabilities, AccountNature = AccountNature.Credit, IsControlAccount = true, IsReconciliationAccount = true, SubLedgerType = SubLedgerType.Vendor, IsActive = true },
                new GLAccount { Id = 3, Code = "210103", NameAr = "أوراق الدفع", NameEn = "Notes Payable", AccountCategory = AccountCategory.Liabilities, AccountNature = AccountNature.Credit, IsActive = true },
                new GLAccount { Id = 4, Code = "11010201", NameAr = "البنك", NameEn = "Bank", AccountCategory = AccountCategory.Assets, AccountNature = AccountNature.Debit, SubLedgerType = SubLedgerType.Bank, IsActive = true },
                new GLAccount { Id = 5, Code = "110301", NameAr = "المخزون", NameEn = "Inventory", AccountCategory = AccountCategory.Assets, AccountNature = AccountNature.Debit, IsActive = true },
                new GLAccount { Id = 6, Code = "410101", NameAr = "المبيعات", NameEn = "Sales", AccountCategory = AccountCategory.Revenues, AccountNature = AccountNature.Credit, IsActive = true },
                new GLAccount { Id = 7, Code = "510101", NameAr = "تكلفة المبيعات", NameEn = "COGS", AccountCategory = AccountCategory.Expenses, AccountNature = AccountNature.Debit, IsActive = true },
                new GLAccount { Id = 8, Code = "110101", NameAr = "الخزينة", NameEn = "Cash", AccountCategory = AccountCategory.Assets, AccountNature = AccountNature.Debit, IsActive = true },
                new GLAccount { Id = 9, Code = "120101", NameAr = "أصول ثابتة", NameEn = "Fixed Assets", AccountCategory = AccountCategory.Assets, AccountNature = AccountNature.Debit, IsActive = true },
                new GLAccount { Id = 10, Code = "120102", NameAr = "مجمع إهلاك", NameEn = "Acc Dep", AccountCategory = AccountCategory.Liabilities, AccountNature = AccountNature.Credit, IsActive = true },
                new GLAccount { Id = 11, Code = "520201", NameAr = "مصروف إهلاك", NameEn = "Dep Exp", AccountCategory = AccountCategory.Expenses, AccountNature = AccountNature.Debit, IsActive = true },
                new GLAccount { Id = 12, Code = "420201", NameAr = "أرباح بيع أصول", NameEn = "Gain", AccountCategory = AccountCategory.Revenues, AccountNature = AccountNature.Credit, IsActive = true },
                new GLAccount { Id = 13, Code = "520202", NameAr = "خسائر بيع أصول", NameEn = "Loss", AccountCategory = AccountCategory.Expenses, AccountNature = AccountNature.Debit, IsActive = true },
                new GLAccount { Id = 14, Code = "120201", NameAr = "مشروعات تحت التنفيذ", NameEn = "CIP", AccountCategory = AccountCategory.Assets, AccountNature = AccountNature.Debit, IsActive = true }
            );
            await db.SaveChangesAsync();
        }

        [Fact]
        public async Task FiscalPeriod_TogglePeriodClose_BlocksReopeningMonthInClosedYear_AndAllowsClosingOpenMonth()
        {
            await using var db = CreateDbContext(Guid.NewGuid().ToString("N"));
            db.SuppressAutoAudit = true;
            await SeedOrgAndAccountsAsync(db);
            var audit = new Mock<IAuditService>();
            var svc = new FiscalPeriodService(db, audit.Object);

            // Open FY: closing an open period must succeed
            var closeRes = await svc.TogglePeriodCloseAsync(5, "u1");
            Assert.True(closeRes.Success);
            Assert.True(closeRes.NewStatus);

            // Close the Fiscal Year itself -> attempting to RE-OPEN closed period 5 must be blocked
            var fy = await db.FiscalYears.SingleAsync(f => f.Id == 1);
            fy.IsClosed = true;
            await db.SaveChangesAsync();

            var reopenRes = await svc.TogglePeriodCloseAsync(5, "u1");
            Assert.False(reopenRes.Success);
            Assert.Contains("سنة مالية مغلقة", reopenRes.Message);

            // Closing an open period (6) inside a closed FY must be allowed
            var closeInsideClosedFy = await svc.TogglePeriodCloseAsync(6, "u1");
            Assert.True(closeInsideClosedFy.Success);
            Assert.True(closeInsideClosedFy.NewStatus);
        }

        [Fact]
        public async Task InventoryCosting_SyncDocumentCostJournalEntry_SkipsClosedMonthlyPeriod()
        {
            await using var db = CreateDbContext(Guid.NewGuid().ToString("N"));
            db.SuppressAutoAudit = true;
            await SeedOrgAndAccountsAsync(db);
            var audit = new Mock<IAuditService>();
            var fp = new FiscalPeriodService(db, audit.Object);
            var costing = new InventoryCostingService(db, audit.Object, fp);

            db.Warehouses.Add(new Warehouse { Id = 1, BranchId = 1, Code = "W1", NameAr = "مخزن", NameEn = "W1", IsActive = true });
            db.Units.Add(new UnitEntity { Id = 1, Code = "PCS", NameAr = "قطعة", NameEn = "PCS", IsActive = true });
            db.Items.Add(new Item { Id = 1, Code = "I1", NameAr = "صنف", NameEn = "Item", IsActive = true });
            db.TransactionTypes.AddRange(
                new TransactionType { Id = 1, Code = "PI", NameAr = "شراء", NameEn = "PI", Module = TransactionModule.Purchase, BaseNature = DocumentBaseNature.Invoice, InventoryEffect = InventoryEffect.ReceiveStock, AccountingEffect = AccountingEffect.FullInvoiceAndCOGS, IsActive = true },
                new TransactionType { Id = 2, Code = "SI", NameAr = "بيع", NameEn = "SI", Module = TransactionModule.Sales, BaseNature = DocumentBaseNature.Invoice, InventoryEffect = InventoryEffect.IssueStock, AccountingEffect = AccountingEffect.FullInvoiceAndCOGS, IsActive = true });

            var jv = new JournalEntryHeader
            {
                Id = 100, BranchId = 1, FiscalYearId = 1, EntryNumber = "JV-SI-1", EntryDate = new DateTime(2026, 5, 10),
                Status = JournalEntryStatus.Posted, SourceDocumentType = SourceDocumentType.SalesInvoice, SourceDocumentId = 20,
                TotalDebitLocal = 500m, TotalCreditLocal = 500m,
                Lines = new List<JournalEntryLine>
                {
                    new() { LineNumber = 1, AccountId = 7, CurrencyId = 1, ExchangeRate = 1m, DebitForeign = 100m, DebitLocal = 100m },
                    new() { LineNumber = 2, AccountId = 5, CurrencyId = 1, ExchangeRate = 1m, CreditForeign = 100m, CreditLocal = 100m },
                    new() { LineNumber = 3, AccountId = 1, CurrencyId = 1, ExchangeRate = 1m, DebitForeign = 400m, DebitLocal = 400m },
                    new() { LineNumber = 4, AccountId = 6, CurrencyId = 1, ExchangeRate = 1m, CreditForeign = 400m, CreditLocal = 400m }
                }
            };
            db.JournalEntryHeaders.Add(jv);
            db.DocumentHeaders.AddRange(
                new DocumentHeader
                {
                    Id = 10, BranchId = 1, FiscalYearId = 1, TransactionTypeId = 1, DocumentNumber = "PI-1",
                    DocumentDate = new DateTime(2026, 5, 1), WarehouseId = 1, CurrencyId = 1, ExchangeRate = 1m,
                    Status = DocumentStatus.Posted, InventoryEffect = InventoryEffect.ReceiveStock, AccountingEffect = AccountingEffect.FullInvoiceAndCOGS,
                    Lines = new List<DocumentLine> { new() { Id = 1, ItemId = 1, UnitId = 1, WarehouseId = 1, Quantity = 10m, ConversionRate = 1m, UnitPrice = 200m, LineTotal = 2000m, UnitCost = 200m, TotalCost = 2000m } }
                },
                new DocumentHeader
                {
                    Id = 20, BranchId = 1, FiscalYearId = 1, TransactionTypeId = 2, DocumentNumber = "SI-1",
                    DocumentDate = new DateTime(2026, 5, 10), WarehouseId = 1, CurrencyId = 1, ExchangeRate = 1m,
                    Status = DocumentStatus.Posted, InventoryEffect = InventoryEffect.IssueStock, AccountingEffect = AccountingEffect.FullInvoiceAndCOGS,
                    JournalEntryHeaderId = 100,
                    Lines = new List<DocumentLine> { new() { Id = 2, ItemId = 1, UnitId = 1, WarehouseId = 1, Quantity = 1m, ConversionRate = 1m, UnitPrice = 400m, LineTotal = 400m, UnitCost = 100m, TotalCost = 100m } }
                });
            // Close ONLY month 5 (FiscalYear 1 remains OPEN)
            (await db.FiscalPeriods.SingleAsync(p => p.Id == 5)).IsClosed = true;
            await db.SaveChangesAsync();

            var res = await costing.RecalculateItemMovingAverageAsync(1, 1, 1, "u1");
            Assert.True(res.Success);

            var persistedJv = await db.JournalEntryHeaders.Include(j => j.Lines).AsNoTracking().SingleAsync(j => j.Id == 100);
            Assert.Equal(100m, persistedJv.Lines.Single(l => l.AccountId == 7).DebitLocal);
            Assert.Equal(100m, persistedJv.Lines.Single(l => l.AccountId == 5).CreditLocal);
        }

        [Fact]
        public async Task OutgoingCheque_ReturnClearedCheque_RestoresVendorBalanceAndNetsNotesPayable()
        {
            await using var db = CreateDbContext(Guid.NewGuid().ToString("N"));
            db.SuppressAutoAudit = true;
            await SeedOrgAndAccountsAsync(db);
            db.VendorCategories.Add(new VendorCategory { Id = 1, BranchId = 1, Code = "VC1", NameAr = "عام", NameEn = "Gen", ControlAccountId = 2, IsActive = true });
            db.Vendors.Add(new Vendor { Id = 1, BranchId = 1, Code = "V1", NameAr = "مورد", NameEn = "V1", VendorCategoryId = 1, CurrencyId = 1, IsActive = true });
            await db.SaveChangesAsync();

            var userCtx = CreateUserContext(branchId: 1);
            var audit = new Mock<IAuditService>();
            var seq = new Mock<ICodeSequenceService>();
            int n = 1;
            seq.Setup(s => s.GetNextCodeAsync(It.IsAny<string>(), It.IsAny<int?>())).ReturnsAsync((string e, int? _) => $"{e[..3]}-{n++}");
            var fp = new FiscalPeriodService(db, audit.Object);
            var val = new JournalEntryValidationService(db);
            var svc = new OutgoingChequeService(db, userCtx.Object, audit.Object, seq.Object, fp, val);

            var issue = await svc.IssueChequesAsync(new CreateOutgoingChequeIssueDto
            {
                IssueDate = new DateTime(2026, 6, 1), VendorId = 1, CurrencyId = 1,
                Cheques = new List<CreateOutgoingChequeLineDto> { new() { ChequeNumber = "OC-RET-1", BankAccountId = 4, DueDate = new DateTime(2026, 7, 1), AmountForeign = 10000m } }
            });
            Assert.True(issue.Success, issue.Message);
            var chq = await db.OutgoingCheques.SingleAsync();

            var clear = await svc.ClearChequeAsync(new ClearOutgoingChequeDto { OutgoingChequeId = chq.Id, ClearDate = new DateTime(2026, 6, 5), BankAccountId = 4 });
            Assert.True(clear.Success, clear.Message);

            var ret = await svc.ReturnChequeAsync(new ReturnOutgoingChequeDto { OutgoingChequeId = chq.Id, ReturnDate = new DateTime(2026, 6, 10), ReturnReason = "مرتد من البنك" });
            Assert.True(ret.Success, ret.Message);

            var allLines = await db.JournalEntryLines.AsNoTracking().ToListAsync();
            // Notes Payable (3) must net to zero; Bank (4) must net to zero; Vendor (2) must net to zero (original debit restored by credit)
            Assert.Equal(0m, allLines.Where(l => l.AccountId == 3).Sum(l => l.DebitLocal - l.CreditLocal));
            Assert.Equal(0m, allLines.Where(l => l.AccountId == 4).Sum(l => l.DebitLocal - l.CreditLocal));
            Assert.Equal(0m, allLines.Where(l => l.AccountId == 2 && l.SubLedgerType == SubLedgerType.Vendor && l.SubLedgerId == 1).Sum(l => l.DebitLocal - l.CreditLocal));
        }

        [Fact]
        public async Task UniversalDocument_DeleteDocument_BlocksConsumedReceipt_AndRecalculatesCostForUnconsumedReceipt()
        {
            await using var db = CreateDbContext(Guid.NewGuid().ToString("N"));
            db.SuppressAutoAudit = true;
            await SeedOrgAndAccountsAsync(db);
            db.Warehouses.Add(new Warehouse { Id = 1, BranchId = 1, Code = "W1", NameAr = "مخزن", NameEn = "W1", IsActive = true });
            db.Units.Add(new UnitEntity { Id = 1, Code = "PCS", NameAr = "قطعة", NameEn = "PCS", IsActive = true });
            db.Items.Add(new Item { Id = 1, Code = "I1", NameAr = "صنف", NameEn = "Item", IsActive = true });
            db.ItemUnits.Add(new ItemUnit { Id = 1, ItemId = 1, UnitId = 1, ConversionFactor = 1m, IsDefaultPurchase = true, IsDefaultSales = true, IsActive = true });
            db.TransactionTypes.AddRange(
                new TransactionType { Id = 1, Code = "PI", NameAr = "شراء", NameEn = "PI", Module = TransactionModule.Purchase, BaseNature = DocumentBaseNature.Invoice, InventoryEffect = InventoryEffect.ReceiveStock, AccountingEffect = AccountingEffect.None, IsCashAllowed = true, IsCreditAllowed = true, DefaultWarehouseId = 1, IsActive = true },
                new TransactionType { Id = 2, Code = "SI", NameAr = "بيع", NameEn = "SI", Module = TransactionModule.Sales, BaseNature = DocumentBaseNature.Invoice, InventoryEffect = InventoryEffect.IssueStock, AccountingEffect = AccountingEffect.None, IsCashAllowed = true, IsCreditAllowed = true, DefaultWarehouseId = 1, IsActive = true });
            await db.SaveChangesAsync();

            var userCtx = CreateUserContext(branchId: 1, hasAllBranches: true);
            var audit = new Mock<IAuditService>();
            var seq = new Mock<ICodeSequenceService>();
            var cache = new MemoryCache(new MemoryCacheOptions());
            var ttSvc = new TransactionTypeService(db, cache, userCtx.Object, audit.Object);
            var fpSvc = new FiscalPeriodService(db, audit.Object);
            var costingSvc = new InventoryCostingService(db, audit.Object, fpSvc);
            var docSvc = new UniversalDocumentService(db, ttSvc, new SerialNumberService(db), seq.Object, userCtx.Object, audit.Object, fpSvc, costingService: costingSvc);

            // Receipt 1: 10 @ 100
            var r1 = await docSvc.CreateDocumentAsync(new DocumentHeaderDto { BranchId = 1, TransactionTypeId = 1, DocumentDate = new DateTime(2026, 6, 1), WarehouseId = 1, CurrencyId = 1, Lines = new() { new() { ItemId = 1, UnitId = 1, Quantity = 10, UnitPrice = 100m } } }, "u1", true);
            // Receipt 2: 5 @ 200 (unconsumed beyond the 2 sold? Wait: total 15, sell 12 -> cannot delete r1!)
            var r2 = await docSvc.CreateDocumentAsync(new DocumentHeaderDto { BranchId = 1, TransactionTypeId = 1, DocumentDate = new DateTime(2026, 6, 2), WarehouseId = 1, CurrencyId = 1, Lines = new() { new() { ItemId = 1, UnitId = 1, Quantity = 5, UnitPrice = 200m } } }, "u1", true);
            var sale = await docSvc.CreateDocumentAsync(new DocumentHeaderDto { BranchId = 1, TransactionTypeId = 2, DocumentDate = new DateTime(2026, 6, 3), WarehouseId = 1, CurrencyId = 1, Lines = new() { new() { ItemId = 1, UnitId = 1, Quantity = 12, UnitPrice = 300m } } }, "u1", true);
            Assert.True(r1.Success && r2.Success && sale.Success);

            // Deleting Receipt 1 (10 qty) would leave only 5 - 12 = -7 -> MUST BE BLOCKED
            var blockedDel = await docSvc.DeleteDocumentAsync(r1.DocumentId!.Value, "u1");
            Assert.False(blockedDel.Success);

            // Delete Sale first, then delete Receipt 2 (5 @ 200) -> ItemWarehouseCost MUST recalculate back to 10 @ 100!
            Assert.True((await docSvc.DeleteDocumentAsync(sale.DocumentId!.Value, "u1")).Success);
            Assert.True((await docSvc.DeleteDocumentAsync(r2.DocumentId!.Value, "u1")).Success);

            var cost = await db.ItemWarehouseCosts.AsNoTracking().SingleAsync(c => c.ItemId == 1 && c.WarehouseId == 1);
            Assert.Equal(10m, cost.CurrentQuantity);
            Assert.Equal(100m, cost.MovingAverageCost);
        }

        [Fact]
        public async Task FixedAsset_UpdateAsset_PreservesOpeningDepreciation_AndBlocksCrossBranch()
        {
            await using var db = CreateDbContext(Guid.NewGuid().ToString("N"));
            db.SuppressAutoAudit = true;
            await SeedOrgAndAccountsAsync(db);
            db.AssetCategories.Add(new AssetCategory
            {
                Id = 1, Code = "CAT1", NameAr = "آلات", NameEn = "Mach",
                DefaultUsefulLifeMonths = 60, DefaultDepreciationMethod = DepreciationMethod.StraightLine,
                AssetCostAccountId = 9, AccumulatedDepreciationAccountId = 10, DepreciationExpenseAccountId = 11,
                DisposalGainAccountId = 12, DisposalLossAccountId = 13, CipAccountId = 14, IsActive = true
            });
            db.FixedAssets.Add(new FixedAsset
            {
                Id = 1, AssetCode = "FA-1", NameAr = "آلة", NameEn = "Machine", AssetCategoryId = 1,
                BranchId = 1, CurrencyId = 1, ExchangeRate = 1m, InitialCostLocal = 10000m, CurrentCostLocal = 10000m,
                OpeningAccumulatedDepreciation = 2000m, CurrentAccumulatedDepreciation = 2000m, CurrentBookValue = 8000m,
                PurchaseInvoiceReference = "INV-OLD-99", TotalExpectedUnits = 5000m, Status = AssetStatus.InService
            });
            await db.SaveChangesAsync();

            var audit = new Mock<IAuditService>();
            var fp = new FiscalPeriodService(db, audit.Object);
            var val = new JournalEntryValidationService(db);

            // Cross-branch user (Branch 2) blocked
            var b2Svc = new FixedAssetService(db, fp, val, audit.Object, CreateUserContext(branchId: 2, companyId: 2).Object);
            var denied = await b2Svc.UpdateAssetAsync(new UpdateFixedAssetDto { Id = 1, NameAr = "hack", AssetCategoryId = 1, InitialCostLocal = 10000m }, "u2");
            Assert.False(denied.Success);

            // Branch 1 user updates with null PurchaseInvoiceReference & 0 TotalExpectedUnits -> preserved!
            var b1Svc = new FixedAssetService(db, fp, val, audit.Object, CreateUserContext(branchId: 1).Object);
            var ok = await b1Svc.UpdateAssetAsync(new UpdateFixedAssetDto
            {
                Id = 1, NameAr = "آلة محدثة", AssetCategoryId = 1, InitialCostLocal = 10000m,
                OpeningAccumulatedDepreciation = 2000m, PurchaseInvoiceReference = null, TotalExpectedUnits = 0m
            }, "u1");
            Assert.True(ok.Success, ok.Message);

            var updated = await db.FixedAssets.AsNoTracking().SingleAsync(a => a.Id == 1);
            Assert.Equal("INV-OLD-99", updated.PurchaseInvoiceReference);
            Assert.Equal(5000m, updated.TotalExpectedUnits);
            Assert.Equal(2000m, updated.OpeningAccumulatedDepreciation);
        }

        [Fact]
        public async Task AuditController_NonSuperAdmin_BlocksCrossBranchDetails_AndScopesIndex()
        {
            await using var db = CreateDbContext(Guid.NewGuid().ToString("N"));
            db.SuppressAutoAudit = true;
            await SeedOrgAndAccountsAsync(db);
            db.AuditLogs.AddRange(
                new AuditLog { Id = 1, BranchId = 1, CompanyId = 1, Action = "Create", EntityName = "Customer", UserName = "u1", TimestampUtc = DateTime.UtcNow },
                new AuditLog { Id = 2, BranchId = 2, CompanyId = 2, Action = "Create", EntityName = "Customer", UserName = "u2", TimestampUtc = DateTime.UtcNow });
            await db.SaveChangesAsync();

            var controller = new AuditController(db, CreateUserContext(branchId: 1, companyId: 1, hasAllBranches: false).Object);

            // Cross-branch Details returns Forbid
            Assert.IsType<ForbidResult>(await controller.Details(2));

            // Cross-branch Index filter returns Forbid
            Assert.IsType<ForbidResult>(await controller.Index(new AuditFilterViewModel { BranchId = 2 }));

            // Scoped Index returns only Branch 1 record
            var viewRes = Assert.IsType<ViewResult>(await controller.Index(new AuditFilterViewModel()));
            var model = Assert.IsType<AuditListViewModel>(viewRes.Model);
            Assert.Single(model.Items);
            Assert.Equal(1, model.Items[0].Id);
        }

        [Fact]
        public async Task ForeignCurrencyRevaluation_BlocksCrossBranchAccess()
        {
            await using var db = CreateDbContext(Guid.NewGuid().ToString("N"));
            db.SuppressAutoAudit = true;
            await SeedOrgAndAccountsAsync(db);
            db.RevaluationHeaders.Add(new RevaluationHeader
            {
                Id = 1, RevaluationNumber = "REV-B2-1", RevaluationDate = new DateTime(2026, 6, 30),
                CompanyId = 2, BranchId = 2, FiscalYearId = 1, Status = RevaluationStatus.Draft
            });
            await db.SaveChangesAsync();

            var userCtx = CreateUserContext(branchId: 1, companyId: 1, hasAllBranches: false);
            var audit = new Mock<IAuditService>();
            var svc = new ForeignCurrencyRevaluationService(db, new CurrencyRateService(db, audit.Object, userCtx.Object), new FiscalPeriodService(db, audit.Object), new JournalEntryValidationService(db), userCtx.Object, audit.Object);

            Assert.Null(await svc.GetRevaluationByIdAsync(1));
            Assert.False((await svc.ApproveAndPostAsync(1, "u1")).Success);
            Assert.False((await svc.DeleteAsync(1, "u1")).Success);
        }

        [Fact]
        public async Task CurrencyRate_And_PurchasePriceHistory_BlockCrossBranchAccess()
        {
            await using var db = CreateDbContext(Guid.NewGuid().ToString("N"));
            db.SuppressAutoAudit = true;
            await SeedOrgAndAccountsAsync(db);
            db.Customers.Add(new Customer { Id = 2, BranchId = 2, Code = "C-B2", NameAr = "عميل سري", NameEn = "Secret Cust", CurrencyId = 2, IsActive = true });
            db.Units.Add(new UnitEntity { Id = 1, Code = "PCS", NameAr = "قطعة", NameEn = "PCS", IsActive = true });
            db.Items.Add(new Item { Id = 1, Code = "I1", NameAr = "صنف", NameEn = "Item", IsActive = true });
            db.TransactionTypes.Add(new TransactionType { Id = 1, Code = "PI", NameAr = "شراء", NameEn = "PI", Module = TransactionModule.Purchase, BaseNature = DocumentBaseNature.Invoice, IsActive = true });
            db.DocumentHeaders.Add(new DocumentHeader
            {
                Id = 1, BranchId = 2, FiscalYearId = 1, TransactionTypeId = 1, DocumentNumber = "PI-B2",
                DocumentDate = new DateTime(2026, 5, 1), CurrencyId = 1, Status = DocumentStatus.Posted,
                Lines = new List<DocumentLine> { new() { Id = 1, ItemId = 1, UnitId = 1, Quantity = 1, UnitPrice = 999m, LineTotal = 999m } }
            });
            await db.SaveChangesAsync();

            var b1User = CreateUserContext(branchId: 1, companyId: 1, hasAllBranches: false);
            var rateSvc = new CurrencyRateService(db, new Mock<IAuditService>().Object, b1User.Object);
            Assert.Null(await rateSvc.GetPartyCurrencyAsync("Customer", 2));

            var purRpt = new PurchaseReportService(db, b1User.Object);
            var report = await purRpt.GetPurchasePriceHistoryReportAsync(new PurchaseReportFilterDto { BranchId = 2 });
            Assert.Empty(report.Items);
        }

        [Fact]
        public async Task UserBranchController_BlocksNonAdminSelfEscalationToHasAllBranches()
        {
            await using var db = CreateDbContext(Guid.NewGuid().ToString("N"));
            db.SuppressAutoAudit = true;
            await SeedOrgAndAccountsAsync(db);
            var userMgr = CreateUserManagerMock();
            var controller = new UserBranchController(db, userMgr.Object, CreateUserContext(branchId: 1, companyId: 1, hasAllBranches: false).Object, new Mock<IAuditService>().Object);

            var res = await controller.SaveAssignment("usr-b1", hasAllBranches: true, new List<int> { 1 }, 1);
            Assert.IsType<ForbidResult>(res);
        }

        [Fact]
        public async Task RoleController_ToggleActive_BlocksDeactivatingReservedAdminRoles()
        {
            await using var db = CreateDbContext(Guid.NewGuid().ToString("N"));
            var roleMgr = CreateRoleManagerMock();
            var adminRole = new ApplicationRole { Id = "r1", Name = "Admin", IsActive = true };
            roleMgr.Setup(r => r.FindByIdAsync("r1")).ReturnsAsync(adminRole);

            var localizerMock = new Mock<Microsoft.Extensions.Localization.IStringLocalizer<ERP.Web.Resources.SharedResource>>();
            var controller = new RoleController(
                roleMgr.Object,
                CreateUserManagerMock().Object,
                db,
                CreateUserContext(hasAllBranches: true).Object,
                new Mock<IAuditService>().Object,
                new Mock<ITransactionTypeService>().Object,
                localizerMock.Object);
            controller.TempData = new TempDataDictionary(new DefaultHttpContext(), Mock.Of<ITempDataProvider>());

            var res = await controller.ToggleActive("r1");
            Assert.IsType<RedirectToActionResult>(res);
            Assert.True(adminRole.IsActive);
            roleMgr.Verify(r => r.UpdateAsync(It.IsAny<ApplicationRole>()), Times.Never);
        }

        [Fact]
        public async Task SeedData_Permissions_SeedsPreviouslyMissingModules()
        {
            await using var db = CreateDbContext(Guid.NewGuid().ToString("N"));
            await SeedData.EnsurePermissionsAndRolesAsync(db);

            var codes = (await db.Permissions.Select(p => p.Code).ToListAsync()).ToHashSet(StringComparer.OrdinalIgnoreCase);
            string[] expected =
            {
                "Cash.OutgoingCheque.View",
                "Cash.OutgoingCheque.Issue",
                "Accounting.CurrencyRevaluation.Approve",
                "FixedAssets.Asset.Edit",
                "SystemSettings.PrintTemplates.Edit",
                "MasterData.CurrencyRates.Override",
                "Administration.JournalMaintenance.View",
                "Administration.JournalMaintenance.Rebuild",
                "Reports.SubLedgerSummary.View",
                "Sales.ReportsCatalog.View",
                "Purchases.ReportsCatalog.View",
                "Inventory.ReportsCatalog.View"
            };

            foreach (var code in expected)
            {
                Assert.Contains(code, codes);
            }
        }
    }
}
