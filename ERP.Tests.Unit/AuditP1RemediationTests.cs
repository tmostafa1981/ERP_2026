using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Text.Json;
using System.Threading.Tasks;
using ERP.Application.DTOs;
using ERP.Application.DTOs.Reports;
using ERP.Application.Interfaces;
using ERP.Application.Models;
using ERP.Domain.Entities;
using ERP.Domain.Enums;
using ERP.Infrastructure.Data;
using ERP.Infrastructure.Services;
using ERP.Infrastructure.Services.Printing;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;
using UnitEntity = ERP.Domain.Entities.Unit;

namespace ERP.Tests.Unit
{
    public class AuditP1RemediationTests
    {
        private static ErpDbContext CreateDbContext(string dbName, int branchId = 1, bool isSuperAdmin = true, ICurrentUserContext? userCtx = null)
        {
            var userMock = new Mock<ICurrentUserService>();
            userMock.Setup(u => u.BranchId).Returns(branchId);
            userMock.Setup(u => u.IsSuperAdmin).Returns(isSuperAdmin);
            userMock.Setup(u => u.IsAuthenticated).Returns(true);
            userMock.Setup(u => u.UserId).Returns(userCtx?.UserId ?? "usr-p1");

            var options = new DbContextOptionsBuilder<ErpDbContext>()
                .UseInMemoryDatabase(dbName)
                .ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning))
                .Options;

            return new ErpDbContext(options, userMock.Object, userCtx);
        }

        private static Mock<ICurrentUserContext> CreateUserContext(
            int branchId = 1, int companyId = 1, bool hasAllBranches = true, string userId = "usr-p1", bool canOverrideRate = false)
        {
            var mock = new Mock<ICurrentUserContext>();
            mock.Setup(u => u.IsAuthenticated).Returns(true);
            mock.Setup(u => u.UserId).Returns(userId);
            mock.Setup(u => u.Username).Returns("p1_tester");
            mock.Setup(u => u.EmployeeCode).Returns("P1-01");
            mock.Setup(u => u.BranchId).Returns(branchId);
            mock.Setup(u => u.CompanyId).Returns(companyId);
            mock.Setup(u => u.FiscalYearId).Returns(1);
            mock.Setup(u => u.HasAllBranches).Returns(hasAllBranches);
            mock.Setup(u => u.CanAccessBranch(It.IsAny<int>())).Returns<int>(b => hasAllBranches || b == branchId);
            mock.Setup(u => u.CanAccessCompany(It.IsAny<int>())).Returns<int>(c => hasAllBranches || c == companyId);
            mock.Setup(u => u.HasPermission(It.IsAny<string>())).Returns<string>(p =>
                p == "MasterData.CurrencyRates.Override" && canOverrideRate);
            return mock;
        }

        private static async Task SeedBaseOrgAsync(ErpDbContext db)
        {
            db.Companies.Add(new Company { Id = 1, Code = "C1", Name = "Co1", NameAr = "شركة 1", NameEn = "Co1", IsActive = true });
            db.Branches.AddRange(
                new Branch { Id = 1, CompanyId = 1, Code = "B1", BranchCode = "B1", Name = "Br1", NameAr = "فرع 1", NameEn = "Br1", IsActive = true },
                new Branch { Id = 2, CompanyId = 1, Code = "B2", BranchCode = "B2", Name = "Br2", NameAr = "فرع 2", NameEn = "Br2", IsActive = true });
            db.Warehouses.AddRange(
                new Warehouse { Id = 1, BranchId = 1, Code = "W1", NameAr = "مخزن 1", NameEn = "WH1", IsActive = true },
                new Warehouse { Id = 2, BranchId = 2, Code = "W2", NameAr = "مخزن 2", NameEn = "WH2", IsActive = true });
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
            db.ItemGroups.Add(new ItemGroup { Id = 1, Code = "IG1", NameAr = "مجموعة", NameEn = "Group", IsActive = true });
            db.Units.Add(new UnitEntity { Id = 1, Code = "PCS", NameAr = "قطعة", NameEn = "Piece", IsActive = true });
            db.Items.Add(new Item
            {
                Id = 1, Code = "IT-1", NameAr = "صنف 1", NameEn = "Item 1",
                ItemGroupId = 1, TrackingType = ItemTrackingType.SerialNumber, IsActive = true,
                ItemUnits = new List<ItemUnit>
                {
                    new ItemUnit { Id = 1, ItemId = 1, UnitId = 1, ConversionFactor = 1m, PurchasePrice = 999m, IsDefaultPurchase = true, IsDefaultSales = true }
                }
            });
            await db.SaveChangesAsync();
        }

        // 1. Direct transfer moves serials & RevertTransferredSerialsAsync restores or blocks if sold
        [Fact]
        public async Task SerialNumberService_DirectTransfer_MovesAndReverts_AndBlocksIfSold()
        {
            using var db = CreateDbContext(Guid.NewGuid().ToString());
            await SeedBaseOrgAsync(db);

            db.ItemSerialNumbers.Add(new ItemSerialNumber
            {
                Id = 10, ItemId = 1, SerialNumber = "SN-TR-001", BranchId = 1, WarehouseId = 1, Status = ItemSerialStatus.Available
            });
            await db.SaveChangesAsync();

            var svc = new SerialNumberService(db);
            await svc.TransferSerialsDirectAsync(
                documentId: 100, docType: "TR", itemId: 1,
                fromWarehouseId: 1, fromBranchId: 1, toWarehouseId: 2, toBranchId: 2,
                serialNumbers: new[] { "SN-TR-001" }, docNumber: "TR-100", userId: "u1");

            var moved = await db.ItemSerialNumbers.IgnoreQueryFilters().FirstAsync(s => s.Id == 10);
            Assert.Equal(2, moved.BranchId);
            Assert.Equal(2, moved.WarehouseId);

            // Revert succeeds while still Available at target
            await svc.RevertTransferredSerialsAsync(100, "TR");
            var restored = await db.ItemSerialNumbers.IgnoreQueryFilters().FirstAsync(s => s.Id == 10);
            Assert.Equal(1, restored.BranchId);
            Assert.Equal(1, restored.WarehouseId);

            // Re-transfer then mark Sold -> revert must block
            await svc.TransferSerialsDirectAsync(
                documentId: 101, docType: "TR", itemId: 1,
                fromWarehouseId: 1, fromBranchId: 1, toWarehouseId: 2, toBranchId: 2,
                serialNumbers: new[] { "SN-TR-001" }, docNumber: "TR-101", userId: "u1");
            await svc.MarkSerialsAsIssuedAsync(
                documentId: 200, docType: "SI", itemId: 1, warehouseId: 2, branchId: 2,
                serialNumbers: new[] { "SN-TR-001" }, docNumber: "SI-200", userId: "u1");

            await Assert.ThrowsAsync<InvalidOperationException>(() => svc.RevertTransferredSerialsAsync(101, "TR"));
        }

        // 2. Sales return serial revert restores prior Sold state and prior OutDocId
        [Fact]
        public async Task SerialNumberService_RevertSalesReturn_RestoresPriorSoldStateAndOutDocId()
        {
            using var db = CreateDbContext(Guid.NewGuid().ToString());
            await SeedBaseOrgAsync(db);

            db.ItemSerialNumbers.Add(new ItemSerialNumber
            {
                Id = 20, ItemId = 1, SerialNumber = "SN-SR-001", BranchId = 1, WarehouseId = 1, Status = ItemSerialStatus.Available
            });
            await db.SaveChangesAsync();

            var svc = new SerialNumberService(db);
            await svc.MarkSerialsAsIssuedAsync(
                documentId: 300, docType: "SI", itemId: 1, warehouseId: 1, branchId: 1,
                serialNumbers: new[] { "SN-SR-001" }, partyId: 7, partyName: "عميل 7", docNumber: "SI-300", userId: "u1");
            await svc.RegisterSalesReturnSerialsAsync(
                documentId: 301, docType: "SR", itemId: 1, warehouseId: 2, branchId: 2,
                serialNumbers: new[] { "SN-SR-001" }, partyId: 7, partyName: "عميل 7", docNumber: "SR-301", userId: "u1");

            var afterReturn = await db.ItemSerialNumbers.IgnoreQueryFilters().FirstAsync(s => s.Id == 20);
            Assert.Equal(ItemSerialStatus.Available, afterReturn.Status);
            Assert.Equal(2, afterReturn.BranchId);

            await svc.RevertSalesReturnSerialsAsync(301, "SR");

            var restored = await db.ItemSerialNumbers.IgnoreQueryFilters().FirstAsync(s => s.Id == 20);
            Assert.Equal(ItemSerialStatus.Sold, restored.Status);
            Assert.Equal(300, restored.OutDocId);
            Assert.Equal("SI", restored.OutDocType);
            Assert.Equal(1, restored.BranchId);
            Assert.Equal(1, restored.WarehouseId);
        }

        // 3. Converting a ReserveStock Sales Order does not fail with false stock shortage
        [Fact]
        public async Task InventoryAvailabilityService_ConvertReservedOrder_ReleasesOwnReservation()
        {
            using var db = CreateDbContext(Guid.NewGuid().ToString());
            await SeedBaseOrgAsync(db);

            var nonSerialItem = new Item { Id = 2, Code = "IT-2", NameAr = "صنف غير سيريال", NameEn = "NS", ItemGroupId = 1, TrackingType = ItemTrackingType.None, IsActive = true };
            db.Items.Add(nonSerialItem);

            var ttRec = new TransactionType { Id = 1, Code = "GR", NameAr = "استلام", Module = TransactionModule.Inventory, BaseNature = DocumentBaseNature.ReceiptVoucher, InventoryEffect = InventoryEffect.ReceiveStock, IsActive = true };
            var ttRes = new TransactionType { Id = 2, Code = "SO", NameAr = "أمر بيع", Module = TransactionModule.Sales, BaseNature = DocumentBaseNature.Order, InventoryEffect = InventoryEffect.ReserveStock, IsActive = true };
            var ttInv = new TransactionType { Id = 3, Code = "SI", NameAr = "فاتورة بيع", Module = TransactionModule.Sales, BaseNature = DocumentBaseNature.Invoice, InventoryEffect = InventoryEffect.IssueStock, IsActive = true };
            db.TransactionTypes.AddRange(ttRec, ttRes, ttInv);

            db.DocumentHeaders.Add(new DocumentHeader
            {
                Id = 1, BranchId = 1, FiscalYearId = 1, TransactionTypeId = 1, DocumentNumber = "GR-1",
                DocumentDate = new DateTime(2026, 2, 1), WarehouseId = 1, CurrencyId = 1, Status = DocumentStatus.Posted,
                InventoryEffect = InventoryEffect.ReceiveStock,
                Lines = new List<DocumentLine> { new DocumentLine { Id = 1, ItemId = 2, UnitId = 1, Quantity = 10m, ConversionRate = 1m, WarehouseId = 1 } }
            });
            db.DocumentHeaders.Add(new DocumentHeader
            {
                Id = 2, BranchId = 1, FiscalYearId = 1, TransactionTypeId = 2, DocumentNumber = "SO-1",
                DocumentDate = new DateTime(2026, 2, 2), WarehouseId = 1, CurrencyId = 1, Status = DocumentStatus.Posted,
                InventoryEffect = InventoryEffect.ReserveStock, ConversionStatus = DocumentConversionStatus.Unconverted,
                Lines = new List<DocumentLine> { new DocumentLine { Id = 2, ItemId = 2, UnitId = 1, Quantity = 10m, ConvertedQuantity = 0m, ConversionRate = 1m, WarehouseId = 1 } }
            });
            await db.SaveChangesAsync();

            var availSvc = new InventoryAvailabilityService(db);
            var invoiceDto = new DocumentHeaderDto
            {
                BranchId = 1, TransactionTypeId = 3, WarehouseId = 1,
                Lines = new List<DocumentLineDto>
                {
                    new DocumentLineDto { ItemId = 2, UnitId = 1, Quantity = 10m, ConversionRate = 1m, WarehouseId = 1, SourceDocumentLineId = 2 }
                }
            };

            var (isValid, msg, _) = await availSvc.ValidateDocumentAvailabilityAsync(invoiceDto, allowNegativeStock: false);
            Assert.True(isValid, msg);
        }

        // 4. ProcessTransferCostAsync is idempotent on re-post and uses target warehouse's BranchId
        [Fact]
        public async Task InventoryCostingService_ProcessTransferCost_IdempotentAndUsesTargetBranch()
        {
            using var db = CreateDbContext(Guid.NewGuid().ToString());
            await SeedBaseOrgAsync(db);

            var item = new Item { Id = 2, Code = "IT-2", NameAr = "صنف 2", NameEn = "Item 2", ItemGroupId = 1, TrackingType = ItemTrackingType.None, IsActive = true };
            var ttTr = new TransactionType { Id = 4, Code = "TR", NameAr = "تحويل", Module = TransactionModule.Transfer, BaseNature = DocumentBaseNature.Transfer, InventoryEffect = InventoryEffect.IssueStock, IsActive = true };
            db.Items.Add(item);
            db.TransactionTypes.Add(ttTr);

            db.ItemWarehouseCosts.Add(new ItemWarehouseCost
            {
                Id = 1, BranchId = 1, WarehouseId = 1, ItemId = 2, CurrentQuantity = 10m, TotalCost = 1000m, MovingAverageCost = 100m
            });
            var doc = new DocumentHeader
            {
                Id = 50, BranchId = 1, FiscalYearId = 1, TransactionTypeId = 4, TransactionType = ttTr,
                DocumentNumber = "TR-50", DocumentDate = new DateTime(2026, 3, 1),
                WarehouseId = 1, PartyId = 2, CurrencyId = 1, Status = DocumentStatus.Posted,
                Lines = new List<DocumentLine>
                {
                    new DocumentLine { Id = 50, ItemId = 2, Item = item, UnitId = 1, Quantity = 4m, ConversionRate = 1m, WarehouseId = 1 }
                }
            };
            db.DocumentHeaders.Add(doc);
            await db.SaveChangesAsync();

            var auditMock = new Mock<IAuditService>();
            var fpSvc = new FiscalPeriodService(db, auditMock.Object);
            var costing = new InventoryCostingService(db, auditMock.Object, fpSvc);

            await costing.ProcessTransferCostAsync(doc);
            // Re-run to simulate edit/re-post
            await costing.ProcessTransferCostAsync(doc);

            var srcCost = await db.ItemWarehouseCosts.IgnoreQueryFilters().FirstAsync(c => c.WarehouseId == 1 && c.ItemId == 2);
            var dstCost = await db.ItemWarehouseCosts.IgnoreQueryFilters().FirstAsync(c => c.WarehouseId == 2 && c.ItemId == 2);
            var histories = await db.ItemCostHistories.IgnoreQueryFilters().Where(h => h.DocumentHeaderId == 50).ToListAsync();

            Assert.Equal(6m, srcCost.CurrentQuantity);
            Assert.Equal(4m, dstCost.CurrentQuantity);
            Assert.Equal(2, dstCost.BranchId); // target warehouse's own BranchId
            Assert.Equal(2, histories.Count);  // exactly 1 TransferOut + 1 TransferIn
        }

        // 5. InventoryReportService reflects posted stock transfers and uses MovingAverageCost
        [Fact]
        public async Task InventoryReportService_StockBalances_IncludesTransfersAndMovingAverageCost()
        {
            using var db = CreateDbContext(Guid.NewGuid().ToString());
            await SeedBaseOrgAsync(db);

            var ttRec = new TransactionType { Id = 1, Code = "GR", NameAr = "استلام", Module = TransactionModule.Inventory, BaseNature = DocumentBaseNature.ReceiptVoucher, InventoryEffect = InventoryEffect.ReceiveStock, IsActive = true };
            var ttTr = new TransactionType { Id = 4, Code = "TR", NameAr = "تحويل", Module = TransactionModule.Transfer, BaseNature = DocumentBaseNature.Transfer, IsActive = true };
            db.TransactionTypes.AddRange(ttRec, ttTr);

            db.DocumentHeaders.AddRange(
                new DocumentHeader
                {
                    Id = 1, BranchId = 1, FiscalYearId = 1, TransactionTypeId = 1, DocumentNumber = "GR-1",
                    DocumentDate = new DateTime(2026, 4, 1), WarehouseId = 1, CurrencyId = 1, Status = DocumentStatus.Posted,
                    InventoryEffect = InventoryEffect.ReceiveStock,
                    Lines = new List<DocumentLine> { new DocumentLine { Id = 1, ItemId = 1, UnitId = 1, Quantity = 10m, ConversionRate = 1m, WarehouseId = 1 } }
                },
                new DocumentHeader
                {
                    Id = 2, BranchId = 1, FiscalYearId = 1, TransactionTypeId = 4, DocumentNumber = "TR-1",
                    DocumentDate = new DateTime(2026, 4, 2), WarehouseId = 1, PartyId = 2, CurrencyId = 1, Status = DocumentStatus.Posted,
                    Lines = new List<DocumentLine> { new DocumentLine { Id = 2, ItemId = 1, UnitId = 1, Quantity = 3m, ConversionRate = 1m, WarehouseId = 1 } }
                });
            db.ItemWarehouseCosts.AddRange(
                new ItemWarehouseCost { Id = 1, BranchId = 1, WarehouseId = 1, ItemId = 1, CurrentQuantity = 7m, MovingAverageCost = 120m },
                new ItemWarehouseCost { Id = 2, BranchId = 2, WarehouseId = 2, ItemId = 1, CurrentQuantity = 3m, MovingAverageCost = 120m });
            await db.SaveChangesAsync();

            var reportSvc = new InventoryReportService(db, CreateUserContext(hasAllBranches: true).Object);
            var report = await reportSvc.GetStockBalancesReportAsync(new InventoryReportFilterDto { ItemId = 1 });

            var wh1 = report.Items.FirstOrDefault(x => x.WarehouseName == "WH1" || x.WarehouseName == "مخزن 1");
            var wh2 = report.Items.FirstOrDefault(x => x.WarehouseName == "WH2" || x.WarehouseName == "مخزن 2");
            Assert.NotNull(wh1);
            Assert.NotNull(wh2);
            Assert.Equal(7m, wh1!.OnHandQuantity);
            Assert.Equal(3m, wh2!.OnHandQuantity);
            Assert.Equal(120m, wh1.PurchasePrice); // MovingAverageCost, not static 999m
            Assert.Equal(120m, wh2.PurchasePrice);
        }

        // 6. Sales & Purchase reports filter BaseNature, convert ExchangeRate, subtract returns, honor SalesmanId
        [Fact]
        public async Task SalesAndPurchaseReports_ConvertCurrency_ExcludeOrders_SubtractReturns_AndHonorSalesman()
        {
            using var db = CreateDbContext(Guid.NewGuid().ToString());
            await SeedBaseOrgAsync(db);

            db.Salesmen.AddRange(
                new Salesman { Id = 1, Code = "SM1", NameAr = "مندوب 1", BranchId = 1, IsActive = true },
                new Salesman { Id = 2, Code = "SM2", NameAr = "مندوب 2", BranchId = 1, IsActive = true });
            db.Customers.Add(new Customer { Id = 1, Code = "C1", NameAr = "عميل 1", BranchId = 1, SalesmanId = 1, IsActive = true });
            db.Vendors.Add(new Vendor { Id = 1, Code = "V1", NameAr = "مورد 1", BranchId = 1, IsActive = true });

            var ttSI = new TransactionType { Id = 1, Code = "SI", NameAr = "فاتورة بيع", Module = TransactionModule.Sales, BaseNature = DocumentBaseNature.Invoice, IsActive = true };
            var ttSR = new TransactionType { Id = 2, Code = "SR", NameAr = "مرتجع بيع", Module = TransactionModule.Sales, BaseNature = DocumentBaseNature.Return, IsActive = true };
            var ttSO = new TransactionType { Id = 3, Code = "SO", NameAr = "أمر بيع", Module = TransactionModule.Sales, BaseNature = DocumentBaseNature.Order, IsActive = true };
            var ttPI = new TransactionType { Id = 4, Code = "PI", NameAr = "فاتورة شراء", Module = TransactionModule.Purchase, BaseNature = DocumentBaseNature.Invoice, IsActive = true };
            var ttPR = new TransactionType { Id = 5, Code = "PR", NameAr = "مرتجع شراء", Module = TransactionModule.Purchase, BaseNature = DocumentBaseNature.Return, IsActive = true };
            var ttPO = new TransactionType { Id = 6, Code = "PO", NameAr = "أمر شراء", Module = TransactionModule.Purchase, BaseNature = DocumentBaseNature.Order, IsActive = true };
            db.TransactionTypes.AddRange(ttSI, ttSR, ttSO, ttPI, ttPR, ttPO);

            db.DocumentHeaders.AddRange(
                // Sales Invoice: $10 * 50 = 500 EGP, header SalesmanId = 2 overrides customer SalesmanId = 1
                new DocumentHeader { Id = 1, BranchId = 1, FiscalYearId = 1, TransactionTypeId = 1, DocumentNumber = "SI-1", DocumentDate = new DateTime(2026, 5, 1), PartyType = DocumentPartyType.Customer, PartyId = 1, SalesmanId = 2, CurrencyId = 2, ExchangeRate = 50m, TotalAmountBeforeTax = 10m, TotalAmountNet = 10m, Status = DocumentStatus.Posted, Lines = new List<DocumentLine> { new DocumentLine { Id = 1, ItemId = 1, UnitId = 1, Quantity = 1m, LineTotal = 10m } } },
                // Sales Return: 100 EGP
                new DocumentHeader { Id = 2, BranchId = 1, FiscalYearId = 1, TransactionTypeId = 2, DocumentNumber = "SR-1", DocumentDate = new DateTime(2026, 5, 2), PartyType = DocumentPartyType.Customer, PartyId = 1, SalesmanId = 2, CurrencyId = 1, ExchangeRate = 1m, TotalAmountBeforeTax = 100m, TotalAmountNet = 100m, Status = DocumentStatus.Posted, Lines = new List<DocumentLine> { new DocumentLine { Id = 2, ItemId = 1, UnitId = 1, Quantity = 1m, LineTotal = 100m } } },
                // Sales Order: must be excluded from ByItem
                new DocumentHeader { Id = 3, BranchId = 1, FiscalYearId = 1, TransactionTypeId = 3, DocumentNumber = "SO-1", DocumentDate = new DateTime(2026, 5, 3), PartyType = DocumentPartyType.Customer, PartyId = 1, CurrencyId = 1, ExchangeRate = 1m, TotalAmountBeforeTax = 999m, TotalAmountNet = 999m, Status = DocumentStatus.Posted, Lines = new List<DocumentLine> { new DocumentLine { Id = 3, ItemId = 1, UnitId = 1, Quantity = 5m, LineTotal = 999m } } },
                // Purchase Invoice: $20 * 50 = 1000 EGP
                new DocumentHeader { Id = 4, BranchId = 1, FiscalYearId = 1, TransactionTypeId = 4, DocumentNumber = "PI-1", DocumentDate = new DateTime(2026, 5, 1), PartyType = DocumentPartyType.Vendor, PartyId = 1, CurrencyId = 2, ExchangeRate = 50m, TotalAmountBeforeTax = 20m, TotalAmountNet = 20m, Status = DocumentStatus.Posted, Lines = new List<DocumentLine> { new DocumentLine { Id = 4, ItemId = 1, UnitId = 1, Quantity = 2m, LineTotal = 20m } } },
                // Purchase Return: 200 EGP
                new DocumentHeader { Id = 5, BranchId = 1, FiscalYearId = 1, TransactionTypeId = 5, DocumentNumber = "PR-1", DocumentDate = new DateTime(2026, 5, 2), PartyType = DocumentPartyType.Vendor, PartyId = 1, CurrencyId = 1, ExchangeRate = 1m, TotalAmountBeforeTax = 200m, TotalAmountNet = 200m, Status = DocumentStatus.Posted, Lines = new List<DocumentLine> { new DocumentLine { Id = 5, ItemId = 1, UnitId = 1, Quantity = 1m, LineTotal = 200m } } },
                // Purchase Order: must be excluded from ByItem
                new DocumentHeader { Id = 6, BranchId = 1, FiscalYearId = 1, TransactionTypeId = 6, DocumentNumber = "PO-1", DocumentDate = new DateTime(2026, 5, 3), PartyType = DocumentPartyType.Vendor, PartyId = 1, CurrencyId = 1, ExchangeRate = 1m, TotalAmountBeforeTax = 888m, TotalAmountNet = 888m, Status = DocumentStatus.Posted, Lines = new List<DocumentLine> { new DocumentLine { Id = 6, ItemId = 1, UnitId = 1, Quantity = 9m, LineTotal = 888m } } }
            );
            await db.SaveChangesAsync();

            var user = CreateUserContext(hasAllBranches: true).Object;
            var salesRpt = new SalesReportService(db, user);
            var purchRpt = new PurchaseReportService(db, user);

            var salesDetails = await salesRpt.GetSalesInvoiceDetailsReportAsync(new SalesReportFilterDto());
            Assert.Equal(400m, salesDetails.GrandTotal); // 500 - 100

            var salesByItem = await salesRpt.GetSalesByItemReportAsync(new SalesReportFilterDto());
            Assert.Equal(400m, salesByItem.TotalValueSold); // Order excluded

            var bySm2 = await salesRpt.GetSalesBySalesmanReportAsync(new SalesReportFilterDto { SalesmanId = 2 });
            Assert.Single(bySm2.Items);
            Assert.Equal(400m, bySm2.GrandNetSales);

            var purchDetails = await purchRpt.GetPurchaseInvoiceDetailsReportAsync(new PurchaseReportFilterDto());
            Assert.Equal(800m, purchDetails.GrandTotal); // 1000 - 200

            var purchByItem = await purchRpt.GetPurchaseByItemReportAsync(new PurchaseReportFilterDto());
            Assert.Equal(800m, purchByItem.TotalValuePurchased); // Order excluded
        }

        // 7. Trial Balance stays balanced when an inactive GLAccount has posted movements
        [Fact]
        public async Task AccountingReportService_TrialBalance_IncludesInactiveAccountWithMovements()
        {
            using var db = CreateDbContext(Guid.NewGuid().ToString());
            await SeedBaseOrgAsync(db);

            db.GLAccounts.AddRange(
                new GLAccount { Id = 1, Code = "1101", NameAr = "خزينة", AccountCategory = AccountCategory.Assets, AccountNature = AccountNature.Debit, Level = 1, IsActive = true },
                new GLAccount { Id = 2, Code = "4101", NameAr = "إيراد قديم", AccountCategory = AccountCategory.Revenues, AccountNature = AccountNature.Credit, Level = 1, IsActive = false });
            db.JournalEntryHeaders.Add(new JournalEntryHeader
            {
                Id = 1, BranchId = 1, FiscalYearId = 1, EntryNumber = "JV-1", EntryDate = new DateTime(2026, 6, 1),
                Status = JournalEntryStatus.Posted, TotalDebitLocal = 500m, TotalCreditLocal = 500m,
                Lines = new List<JournalEntryLine>
                {
                    new JournalEntryLine { Id = 1, AccountId = 1, CurrencyId = 1, ExchangeRate = 1m, DebitLocal = 500m, DebitForeign = 500m },
                    new JournalEntryLine { Id = 2, AccountId = 2, CurrencyId = 1, ExchangeRate = 1m, CreditLocal = 500m, CreditForeign = 500m }
                }
            });
            await db.SaveChangesAsync();

            var rptSvc = new AccountingReportService(db, CreateUserContext(hasAllBranches: true).Object);
            var tb = await rptSvc.GetTrialBalanceAsync(new ReportFilterDto { IncludeDrafts = false });

            Assert.Equal(500m, tb.TotalClosingDebitLocal);
            Assert.Equal(500m, tb.TotalClosingCreditLocal);
            Assert.Contains(tb.Items, i => i.AccountCode == "4101");
        }

        // 8. Automatic IAuditableEntity tracking + AuditService hardening
        [Fact]
        public async Task AutoAudit_And_AuditService_Cycles_NestedSecrets_CorrelationId_ChangedValues()
        {
            var userCtx = CreateUserContext(branchId: 1, companyId: 1, hasAllBranches: true, userId: "usr-a");
            using var db = CreateDbContext(Guid.NewGuid().ToString(), branchId: 1, isSuperAdmin: true, userCtx: userCtx.Object);

            var branch = new Branch { Id = 99, CompanyId = 1, Code = "BA", BranchCode = "BA", Name = "BA", NameAr = "فرع أ", IsActive = true };
            db.Branches.Add(branch);
            await db.SaveChangesAsync();

            branch.NameAr = "فرع ب";
            await db.SaveChangesAsync();

            db.Branches.Remove(branch);
            await db.SaveChangesAsync();

            var autoLogs = await db.AuditLogs.Where(a => a.ScreenCode == "AUTO_DB" && a.EntityName == "Branch").ToListAsync();
            Assert.Contains(autoLogs, l => l.Action == "Create");
            Assert.Contains(autoLogs, l => l.Action == "Update" && l.ChangedValues != null && l.ChangedValues.Contains("NameAr"));
            Assert.Contains(autoLogs, l => l.Action == "Delete");

            // Test AuditService hardening
            var httpContext = new DefaultHttpContext();
            httpContext.TraceIdentifier = "trace-xyz";
            httpContext.Request.Headers["X-Correlation-ID"] = "";
            httpContext.Request.Headers["X-Forwarded-For"] = "1.2.3.4"; // spoofed from non-loopback
            httpContext.Connection.RemoteIpAddress = IPAddress.Parse("203.0.113.5");
            var httpAcc = new Mock<IHttpContextAccessor>();
            httpAcc.Setup(x => x.HttpContext).Returns(httpContext);

            var sp = new ServiceCollection().AddSingleton(db).BuildServiceProvider();
            var auditSvc = new AuditService(sp, userCtx.Object, httpAcc.Object, NullLogger<AuditService>.Instance);

            var nodeA = new Dictionary<string, object?> { ["name"] = "a", ["nested"] = new { PasswordHash = "secret-hash", safe = 1 } };
            nodeA["self"] = nodeA; // cycle!

            await auditSvc.LogAsync(new AuditLogEntry
            {
                ScreenCode = "TEST", ScreenName = "Test", ModuleName = "System",
                EntityName = "Custom", EntityId = "1", Action = AuditAction.Update,
                OldValues = new { Amount = 10 },
                NewValues = new { Amount = 20, Meta = nodeA }
            });

            var manualLog = await db.AuditLogs.FirstAsync(a => a.ScreenCode == "TEST");
            Assert.Equal("trace-xyz", manualLog.CorrelationId);
            Assert.Equal("203.0.113.5", manualLog.IpAddress); // spoofed X-Forwarded-For ignored
            Assert.NotNull(manualLog.ChangedValues);
            Assert.Contains("Amount", manualLog.ChangedValues);
            Assert.DoesNotContain("secret-hash", manualLog.NewValues ?? string.Empty);
        }

        // 9. PrintHtmlSanitizer blocks bypasses
        [Fact]
        public void PrintHtmlSanitizer_BlocksNoSpaceEvents_Entities_Details_And_QuotedCssBrace()
        {
            Assert.False(PrintHtmlSanitizer.ValidateRawCustomHtml("<img src=\"x\"onerror=alert(1)>").IsValid);
            Assert.False(PrintHtmlSanitizer.ValidateRawCustomHtml("<a href=\"&#106;avascript:alert(1)\">x</a>").IsValid);
            Assert.False(PrintHtmlSanitizer.ValidateRawCustomHtml("<details open ontoggle=alert(1)>").IsValid);

            var sanitized = PrintHtmlSanitizer.SanitizeRenderedHtml("<img src=\"x\"onerror=alert(1)><details open ontoggle=alert(1)>hi</details>");
            Assert.DoesNotContain("onerror", sanitized, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("details", sanitized, StringComparison.OrdinalIgnoreCase);

            var scoped = PrintHtmlSanitizer.ScopeCustomCss(".a { content: \"}\"; color: red; } .b { color: blue; }");
            Assert.Contains(".erp-custom-print-root .a", scoped);
            Assert.Contains(".erp-custom-print-root .b", scoped);
        }

        // 10. JournalEntryValidationService rules
        [Fact]
        public async Task JournalEntryValidationService_RejectsOutOfRangeDate_Negative_Dual_And_MissingSubLedgerId()
        {
            using var db = CreateDbContext(Guid.NewGuid().ToString());
            await SeedBaseOrgAsync(db);
            db.GLAccounts.AddRange(
                new GLAccount { Id = 1, Code = "1101", NameAr = "خزينة", AccountCategory = AccountCategory.Assets, AccountNature = AccountNature.Debit, IsActive = true },
                new GLAccount { Id = 2, Code = "1102", NameAr = "عملاء", AccountCategory = AccountCategory.Assets, AccountNature = AccountNature.Debit, IsReconciliationAccount = true, SubLedgerType = SubLedgerType.Customer, IsActive = true });
            await db.SaveChangesAsync();

            var validator = new JournalEntryValidationService(db);

            // Out-of-range EntryDate
            var outOfRange = new JournalEntryHeader
            {
                BranchId = 1, FiscalYearId = 1, EntryDate = new DateTime(2027, 1, 1),
                Lines = new List<JournalEntryLine>
                {
                    new JournalEntryLine { AccountId = 1, CurrencyId = 1, DebitLocal = 10m },
                    new JournalEntryLine { AccountId = 1, CurrencyId = 1, CreditLocal = 10m }
                }
            };
            await Assert.ThrowsAsync<InvalidOperationException>(() => validator.ValidateAsync(outOfRange));

            // Negative amount
            var negative = new JournalEntryHeader
            {
                BranchId = 1, FiscalYearId = 1, EntryDate = new DateTime(2026, 6, 1),
                Lines = new List<JournalEntryLine>
                {
                    new JournalEntryLine { AccountId = 1, CurrencyId = 1, DebitLocal = -10m },
                    new JournalEntryLine { AccountId = 1, CurrencyId = 1, CreditLocal = -10m }
                }
            };
            await Assert.ThrowsAsync<InvalidOperationException>(() => validator.ValidateAsync(negative));

            // Dual debit + credit on same line
            var dual = new JournalEntryHeader
            {
                BranchId = 1, FiscalYearId = 1, EntryDate = new DateTime(2026, 6, 1),
                Lines = new List<JournalEntryLine>
                {
                    new JournalEntryLine { AccountId = 1, CurrencyId = 1, DebitLocal = 10m, CreditLocal = 10m },
                    new JournalEntryLine { AccountId = 1, CurrencyId = 1, DebitLocal = 0m, CreditLocal = 0m }
                }
            };
            await Assert.ThrowsAsync<InvalidOperationException>(() => validator.ValidateAsync(dual));

            // Reconciliation account missing SubLedgerId
            var missingSubId = new JournalEntryHeader
            {
                BranchId = 1, FiscalYearId = 1, EntryDate = new DateTime(2026, 6, 1),
                Lines = new List<JournalEntryLine>
                {
                    new JournalEntryLine { AccountId = 2, CurrencyId = 1, DebitLocal = 10m, SubLedgerType = SubLedgerType.Customer, SubLedgerId = null },
                    new JournalEntryLine { AccountId = 1, CurrencyId = 1, CreditLocal = 10m }
                }
            };
            await Assert.ThrowsAsync<InvalidOperationException>(() => validator.ValidateAsync(missingSubId));
        }

        // 11. ChequeService & OutgoingChequeService resolve foreign currency rate via ICurrencyRateService when lacking override permission
        [Fact]
        public async Task ChequeServices_ResolveForeignCurrencyRate_WhenNoOverridePermission()
        {
            using var db = CreateDbContext(Guid.NewGuid().ToString());
            await SeedBaseOrgAsync(db);
            db.GLAccounts.AddRange(
                new GLAccount { Id = 1, Code = "110201", NameAr = "العملاء", AccountCategory = AccountCategory.Assets, AccountNature = AccountNature.Debit, IsReconciliationAccount = true, SubLedgerType = SubLedgerType.Customer, IsActive = true },
                new GLAccount { Id = 2, Code = "11010301", NameAr = "حافظة شيكات", AccountCategory = AccountCategory.Assets, AccountNature = AccountNature.Debit, IsActive = true },
                new GLAccount { Id = 3, Code = "210101", NameAr = "الموردون", AccountCategory = AccountCategory.Liabilities, AccountNature = AccountNature.Credit, IsReconciliationAccount = true, SubLedgerType = SubLedgerType.Vendor, IsActive = true },
                new GLAccount { Id = 4, Code = "210103", NameAr = "أوراق الدفع", AccountCategory = AccountCategory.Liabilities, AccountNature = AccountNature.Credit, IsActive = true },
                new GLAccount { Id = 5, Code = "11010201", NameAr = "البنك", AccountCategory = AccountCategory.Assets, AccountNature = AccountNature.Debit, SubLedgerType = SubLedgerType.Bank, IsActive = true });
            db.CustomerCategories.Add(new CustomerCategory { Id = 1, BranchId = 1, Code = "CC1", NameAr = "عام", NameEn = "Gen", ControlAccountId = 1, IsActive = true });
            db.VendorCategories.Add(new VendorCategory { Id = 1, BranchId = 1, Code = "VC1", NameAr = "عام", NameEn = "Gen", ControlAccountId = 3, IsActive = true });
            db.Customers.Add(new Customer { Id = 1, Code = "C1", NameAr = "عميل", BranchId = 1, CustomerCategoryId = 1, FinancialAccountId = 1, CurrencyId = 2, IsActive = true });
            db.Vendors.Add(new Vendor { Id = 1, Code = "V1", NameAr = "مورد", BranchId = 1, VendorCategoryId = 1, FinancialAccountId = 3, CurrencyId = 2, IsActive = true });
            db.CurrencyDailyRates.Add(new CurrencyDailyRate { Id = 1, CurrencyId = 2, RateDate = new DateTime(2026, 7, 1), ExchangeRate = 52.5m });
            await db.SaveChangesAsync();

            var user = CreateUserContext(branchId: 1, canOverrideRate: false).Object;
            var audit = new Mock<IAuditService>().Object;
            var codeSeq = new CodeSequenceService(db);
            var fp = new FiscalPeriodService(db, audit);
            var val = new JournalEntryValidationService(db);
            var rateSvc = new CurrencyRateService(db, audit, user);

            var chequeSvc = new ChequeService(db, user, audit, codeSeq, fp, val, rateSvc);
            var recRes = await chequeSvc.ReceiveIncomingChequesAsync(new CreateIncomingChequeReceiptDto
            {
                CustomerId = 1,
                CurrencyId = 2,
                ExchangeRate = 1m, // tampered client rate — must be replaced by 52.5m
                ReceiptDate = new DateTime(2026, 7, 1),
                Cheques = new List<CreateIncomingChequeLineDto>
                {
                    new CreateIncomingChequeLineDto { ChequeNumber = "CHQ-1", BankName = "Bank", DueDate = new DateTime(2026, 8, 1), AmountForeign = 100m }
                }
            });
            Assert.True(recRes.Success, recRes.Message);
            var savedChq = await db.Cheques.FirstAsync();
            Assert.Equal(5250m, savedChq.OriginalAmountLocal);

            var outSvc = new OutgoingChequeService(db, user, audit, codeSeq, fp, val, rateSvc);
            var payRes = await outSvc.IssueChequesAsync(new CreateOutgoingChequeIssueDto
            {
                VendorId = 1,
                CurrencyId = 2,
                ExchangeRate = 1m, // tampered client rate — must be replaced by 52.5m
                IssueDate = new DateTime(2026, 7, 1),
                Cheques = new List<CreateOutgoingChequeLineDto>
                {
                    new CreateOutgoingChequeLineDto { ChequeNumber = "OCHQ-1", BankAccountId = 5, DueDate = new DateTime(2026, 8, 1), AmountForeign = 100m }
                }
            });
            Assert.True(payRes.Success, payRes.Message);
            var savedOut = await db.OutgoingCheques.FirstAsync();
            Assert.Equal(5250m, savedOut.AmountLocal);
        }
    }
}
