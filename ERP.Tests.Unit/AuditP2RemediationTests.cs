using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using ERP.Application.DTOs;
using ERP.Application.DTOs.Reports;
using ERP.Application.Interfaces;
using ERP.Domain.Entities;
using ERP.Domain.Enums;
using ERP.Infrastructure.Data;
using ERP.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Moq;
using Xunit;
using UnitEntity = ERP.Domain.Entities.Unit;

namespace ERP.Tests.Unit
{
    public class AuditP2RemediationTests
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

            var ctx = new ErpDbContext(options, userMock.Object);
            ctx.SuppressAutoAudit = true;
            return ctx;
        }

        private static Mock<ICurrentUserContext> CreateUserContext(int branchId = 1, bool hasAllBranches = true)
        {
            var mock = new Mock<ICurrentUserContext>();
            mock.Setup(u => u.IsAuthenticated).Returns(true);
            mock.Setup(u => u.UserId).Returns("usr-p2");
            mock.Setup(u => u.Username).Returns("p2_tester");
            mock.Setup(u => u.BranchId).Returns(branchId);
            mock.Setup(u => u.CompanyId).Returns(1);
            mock.Setup(u => u.FiscalYearId).Returns(1);
            mock.Setup(u => u.HasAllBranches).Returns(hasAllBranches);
            mock.Setup(u => u.CanAccessBranch(It.IsAny<int>())).Returns<int>(b => hasAllBranches || b == branchId);
            mock.Setup(u => u.CanAccessCompany(It.IsAny<int>())).Returns(true);
            return mock;
        }

        private static async Task SeedBaseAsync(ErpDbContext db)
        {
            db.Companies.Add(new Company { Id = 1, Code = "C1", Name = "Co1", NameAr = "شركة 1", NameEn = "Co1", IsActive = true });
            db.Branches.AddRange(
                new Branch { Id = 1, CompanyId = 1, Code = "B1", BranchCode = "B1", Name = "Br1", NameAr = "فرع 1", NameEn = "Br1", IsActive = true },
                new Branch { Id = 2, CompanyId = 1, Code = "B2", BranchCode = "B2", Name = "Br2", NameAr = "فرع 2", NameEn = "Br2", IsActive = true });
            db.Warehouses.AddRange(
                new Warehouse { Id = 1, BranchId = 1, Code = "W1", NameAr = "مخزن 1", NameEn = "WH1", IsActive = true },
                new Warehouse { Id = 2, BranchId = 2, Code = "W2", NameAr = "مخزن 2", NameEn = "WH2", IsActive = true });
            db.Currencies.Add(new Currency { Id = 1, Code = "EGP", NameAr = "جنيه", NameEn = "EGP", ExchangeRate = 1m, IsBaseCurrency = true, IsActive = true });
            db.FiscalYears.Add(new FiscalYear
            {
                Id = 1, Year = "2026", Name = "2026", NameAr = "2026",
                StartDate = new DateTime(2026, 1, 1), EndDate = new DateTime(2026, 12, 31),
                IsActive = true, IsClosed = false
            });
            db.ItemGroups.Add(new ItemGroup { Id = 1, Code = "IG1", NameAr = "مجموعة", NameEn = "Group", IsActive = true });
            db.Units.Add(new UnitEntity { Id = 1, Code = "PCS", NameAr = "قطعة", NameEn = "Piece", IsActive = true });
            db.Items.AddRange(
                new Item { Id = 1, Code = "IT-1", NameAr = "صنف عادي", NameEn = "Regular", ItemGroupId = 1, TrackingType = ItemTrackingType.None, IsActive = true },
                new Item { Id = 2, Code = "IT-2", NameAr = "صنف سيريال", NameEn = "Serial", ItemGroupId = 1, TrackingType = ItemTrackingType.SerialNumber, IsActive = true },
                new Item { Id = 3, Code = "IT-3", NameAr = "خدمة", NameEn = "Service", ItemGroupId = 1, IsService = true, IsActive = true });
            await db.SaveChangesAsync();
        }

        // 1. GetNextFormattedNumberAsync respects prefix, padding, seedFloor, and existsCheck
        [Fact]
        public async Task CodeSequenceService_GetNextFormattedNumber_RespectsSeedFloorAndExistsCheck()
        {
            using var db = CreateDbContext(Guid.NewGuid().ToString());
            await SeedBaseAsync(db);

            var seqSvc = new CodeSequenceService(db);
            var existing = new HashSet<string> { "SI-1-2026-00011" };

            var first = await seqSvc.GetNextFormattedNumberAsync(
                sequenceKey: "DOC_1_1",
                branchId: 1,
                prefix: "SI-1-2026-",
                paddingLength: 5,
                seedFloor: 10,
                existsCheck: code => Task.FromResult(existing.Contains(code)));

            var second = await seqSvc.GetNextFormattedNumberAsync(
                sequenceKey: "DOC_1_1",
                branchId: 1,
                prefix: "SI-1-2026-",
                paddingLength: 5);

            Assert.Equal("SI-1-2026-00012", first); // skipped existing 00011
            Assert.Equal("SI-1-2026-00013", second);
        }

        // 2. GetBulkAvailabilityAsync matches GetAvailabilityAsync for regular, serial, and service items
        [Fact]
        public async Task InventoryAvailabilityService_GetBulkAvailability_MatchesIndividualCalculations()
        {
            using var db = CreateDbContext(Guid.NewGuid().ToString());
            await SeedBaseAsync(db);

            db.TransactionTypes.AddRange(
                new TransactionType { Id = 1, Code = "GR", NameAr = "استلام", Module = TransactionModule.Inventory, BaseNature = DocumentBaseNature.ReceiptVoucher, InventoryEffect = InventoryEffect.ReceiveStock, IsActive = true },
                new TransactionType { Id = 2, Code = "SI", NameAr = "بيع", Module = TransactionModule.Sales, BaseNature = DocumentBaseNature.Invoice, InventoryEffect = InventoryEffect.IssueStock, IsActive = true },
                new TransactionType { Id = 3, Code = "SO", NameAr = "أمر بيع", Module = TransactionModule.Sales, BaseNature = DocumentBaseNature.Order, InventoryEffect = InventoryEffect.ReserveStock, IsActive = true });

            db.DocumentHeaders.AddRange(
                new DocumentHeader { Id = 1, BranchId = 1, FiscalYearId = 1, TransactionTypeId = 1, DocumentNumber = "GR-1", DocumentDate = new DateTime(2026, 1, 10), WarehouseId = 1, CurrencyId = 1, Status = DocumentStatus.Posted, InventoryEffect = InventoryEffect.ReceiveStock, Lines = new List<DocumentLine> { new DocumentLine { Id = 1, ItemId = 1, UnitId = 1, Quantity = 20m, ConversionRate = 1m, WarehouseId = 1 } } },
                new DocumentHeader { Id = 2, BranchId = 1, FiscalYearId = 1, TransactionTypeId = 2, DocumentNumber = "SI-1", DocumentDate = new DateTime(2026, 1, 11), WarehouseId = 1, CurrencyId = 1, Status = DocumentStatus.Posted, InventoryEffect = InventoryEffect.IssueStock, Lines = new List<DocumentLine> { new DocumentLine { Id = 2, ItemId = 1, UnitId = 1, Quantity = 5m, ConversionRate = 1m, WarehouseId = 1 } } },
                new DocumentHeader { Id = 3, BranchId = 1, FiscalYearId = 1, TransactionTypeId = 3, DocumentNumber = "SO-1", DocumentDate = new DateTime(2026, 1, 12), WarehouseId = 1, CurrencyId = 1, Status = DocumentStatus.Posted, InventoryEffect = InventoryEffect.ReserveStock, ConversionStatus = DocumentConversionStatus.Unconverted, Lines = new List<DocumentLine> { new DocumentLine { Id = 3, ItemId = 1, UnitId = 1, Quantity = 4m, ConvertedQuantity = 1m, ConversionRate = 1m, WarehouseId = 1 } } });

            db.ItemSerialNumbers.AddRange(
                new ItemSerialNumber { Id = 1, ItemId = 2, SerialNumber = "SN-A", BranchId = 1, WarehouseId = 1, Status = ItemSerialStatus.Available },
                new ItemSerialNumber { Id = 2, ItemId = 2, SerialNumber = "SN-B", BranchId = 1, WarehouseId = 1, Status = ItemSerialStatus.Available },
                new ItemSerialNumber { Id = 3, ItemId = 2, SerialNumber = "SN-C", BranchId = 1, WarehouseId = 1, Status = ItemSerialStatus.Sold });
            await db.SaveChangesAsync();

            var svc = new InventoryAvailabilityService(db);
            var bulk = await svc.GetBulkAvailabilityAsync(new[] { 1, 2, 3 }, branchId: 1, warehouseId: 1);

            Assert.Equal(15m, bulk[1].OnHandBaseQuantity);    // 20 - 5
            Assert.Equal(3m, bulk[1].ReservedBaseQuantity);   // 4 - 1
            Assert.Equal(12m, bulk[1].AvailableBaseQuantity); // 15 - 3
            Assert.Equal(2m, bulk[2].OnHandBaseQuantity);     // 2 Available serials
            Assert.True(bulk[3].IsService);
            Assert.True(bulk[3].IsAvailable);
        }

        // 3. InventoryReportService SQL GROUP BY path handles receipts, issues, transfers, and reservations
        [Fact]
        public async Task InventoryReportService_GroupByPath_ReturnsExactBalances()
        {
            using var db = CreateDbContext(Guid.NewGuid().ToString());
            await SeedBaseAsync(db);

            db.TransactionTypes.AddRange(
                new TransactionType { Id = 1, Code = "GR", NameAr = "استلام", Module = TransactionModule.Inventory, BaseNature = DocumentBaseNature.ReceiptVoucher, InventoryEffect = InventoryEffect.ReceiveStock, IsActive = true },
                new TransactionType { Id = 2, Code = "SI", NameAr = "بيع", Module = TransactionModule.Sales, BaseNature = DocumentBaseNature.Invoice, InventoryEffect = InventoryEffect.IssueStock, IsActive = true },
                new TransactionType { Id = 3, Code = "SO", NameAr = "أمر بيع", Module = TransactionModule.Sales, BaseNature = DocumentBaseNature.Order, InventoryEffect = InventoryEffect.ReserveStock, IsActive = true },
                new TransactionType { Id = 4, Code = "TR", NameAr = "تحويل", Module = TransactionModule.Transfer, BaseNature = DocumentBaseNature.Transfer, InventoryEffect = InventoryEffect.IssueStock, IsActive = true });

            db.DocumentHeaders.AddRange(
                new DocumentHeader { Id = 1, BranchId = 1, FiscalYearId = 1, TransactionTypeId = 1, DocumentNumber = "GR-1", DocumentDate = new DateTime(2026, 2, 1), WarehouseId = 1, CurrencyId = 1, Status = DocumentStatus.Posted, InventoryEffect = InventoryEffect.ReceiveStock, Lines = new List<DocumentLine> { new DocumentLine { Id = 1, ItemId = 1, UnitId = 1, Quantity = 30m, ConversionRate = 1m, WarehouseId = 1 } } },
                new DocumentHeader { Id = 2, BranchId = 1, FiscalYearId = 1, TransactionTypeId = 2, DocumentNumber = "SI-1", DocumentDate = new DateTime(2026, 2, 2), WarehouseId = 1, CurrencyId = 1, Status = DocumentStatus.Posted, InventoryEffect = InventoryEffect.IssueStock, Lines = new List<DocumentLine> { new DocumentLine { Id = 2, ItemId = 1, UnitId = 1, Quantity = 5m, ConversionRate = 1m, WarehouseId = 1 } } },
                new DocumentHeader { Id = 3, BranchId = 1, FiscalYearId = 1, TransactionTypeId = 4, DocumentNumber = "TR-1", DocumentDate = new DateTime(2026, 2, 3), WarehouseId = 1, PartyId = 2, CurrencyId = 1, Status = DocumentStatus.Posted, Lines = new List<DocumentLine> { new DocumentLine { Id = 3, ItemId = 1, UnitId = 1, Quantity = 8m, ConversionRate = 1m, WarehouseId = 1 } } },
                new DocumentHeader { Id = 4, BranchId = 1, FiscalYearId = 1, TransactionTypeId = 3, DocumentNumber = "SO-1", DocumentDate = new DateTime(2026, 2, 4), WarehouseId = 1, CurrencyId = 1, Status = DocumentStatus.Posted, InventoryEffect = InventoryEffect.ReserveStock, ConversionStatus = DocumentConversionStatus.Unconverted, Lines = new List<DocumentLine> { new DocumentLine { Id = 4, ItemId = 1, UnitId = 1, Quantity = 2m, ConversionRate = 1m, WarehouseId = 1 } } });
            await db.SaveChangesAsync();

            var rptSvc = new InventoryReportService(db, CreateUserContext(hasAllBranches: true).Object);
            var report = await rptSvc.GetStockBalancesReportAsync(new InventoryReportFilterDto { ItemId = 1 });

            var wh1 = report.Items.FirstOrDefault(x => x.WarehouseName == "WH1" || x.WarehouseName == "مخزن 1");
            var wh2 = report.Items.FirstOrDefault(x => x.WarehouseName == "WH2" || x.WarehouseName == "مخزن 2");
            Assert.NotNull(wh1);
            Assert.NotNull(wh2);
            Assert.Equal(17m, wh1!.OnHandQuantity); // 30 - 5 - 8
            Assert.Equal(2m, wh1.ReservedQuantity);
            Assert.Equal(8m, wh2!.OnHandQuantity);   // transferred in
        }

        // 4. UniversalDocumentService.UpdateDocumentAsync rejects stale RowVersion
        [Fact]
        public async Task UniversalDocumentService_UpdateDocument_RejectsStaleRowVersion()
        {
            using var db = CreateDbContext(Guid.NewGuid().ToString());
            await SeedBaseAsync(db);

            db.TransactionTypes.Add(new TransactionType { Id = 1, Code = "SI", NameAr = "بيع", Module = TransactionModule.Sales, BaseNature = DocumentBaseNature.Invoice, InventoryEffect = InventoryEffect.IssueStock, IsActive = true });
            db.DocumentHeaders.Add(new DocumentHeader
            {
                Id = 10, BranchId = 1, FiscalYearId = 1, TransactionTypeId = 1,
                DocumentNumber = "SI-10", DocumentDate = new DateTime(2026, 3, 1),
                CurrencyId = 1, Status = DocumentStatus.Posted,
                RowVersion = new byte[] { 0, 0, 0, 0, 0, 0, 0, 2 }
            });
            await db.SaveChangesAsync();

            var ttMock = new Mock<ITransactionTypeService>();
            ttMock.Setup(x => x.HasPermissionAsync(It.IsAny<string>(), It.IsAny<int>(), It.IsAny<string>())).ReturnsAsync(true);
            var auditMock = new Mock<IAuditService>();
            var svc = new UniversalDocumentService(
                db, ttMock.Object, new SerialNumberService(db), new CodeSequenceService(db),
                CreateUserContext().Object, auditMock.Object, new FiscalPeriodService(db, auditMock.Object));

            var res = await svc.UpdateDocumentAsync(new DocumentHeaderDto
            {
                Id = 10,
                TransactionTypeId = 1,
                BranchId = 1,
                DocumentDate = new DateTime(2026, 3, 1),
                RowVersion = new byte[] { 0, 0, 0, 0, 0, 0, 0, 1 } // stale
            }, "usr-p2");

            Assert.False(res.Success);
            Assert.Contains("مستخدم آخر", res.Message);
        }

        // 5. ErpDbContext model contains new P2 composite indexes and drops redundant AuditLog indexes
        [Fact]
        public void ErpDbContext_Model_HasP2Indexes_AndDropsRedundantAuditLogIndexes()
        {
            using var db = CreateDbContext(Guid.NewGuid().ToString());
            var model = db.Model;

            var docHeaderIdx = model.FindEntityType(typeof(DocumentHeader))!.GetIndexes().Select(i => i.GetDatabaseName()).ToHashSet();
            Assert.Contains("IX_DocumentHeaders_Branch_Date_Id", docHeaderIdx);
            Assert.Contains("IX_DocumentHeaders_Branch_DocNumber", docHeaderIdx);
            Assert.Contains("IX_DocumentHeaders_Branch_Status_Conv", docHeaderIdx);

            var docLineIdx = model.FindEntityType(typeof(DocumentLine))!.GetIndexes().Select(i => i.GetDatabaseName()).ToHashSet();
            Assert.Contains("IX_DocumentLines_Item_Warehouse", docLineIdx);
            Assert.Contains("IX_DocumentLines_Item_DocHeader", docLineIdx);

            var serialIdx = model.FindEntityType(typeof(ItemSerialNumber))!.GetIndexes().Select(i => i.GetDatabaseName()).ToHashSet();
            Assert.Contains("IX_ItemSerialNumbers_SourceDocId", serialIdx);
            Assert.Contains("IX_ItemSerialNumbers_OutDocId", serialIdx);

            var convIdx = model.FindEntityType(typeof(DocumentConversionLink))!.GetIndexes().Select(i => i.GetDatabaseName()).ToHashSet();
            Assert.Contains("IX_DocumentConversionLinks_TargetDocumentId", convIdx);

            var lineLinkIdx = model.FindEntityType(typeof(DocumentLineLink))!.GetIndexes().Select(i => i.GetDatabaseName()).ToHashSet();
            Assert.Contains("IX_DocumentLineLinks_TargetDocumentLineId", lineLinkIdx);

            var auditIdx = model.FindEntityType(typeof(AuditLog))!.GetIndexes().Select(i => i.GetDatabaseName()).ToHashSet();
            Assert.DoesNotContain("IX_AuditLogs_UserId", auditIdx);
            Assert.DoesNotContain("IX_AuditLogs_Action", auditIdx);
        }
    }
}
