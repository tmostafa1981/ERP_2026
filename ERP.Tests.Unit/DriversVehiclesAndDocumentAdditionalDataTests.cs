using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using ERP.Application.DTOs;
using ERP.Application.DTOs.Lookups;
using ERP.Application.Interfaces;
using ERP.Domain.Entities;
using ERP.Domain.Enums;
using ERP.Infrastructure.Data;
using ERP.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Moq;
using Xunit;
using UnitEntity = ERP.Domain.Entities.Unit;

namespace ERP.Tests.Unit
{
    public class DriversVehiclesAndDocumentAdditionalDataTests
    {
        private ErpDbContext CreateDbContext(string dbName, int branchId = 1, bool isSuperAdmin = false)
        {
            var userMock = new Mock<ICurrentUserService>();
            userMock.Setup(u => u.BranchId).Returns(branchId);
            userMock.Setup(u => u.IsSuperAdmin).Returns(isSuperAdmin);
            userMock.Setup(u => u.IsAuthenticated).Returns(true);

            var options = new DbContextOptionsBuilder<ErpDbContext>()
                .UseInMemoryDatabase(databaseName: dbName)
                .ConfigureWarnings(w => w.Ignore(Microsoft.EntityFrameworkCore.Diagnostics.InMemoryEventId.TransactionIgnoredWarning))
                .Options;

            return new ErpDbContext(options, userMock.Object);
        }

        private (UniversalDocumentService docService, LookupService lookupService, TransactionTypeService ttService, Mock<IAuditService> auditMock)
            CreateServices(ErpDbContext context, string userId = "test-user-1", int branchId = 1)
        {
            var auditMock = new Mock<IAuditService>();
            var codeSeqMock = new Mock<ICodeSequenceService>();

            var currentUserMock = new Mock<ICurrentUserContext>();
            currentUserMock.Setup(c => c.IsAuthenticated).Returns(true);
            currentUserMock.Setup(c => c.UserId).Returns(userId);
            currentUserMock.Setup(c => c.BranchId).Returns(branchId);
            currentUserMock.Setup(c => c.HasAllBranches).Returns(false);
            currentUserMock.Setup(c => c.CanAccessBranch(It.IsAny<int>())).Returns<int>(b => b == branchId);

            var userServiceMock = new Mock<ICurrentUserService>();
            userServiceMock.Setup(u => u.BranchId).Returns(branchId);
            userServiceMock.Setup(u => u.IsSuperAdmin).Returns(false);

            var cache = new MemoryCache(new MemoryCacheOptions());
            var serialService = new SerialNumberService(context);
            var ttService = new TransactionTypeService(context, cache, currentUserMock.Object, auditMock.Object);
            var fiscalPeriodService = new FiscalPeriodService(context, auditMock.Object);
            var docService = new UniversalDocumentService(context, ttService, serialService, codeSeqMock.Object, currentUserMock.Object, auditMock.Object, fiscalPeriodService);
            var lookupService = new LookupService(context, userServiceMock.Object, currentUserMock.Object);

            return (docService, lookupService, ttService, auditMock);
        }

        private async Task SeedFullScenarioAsync(string dbName)
        {
            using var context = CreateDbContext(dbName, branchId: 0, isSuperAdmin: true);
            context.Branches.AddRange(
                new Branch { Id = 1, Code = "B01", NameAr = "الفرع الرئيسي", NameEn = "Main Branch", IsActive = true },
                new Branch { Id = 2, Code = "B02", NameAr = "فرع الإسكندرية", NameEn = "Alex Branch", IsActive = true }
            );
            context.FiscalYears.Add(new FiscalYear
            {
                Id = 1,
                Year = "2026",
                Name = "2026",
                StartDate = new DateTime(2026, 1, 1),
                EndDate = new DateTime(2026, 12, 31),
                IsActive = true
            });
            context.Currencies.Add(new Currency { Id = 1, Code = "EGP", NameAr = "جنيه مصري", NameEn = "EGP", IsBaseCurrency = true, ExchangeRate = 1m, IsActive = true });
            context.Units.Add(new UnitEntity { Id = 1, Code = "PCS", NameAr = "قطعة", NameEn = "Piece", IsActive = true });
            context.Warehouses.Add(new Warehouse { Id = 1, Code = "WH01", NameAr = "المخزن الرئيسي", NameEn = "Main WH", BranchId = 1, IsActive = true });

            // Chart of Accounts: Commission Creditors subtree + non-commission accounts
            context.GLAccounts.AddRange(
                new GLAccount { Id = 10, Code = "21", NameAr = "الخصوم المتداولة", NameEn = "Current Liabilities", IsGroup = true, Level = 2, AccountCategory = AccountCategory.Liabilities, AccountNature = AccountNature.Credit, IsActive = true },
                new GLAccount { Id = 35, Code = "2103", NameAr = "دائنون متنوعون وارصدة دائنة اخرى وارصدة عمولات", NameEn = "Misc Creditors", ParentId = 10, IsGroup = true, Level = 3, AccountCategory = AccountCategory.Liabilities, AccountNature = AccountNature.Credit, IsActive = true },
                new GLAccount { Id = 93, Code = "210301", NameAr = "دائنون متنوعون", NameEn = "Diverse creditors", ParentId = 35, IsGroup = true, Level = 4, AccountCategory = AccountCategory.Liabilities, AccountNature = AccountNature.Credit, IsActive = true },
                new GLAccount { Id = 794, Code = "21030101001", NameAr = "دائنون متنوعون - حساب خارج العمولات", NameEn = "Other Creditor", ParentId = 93, IsGroup = false, Level = 6, AccountCategory = AccountCategory.Liabilities, AccountNature = AccountNature.Credit, IsActive = true },
                new GLAccount { Id = 94, Code = "210302", NameAr = "دائنون عمولات", NameEn = "Creditors commissions", ParentId = 35, IsGroup = true, Level = 4, AccountCategory = AccountCategory.Liabilities, AccountNature = AccountNature.Credit, IsActive = true },
                new GLAccount { Id = 197, Code = "21030201", NameAr = "دائنون عمولات", NameEn = "Creditors commissions", ParentId = 94, IsGroup = true, Level = 5, AccountCategory = AccountCategory.Liabilities, AccountNature = AccountNature.Credit, IsActive = true },
                new GLAccount { Id = 946, Code = "21030201001", NameAr = "دائنون عمولات - نورهان ابراهيم", NameEn = "Commission Creditor Nourhan", ParentId = 197, IsGroup = false, Level = 6, AccountCategory = AccountCategory.Liabilities, AccountNature = AccountNature.Credit, IsActive = true },
                new GLAccount { Id = 947, Code = "21030201002", NameAr = "دائنون عمولات - زياد علي", NameEn = "Commission Creditor Ziad", ParentId = 197, IsGroup = false, Level = 6, AccountCategory = AccountCategory.Liabilities, AccountNature = AccountNature.Credit, IsActive = true },
                new GLAccount { Id = 948, Code = "21030201003", NameAr = "دائنون عمولات - موقوف", NameEn = "Inactive Commission Creditor", ParentId = 197, IsGroup = false, Level = 6, AccountCategory = AccountCategory.Liabilities, AccountNature = AccountNature.Credit, IsActive = false },
                // Sales / AR / Cash / Tax accounts for posting verification
                new GLAccount { Id = 101, Code = "120101", NameAr = "خزينة رئيسية", NameEn = "Main Cash", IsGroup = false, Level = 4, AccountCategory = AccountCategory.Assets, AccountNature = AccountNature.Debit, IsActive = true },
                new GLAccount { Id = 102, Code = "120201", NameAr = "العملاء", NameEn = "Customers AR", IsGroup = false, Level = 4, AccountCategory = AccountCategory.Assets, AccountNature = AccountNature.Debit, IsControlAccount = true, SubLedgerType = SubLedgerType.Customer, IsActive = true },
                new GLAccount { Id = 401, Code = "410101", NameAr = "مبيعات", NameEn = "Sales Revenue", IsGroup = false, Level = 4, AccountCategory = AccountCategory.Revenues, AccountNature = AccountNature.Credit, IsActive = true }
            );

            context.CustomerCategories.Add(new CustomerCategory { Id = 1, BranchId = 1, Code = "CC1", NameAr = "عملاء", NameEn = "Customers", ControlAccountId = 102, IsActive = true });
            context.Customers.Add(new Customer { Id = 1, BranchId = 1, Code = "C001", NameAr = "عميل اختباري", NameEn = "Test Customer", CustomerCategoryId = 1, CurrencyId = 1, IsActive = true });
            context.ItemGroups.Add(new ItemGroup { Id = 1, Code = "IG1", NameAr = "عام", NameEn = "General", IsActive = true });
            context.Items.Add(new Item { Id = 1, Code = "ITM01", NameAr = "صنف اختباري", NameEn = "Test Item", ItemGroupId = 1, IsService = true, IsActive = true });

            context.Salesmen.AddRange(
                new Salesman { Id = 1, BranchId = 1, Code = "SLM001", NameAr = "مندوب فرع 1", NameEn = "Rep B1", IsActive = true },
                new Salesman { Id = 2, BranchId = 2, Code = "SLM002", NameAr = "مندوب فرع 2", NameEn = "Rep B2", IsActive = true },
                new Salesman { Id = 3, BranchId = 1, Code = "SLM003", NameAr = "مندوب موقوف", NameEn = "Inactive Rep", IsActive = false }
            );

            context.Drivers.AddRange(
                new Driver { Id = 1, BranchId = 1, Code = "DRV001", NameAr = "سائق أول", NameEn = "Driver One", Phone = "01001234567", Address = "القاهرة", IsActive = true },
                new Driver { Id = 2, BranchId = 2, Code = "DRV002", NameAr = "سائق فرع 2", NameEn = "Driver B2", Phone = "01009999999", IsActive = true },
                new Driver { Id = 3, BranchId = 1, Code = "DRV003", NameAr = "سائق معطل", NameEn = "Inactive Driver", IsActive = false }
            );

            context.Vehicles.AddRange(
                new Vehicle { Id = 1, BranchId = 1, Code = "VEH001", NameAr = "سيارة نقل جامبو", NameEn = "Jumbo Truck", PlateNumber = "أ ب ج 1234", VehicleType = "نقل", Model = "2025", IsActive = true },
                new Vehicle { Id = 2, BranchId = 2, Code = "VEH002", NameAr = "سيارة فرع 2", NameEn = "Branch 2 Van", PlateNumber = "س ص ع 9999", VehicleType = "فان", IsActive = true },
                new Vehicle { Id = 3, BranchId = 1, Code = "VEH003", NameAr = "سيارة معطلة", NameEn = "Inactive Van", PlateNumber = "ق ك ل 5555", IsActive = false }
            );

            context.TransactionTypes.Add(new TransactionType
            {
                Id = 1,
                Code = "SI_TEST",
                NameAr = "فاتورة مبيعات اختبارية",
                NameEn = "Test Sales Invoice",
                Module = TransactionModule.Sales,
                BaseNature = DocumentBaseNature.Invoice,
                InventoryEffect = InventoryEffect.None,
                AccountingEffect = AccountingEffect.InvoiceARAPOnly,
                IsCashAllowed = true,
                IsCreditAllowed = true,
                DefaultCreditAccountId = 401,
                DefaultCashBankAccountId = 101,
                ShowAdditionalDataTab = true,
                ShowRepresentative = true,
                ShowDriver = true,
                ShowVehicle = true,
                CodeSequencePrefix = "SI-",
                IsActive = true
            });

            await context.SaveChangesAsync();
        }

        [Fact]
        public async Task Lookup_CommissionCreditors_ReturnsOnlyActiveLeafAccountsInsideSubtree()
        {
            await SeedFullScenarioAsync(nameof(Lookup_CommissionCreditors_ReturnsOnlyActiveLeafAccountsInsideSubtree));
            using var context = CreateDbContext(nameof(Lookup_CommissionCreditors_ReturnsOnlyActiveLeafAccountsInsideSubtree), branchId: 1);
            var (_, lookupService, _, _) = CreateServices(context, branchId: 1);

            var res = await lookupService.SearchAsync(new LookupSearchRequest
            {
                EntityType = "commission_creditor_account",
                Query = "",
                Page = 1,
                PageSize = 50
            });

            Assert.Equal(2, res.TotalCount);
            Assert.Contains(res.Items, x => x.Id == 946 && x.Code == "21030201001");
            Assert.Contains(res.Items, x => x.Id == 947 && x.Code == "21030201002");
            // Must NOT include other creditors (794), group accounts (94, 197), inactive (948), or cash/revenue (101, 401)
            Assert.DoesNotContain(res.Items, x => x.Id == 794 || x.Id == 94 || x.Id == 197 || x.Id == 948 || x.Id == 101 || x.Id == 401);

            // Search by Arabic name
            var byAr = await lookupService.SearchAsync(new LookupSearchRequest { EntityType = "commission_creditor_account", Query = "نورهان" });
            Assert.Single(byAr.Items);
            Assert.Equal(946, byAr.Items[0].Id);

            // Search by English name
            var byEn = await lookupService.SearchAsync(new LookupSearchRequest { EntityType = "commission_creditor_account", Query = "Ziad" });
            Assert.Single(byEn.Items);
            Assert.Equal(947, byEn.Items[0].Id);
        }

        [Fact]
        public async Task Lookup_DriversVehiclesSalesmen_EnforcesBranchIsolationAndActiveOnly()
        {
            await SeedFullScenarioAsync(nameof(Lookup_DriversVehiclesSalesmen_EnforcesBranchIsolationAndActiveOnly));
            using var context = CreateDbContext(nameof(Lookup_DriversVehiclesSalesmen_EnforcesBranchIsolationAndActiveOnly), branchId: 1);
            var (_, lookupService, _, _) = CreateServices(context, branchId: 1);

            var drivers = await lookupService.SearchAsync(new LookupSearchRequest { EntityType = "driver" });
            Assert.Single(drivers.Items);
            Assert.Equal(1, drivers.Items[0].Id);

            var vehicles = await lookupService.SearchAsync(new LookupSearchRequest { EntityType = "vehicle" });
            Assert.Single(vehicles.Items);
            Assert.Equal(1, vehicles.Items[0].Id);
            Assert.Equal("أ ب ج 1234", vehicles.Items[0].BadgeText);

            var salesmen = await lookupService.SearchAsync(new LookupSearchRequest { EntityType = "salesman" });
            Assert.Single(salesmen.Items);
            Assert.Equal(1, salesmen.Items[0].Id);
        }

        [Fact]
        public async Task CreateAndReloadDocument_SavesAdditionalData_AccountantNotes_Commission_WithoutAlteringGLOrTotals()
        {
            await SeedFullScenarioAsync(nameof(CreateAndReloadDocument_SavesAdditionalData_AccountantNotes_Commission_WithoutAlteringGLOrTotals));
            using var context = CreateDbContext(nameof(CreateAndReloadDocument_SavesAdditionalData_AccountantNotes_Commission_WithoutAlteringGLOrTotals), branchId: 1);
            var (docService, _, _, auditMock) = CreateServices(context, branchId: 1);

            var dto = new DocumentHeaderDto
            {
                TransactionTypeId = 1,
                BranchId = 1,
                DocumentDate = new DateTime(2026, 6, 15),
                PartyType = DocumentPartyType.Customer,
                PartyId = 1,
                PaymentMethod = VoucherPaymentMethod.Cash,
                CashBankAccountId = 101,
                CurrencyId = 1,
                ExchangeRate = 1m,
                Notes = "ملاحظة مستند عادية",
                SalesmanId = 1,
                DriverId = 1,
                VehicleId = 1,
                AccountantNotes = "ملاحظة محاسب مستقلة - مراجعة عمولة",
                CommissionAccountId = 946,
                CommissionAmount = 250.75m,
                Lines = new List<DocumentLineDto>
                {
                    new DocumentLineDto { LineNumber = 1, ItemId = 1, UnitId = 1, Quantity = 2, UnitPrice = 500m }
                }
            };

            var (success, message, docId, _) = await docService.CreateDocumentAsync(dto, "test-user-1");
            Assert.True(success, message);
            Assert.NotNull(docId);

            var reloaded = await docService.GetDocumentByIdAsync(docId!.Value);
            Assert.NotNull(reloaded);
            Assert.Equal(1, reloaded!.SalesmanId);
            Assert.Equal("SLM001", reloaded.SalesmanCode);
            Assert.Equal(1, reloaded.DriverId);
            Assert.Equal("DRV001", reloaded.DriverCode);
            Assert.Equal(1, reloaded.VehicleId);
            Assert.Equal("أ ب ج 1234", reloaded.VehiclePlateNumber);
            Assert.Equal("ملاحظة مستند عادية", reloaded.Notes);
            Assert.Equal("ملاحظة محاسب مستقلة - مراجعة عمولة", reloaded.AccountantNotes);
            Assert.Equal(946, reloaded.CommissionAccountId);
            Assert.Equal("21030201001", reloaded.CommissionAccountCode);
            Assert.Equal(250.75m, reloaded.CommissionAmount);

            // Total must remain strictly 2 * 500 = 1000 (Commission does NOT alter totals!)
            Assert.Equal(1000m, reloaded.TotalAmountNet);

            // GL Journal Entry must NOT include any commission line (account 946)
            Assert.NotNull(reloaded.JournalEntryHeaderId);
            var jeLines = await context.JournalEntryLines.Where(l => l.JournalEntryHeaderId == reloaded.JournalEntryHeaderId).ToListAsync();
            Assert.DoesNotContain(jeLines, l => l.AccountId == 946);
            // Cash Sales Invoice posts Invoice (AR/Sales = 1000) + Cash Settlement (Cash/AR = 1000) => balanced 2000/2000
            Assert.Equal(2000m, jeLines.Sum(l => l.DebitLocal));
            Assert.Equal(2000m, jeLines.Sum(l => l.CreditLocal));

            // Audit log was invoked
            auditMock.Verify(a => a.LogCreateAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), "DocumentHeader", docId.Value.ToString(), It.IsAny<object>(), It.IsAny<string>()), Times.Once);
        }

        [Theory]
        [InlineData(794)]  // Diverse creditors (outside Commission Creditors subtree)
        [InlineData(101)]  // Cash account
        [InlineData(94)]   // Group account (not transactional leaf)
        [InlineData(948)]  // Inactive commission creditor account
        public async Task CreateDocument_RejectsForgedCommissionAccountIdOutsideSubtree(int forgedAccountId)
        {
            string dbName = $"{nameof(CreateDocument_RejectsForgedCommissionAccountIdOutsideSubtree)}_{forgedAccountId}";
            await SeedFullScenarioAsync(dbName);
            using var context = CreateDbContext(dbName, branchId: 1);
            var (docService, _, _, _) = CreateServices(context, branchId: 1);

            var dto = new DocumentHeaderDto
            {
                TransactionTypeId = 1,
                BranchId = 1,
                DocumentDate = new DateTime(2026, 6, 15),
                PartyType = DocumentPartyType.Customer,
                PartyId = 1,
                PaymentMethod = VoucherPaymentMethod.Cash,
                CashBankAccountId = 101,
                CurrencyId = 1,
                ExchangeRate = 1m,
                CommissionAccountId = forgedAccountId,
                CommissionAmount = 100m,
                Lines = new List<DocumentLineDto>
                {
                    new DocumentLineDto { LineNumber = 1, ItemId = 1, UnitId = 1, Quantity = 1, UnitPrice = 100m }
                }
            };

            var (success, message, _, _) = await docService.CreateDocumentAsync(dto, "test-user-1");
            Assert.False(success);
            Assert.Contains("دائنون العمولات", message);
        }

        [Fact]
        public async Task CreateDocument_RejectsNegativeCommissionAmount_AndAllowsZero()
        {
            await SeedFullScenarioAsync(nameof(CreateDocument_RejectsNegativeCommissionAmount_AndAllowsZero));
            using var context = CreateDbContext(nameof(CreateDocument_RejectsNegativeCommissionAmount_AndAllowsZero), branchId: 1);
            var (docService, _, _, _) = CreateServices(context, branchId: 1);

            var negativeDto = new DocumentHeaderDto
            {
                TransactionTypeId = 1,
                BranchId = 1,
                DocumentDate = new DateTime(2026, 6, 15),
                PartyType = DocumentPartyType.Customer,
                PartyId = 1,
                PaymentMethod = VoucherPaymentMethod.Cash,
                CashBankAccountId = 101,
                CurrencyId = 1,
                ExchangeRate = 1m,
                CommissionAmount = -50m,
                Lines = new List<DocumentLineDto> { new DocumentLineDto { LineNumber = 1, ItemId = 1, UnitId = 1, Quantity = 1, UnitPrice = 100m } }
            };

            var (negOk, negMsg, _, _) = await docService.CreateDocumentAsync(negativeDto, "test-user-1");
            Assert.False(negOk);
            Assert.Contains("سالبة", negMsg);

            negativeDto.CommissionAmount = 0m;
            var (zeroOk, zeroMsg, _, _) = await docService.CreateDocumentAsync(negativeDto, "test-user-1");
            Assert.True(zeroOk, zeroMsg);
        }

        [Fact]
        public async Task CreateDocument_RejectsCrossBranchAndInactive_DriverVehicleSalesman()
        {
            await SeedFullScenarioAsync(nameof(CreateDocument_RejectsCrossBranchAndInactive_DriverVehicleSalesman));
            using var context = CreateDbContext(nameof(CreateDocument_RejectsCrossBranchAndInactive_DriverVehicleSalesman), branchId: 1);
            var (docService, _, _, _) = CreateServices(context, branchId: 1);

            DocumentHeaderDto MakeDto(int? rep = null, int? drv = null, int? veh = null) => new DocumentHeaderDto
            {
                TransactionTypeId = 1,
                BranchId = 1,
                DocumentDate = new DateTime(2026, 6, 15),
                PartyType = DocumentPartyType.Customer,
                PartyId = 1,
                PaymentMethod = VoucherPaymentMethod.Cash,
                CashBankAccountId = 101,
                CurrencyId = 1,
                ExchangeRate = 1m,
                SalesmanId = rep,
                DriverId = drv,
                VehicleId = veh,
                Lines = new List<DocumentLineDto> { new DocumentLineDto { LineNumber = 1, ItemId = 1, UnitId = 1, Quantity = 1, UnitPrice = 100m } }
            };

            Assert.False((await docService.CreateDocumentAsync(MakeDto(drv: 2), "test-user-1")).Success); // Branch 2 Driver
            Assert.False((await docService.CreateDocumentAsync(MakeDto(drv: 3), "test-user-1")).Success); // Inactive Driver
            Assert.False((await docService.CreateDocumentAsync(MakeDto(veh: 2), "test-user-1")).Success); // Branch 2 Vehicle
            Assert.False((await docService.CreateDocumentAsync(MakeDto(veh: 3), "test-user-1")).Success); // Inactive Vehicle
            Assert.False((await docService.CreateDocumentAsync(MakeDto(rep: 2), "test-user-1")).Success); // Branch 2 Salesman
            Assert.False((await docService.CreateDocumentAsync(MakeDto(rep: 3), "test-user-1")).Success); // Inactive Salesman
        }

        [Fact]
        public async Task DisablingTransactionTypeToggles_PreservesExistingDocumentAdditionalData()
        {
            await SeedFullScenarioAsync(nameof(DisablingTransactionTypeToggles_PreservesExistingDocumentAdditionalData));
            using var context = CreateDbContext(nameof(DisablingTransactionTypeToggles_PreservesExistingDocumentAdditionalData), branchId: 1);
            var (docService, _, ttService, _) = CreateServices(context, branchId: 1);

            var (_, _, docId, _) = await docService.CreateDocumentAsync(new DocumentHeaderDto
            {
                TransactionTypeId = 1,
                BranchId = 1,
                DocumentDate = new DateTime(2026, 6, 15),
                PartyType = DocumentPartyType.Customer,
                PartyId = 1,
                PaymentMethod = VoucherPaymentMethod.Cash,
                CashBankAccountId = 101,
                CurrencyId = 1,
                ExchangeRate = 1m,
                SalesmanId = 1,
                DriverId = 1,
                VehicleId = 1,
                AccountantNotes = "بيانات قديمة محفوظة",
                CommissionAccountId = 946,
                CommissionAmount = 150m,
                Lines = new List<DocumentLineDto> { new DocumentLineDto { LineNumber = 1, ItemId = 1, UnitId = 1, Quantity = 1, UnitPrice = 200m } }
            }, "test-user-1");

            // Disable all Additional Data toggles on TransactionType
            var tt = await context.TransactionTypes.FindAsync(1);
            tt!.ShowAdditionalDataTab = false;
            tt.ShowRepresentative = false;
            tt.ShowDriver = false;
            tt.ShowVehicle = false;
            await ttService.UpdateTransactionTypeAsync(tt);

            // Existing document must retain all saved values intact
            var reloaded = await docService.GetDocumentByIdAsync(docId!.Value);
            Assert.NotNull(reloaded);
            Assert.Equal(1, reloaded!.SalesmanId);
            Assert.Equal(1, reloaded.DriverId);
            Assert.Equal(1, reloaded.VehicleId);
            Assert.Equal("بيانات قديمة محفوظة", reloaded.AccountantNotes);
            Assert.Equal(946, reloaded.CommissionAccountId);
            Assert.Equal(150m, reloaded.CommissionAmount);
        }
    }
}
