using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using ERP.Application.DTOs;
using ERP.Application.DTOs.Lookups;
using ERP.Application.Interfaces;
using ERP.Domain.Entities;
using ERP.Infrastructure.Data;
using ERP.Infrastructure.Services;
using ERP.Web.Authorization;
using ERP.Web.Controllers;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Moq;
using Xunit;

namespace ERP.Tests.Unit
{
    public class Phase1SecurityAndBranchIsolationTests
    {
        private static ErpDbContext CreateDbContext(int branchId, bool isSuperAdmin, string dbName)
        {
            var userMock = new Mock<ICurrentUserService>();
            userMock.Setup(u => u.BranchId).Returns(branchId);
            userMock.Setup(u => u.IsSuperAdmin).Returns(isSuperAdmin);
            userMock.Setup(u => u.IsAuthenticated).Returns(true);

            var options = new DbContextOptionsBuilder<ErpDbContext>()
                .UseInMemoryDatabase(databaseName: dbName)
                .Options;

            return new ErpDbContext(options, userMock.Object);
        }

        private static Mock<ICurrentUserContext> CreateUserContext(int activeBranchId, bool hasAllBranches, params int[] allowedBranches)
        {
            var mock = new Mock<ICurrentUserContext>();
            mock.Setup(u => u.IsAuthenticated).Returns(true);
            mock.Setup(u => u.UserId).Returns("user-1");
            mock.Setup(u => u.BranchId).Returns(activeBranchId);
            mock.Setup(u => u.CompanyId).Returns(1);
            mock.Setup(u => u.FiscalYearId).Returns(1);
            mock.Setup(u => u.HasAllBranches).Returns(hasAllBranches);
            mock.Setup(u => u.CanAccessBranch(It.IsAny<int>()))
                .Returns((int b) => hasAllBranches || b == activeBranchId || allowedBranches.Contains(b));
            return mock;
        }

        [Fact]
        public async Task LookupController_CustomersAndVendors_BranchATamperingBranchB_ReturnsForbid()
        {
            var dbName = Guid.NewGuid().ToString();
            using var seedDb = CreateDbContext(0, true, dbName);
            seedDb.Customers.AddRange(
                new Customer { Id = 1, BranchId = 1, Code = "C1", NameAr = "عميل A", NameEn = "Cust A", IsActive = true },
                new Customer { Id = 2, BranchId = 2, Code = "C2", NameAr = "عميل B", NameEn = "Cust B", IsActive = true }
            );
            seedDb.Vendors.AddRange(
                new Vendor { Id = 1, BranchId = 1, Code = "V1", NameAr = "مورد A", NameEn = "Vend A", IsActive = true },
                new Vendor { Id = 2, BranchId = 2, Code = "V2", NameAr = "مورد B", NameEn = "Vend B", IsActive = true }
            );
            seedDb.SaveChanges();

            using var branchADb = CreateDbContext(1, false, dbName);
            var userCtx = CreateUserContext(1, false);
            var controller = new LookupController(branchADb, userCtx.Object);

            var custTamper = await controller.Customers(null, branchId: 2);
            Assert.IsType<ForbidResult>(custTamper);

            var vendTamper = await controller.Vendors(null, branchId: 2);
            Assert.IsType<ForbidResult>(vendTamper);

            var custValid = await controller.Customers(null, branchId: 1);
            Assert.IsType<OkObjectResult>(custValid);
        }

        [Fact]
        public async Task LookupService_SearchAsync_BranchATamperingFilterBranchId_ReturnsEmpty()
        {
            var dbName = Guid.NewGuid().ToString();
            using var seedDb = CreateDbContext(0, true, dbName);
            seedDb.Customers.AddRange(
                new Customer { Id = 1, BranchId = 1, Code = "C1", NameAr = "عميل A", NameEn = "Cust A", IsActive = true },
                new Customer { Id = 2, BranchId = 2, Code = "C2", NameAr = "عميل B", NameEn = "Cust B", IsActive = true }
            );
            seedDb.SaveChanges();

            using var branchADb = CreateDbContext(1, false, dbName);
            var userCtx = CreateUserContext(1, false);
            var svc = new LookupService(branchADb, null, userCtx.Object);

            var res = await svc.SearchAsync(new LookupSearchRequest
            {
                EntityType = "customer",
                BranchId = 1,
                Filters = new Dictionary<string, string> { ["branchId"] = "2" }
            });

            Assert.Empty(res.Items);
            Assert.Equal(0, res.TotalCount);
        }

        [Fact]
        public async Task LookupsController_Search_MultiBranchUser_AllowsAuthorizedAndRejectsUnauthorized()
        {
            var userCtx = CreateUserContext(1, false, 1, 2);
            var lookupSvc = new Mock<ILookupService>();
            lookupSvc.Setup(s => s.SearchAsync(It.IsAny<LookupSearchRequest>(), default))
                .ReturnsAsync(new LookupPagedResult<LookupResultDto> { Page = 1, PageSize = 20 });

            var controller = new LookupsController(lookupSvc.Object, userCtx.Object)
            {
                ControllerContext = new ControllerContext { HttpContext = new Microsoft.AspNetCore.Http.DefaultHttpContext() }
            };

            var unauthorizedRes = await controller.Search("customer", branchId: 3);
            Assert.IsType<ForbidResult>(unauthorizedRes);

            var authorizedRes = await controller.Search("customer", branchId: 2);
            Assert.IsType<JsonResult>(authorizedRes);
        }

        [Fact]
        public async Task AccountsAndReportsControllers_BranchATamperingBranchB_ReturnsForbid()
        {
            var dbName = Guid.NewGuid().ToString();
            using var db = CreateDbContext(1, false, dbName);
            var userCtx = CreateUserContext(1, false);

            var accountsCtrl = new AccountsController(
                db,
                userCtx.Object,
                Mock.Of<IAuditService>(),
                Mock.Of<IAccountImportService>());
            Assert.IsType<ForbidResult>(await accountsCtrl.SearchAccounts("1", branchId: 2));

            var salesRepCtrl = new SalesReportsController(Mock.Of<ISalesReportService>(), db, userCtx.Object);
            Assert.IsType<ForbidResult>(await salesRepCtrl.GetWarehousesByBranch(2));

            var purchRepCtrl = new PurchaseReportsController(Mock.Of<IPurchaseReportService>(), db, userCtx.Object);
            Assert.IsType<ForbidResult>(await purchRepCtrl.GetWarehousesByBranch(2));

            var invRepCtrl = new InventoryReportsController(Mock.Of<IInventoryReportService>(), db, userCtx.Object);
            Assert.IsType<ForbidResult>(await invRepCtrl.GetWarehousesByBranch(2));
        }

        [Fact]
        public async Task DocumentsController_CreateAndValidateSerials_TamperedBranchIdInJson_ReturnsForbid()
        {
            var dbName = Guid.NewGuid().ToString();
            using var db = CreateDbContext(1, false, dbName);
            var userCtx = CreateUserContext(1, false);

            var ctrl = new DocumentsController(
                Mock.Of<IUniversalDocumentService>(),
                Mock.Of<ITransactionTypeService>(),
                Mock.Of<ISerialNumberService>(),
                Mock.Of<IDocumentConversionService>(),
                Mock.Of<IDocumentAdjustmentService>(),
                userCtx.Object,
                Mock.Of<IFiscalPeriodService>(),
                Mock.Of<IInventoryAvailabilityService>(),
                db);

            var createRes = await ctrl.Create(new DocumentHeaderDto { BranchId = 2 });
            Assert.IsType<ForbidResult>(createRes);

            var serialRes = await ctrl.ValidateSerialsBatchApi(new SerialBatchValidationRequestDto { BranchId = 2 });
            Assert.IsType<ForbidResult>(serialRes);
        }

        [Fact]
        public void AuditedPostEndpoints_HaveValidateAntiForgeryTokenAttribute()
        {
            var postActions = new (Type Controller, string Action)[]
            {
                (typeof(AccountsController), nameof(AccountsController.LoadTableData)),
                (typeof(CashBankVouchersController), nameof(CashBankVouchersController.LoadTableData)),
                (typeof(ChequesController), nameof(ChequesController.LoadTableData)),
                (typeof(ChequesController), nameof(ChequesController.LoadCollectibleCheques)),
                (typeof(JournalEntriesController), nameof(JournalEntriesController.LoadTableData)),
                (typeof(OutgoingChequesController), nameof(OutgoingChequesController.LoadTableData)),
                (typeof(AssetDepreciationController), nameof(AssetDepreciationController.Preview)),
                (typeof(LookupsController), nameof(LookupsController.ResolveBatch)),
                (typeof(DocumentsController), nameof(DocumentsController.ValidateSerialsBatchApi)),
                (typeof(DocumentsController), nameof(DocumentsController.ValidateSerialForIssueApi)),
                (typeof(SerialNumbersController), nameof(SerialNumbersController.Search)),
                (typeof(SerialNumbersController), nameof(SerialNumbersController.ValidateBatchForReceive)),
            };

            foreach (var (ctrl, action) in postActions)
            {
                var method = ctrl.GetMethod(action);
                Assert.NotNull(method);
                var hasToken = method!.GetCustomAttributes(typeof(ValidateAntiForgeryTokenAttribute), true).Any();
                Assert.True(hasToken, $"{ctrl.Name}.{action} is missing [ValidateAntiForgeryToken]");
            }
        }
    }
}
