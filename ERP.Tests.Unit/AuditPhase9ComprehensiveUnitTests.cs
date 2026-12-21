using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using ERP.Application.DTOs;
using ERP.Application.Interfaces;
using ERP.Domain.Entities;
using ERP.Domain.Enums;
using ERP.Infrastructure.Data;
using ERP.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Caching.Memory;
using Moq;
using Xunit;
using UnitEntity = ERP.Domain.Entities.Unit;

namespace ERP.Tests.Unit
{
    public class AuditPhase9ComprehensiveUnitTests
    {
        private static ErpDbContext CreateDbContext(string dbName, int branchId = 1, bool isSuperAdmin = true)
        {
            var userMock = new Mock<ICurrentUserService>();
            userMock.Setup(u => u.BranchId).Returns(branchId);
            userMock.Setup(u => u.IsSuperAdmin).Returns(isSuperAdmin);
            userMock.Setup(u => u.IsAuthenticated).Returns(true);

            var options = new DbContextOptionsBuilder<ErpDbContext>()
                .UseInMemoryDatabase(databaseName: dbName)
                .ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning))
                .Options;

            return new ErpDbContext(options, userMock.Object);
        }

        private static Mock<ICurrentUserContext> CreateUserContext(int branchId = 1, bool hasAllBranches = true, string userId = "audit-user-1")
        {
            var mock = new Mock<ICurrentUserContext>();
            mock.Setup(u => u.IsAuthenticated).Returns(true);
            mock.Setup(u => u.UserId).Returns(userId);
            mock.Setup(u => u.Username).Returns("audit_tester");
            mock.Setup(u => u.BranchId).Returns(branchId);
            mock.Setup(u => u.CompanyId).Returns(1);
            mock.Setup(u => u.FiscalYearId).Returns(1);
            mock.Setup(u => u.HasAllBranches).Returns(hasAllBranches);
            mock.Setup(u => u.CanAccessBranch(It.IsAny<int>())).Returns<int>(b => hasAllBranches || b == branchId);
            return mock;
        }

        private static async Task SeedBaseErpDataAsync(ErpDbContext db, bool includeSecondBranch = false)
        {
            var company = new Company { Id = 1, Code = "COMP01", Name = "Main Co", NameAr = "الشركة الرئيسية", NameEn = "Main Co", IsActive = true };
            var branch1 = new Branch { Id = 1, CompanyId = 1, Code = "B001", BranchCode = "B001", Name = "Branch 1", NameAr = "الفرع الأول", NameEn = "Branch 1", IsActive = true };
            db.Companies.Add(company);
            db.Branches.Add(branch1);

            if (includeSecondBranch)
            {
                db.Branches.Add(new Branch { Id = 2, CompanyId = 1, Code = "B002", BranchCode = "B002", Name = "Branch 2", NameAr = "الفرع الثاني", NameEn = "Branch 2", IsActive = true });
            }

            var egp = new Currency { Id = 1, Code = "EGP", NameAr = "جنيه مصري", NameEn = "EGP", Symbol = "ج.م", ExchangeRate = 1m, IsBaseCurrency = true, IsActive = true };
            var usd = new Currency { Id = 2, Code = "USD", NameAr = "دولار أمريكي", NameEn = "USD", Symbol = "$", ExchangeRate = 50m, IsBaseCurrency = false, IsActive = true };
            db.Currencies.AddRange(egp, usd);

            var fy = new FiscalYear
            {
                Id = 1,
                Year = "2026",
                Name = "2026",
                NameAr = "السنة المالية 2026",
                StartDate = new DateTime(2026, 1, 1),
                EndDate = new DateTime(2026, 12, 31),
                IsActive = true,
                IsClosed = false
            };
            db.FiscalYears.Add(fy);

            for (int m = 1; m <= 12; m++)
            {
                db.FiscalPeriods.Add(new FiscalPeriod
                {
                    Id = m,
                    FiscalYearId = 1,
                    PeriodNumber = m,
                    NameAr = $"فترة {m}",
                    NameEn = $"Period {m}",
                    StartDate = new DateTime(2026, m, 1),
                    EndDate = new DateTime(2026, m, DateTime.DaysInMonth(2026, m)),
                    IsClosed = false
                });
            }

            db.GLAccounts.AddRange(
                new GLAccount { Id = 1, Code = "1", NameAr = "الأصول", NameEn = "Assets", AccountCategory = AccountCategory.Assets, AccountNature = AccountNature.Debit, IsGroup = true, Level = 1, IsActive = true },
                new GLAccount { Id = 2, Code = "11010301", NameAr = "حافظة الشيكات", NameEn = "Cheques Portfolio", ParentId = 1, AccountCategory = AccountCategory.Assets, AccountNature = AccountNature.Debit, IsGroup = false, Level = 2, IsActive = true },
                new GLAccount { Id = 3, Code = "110201", NameAr = "مراقبة العملاء", NameEn = "AR Control", ParentId = 1, AccountCategory = AccountCategory.Assets, AccountNature = AccountNature.Debit, IsGroup = false, IsControlAccount = true, IsReconciliationAccount = true, SubLedgerType = SubLedgerType.Customer, Level = 2, IsActive = true },
                new GLAccount { Id = 4, Code = "110301", NameAr = "المخزون", NameEn = "Inventory", ParentId = 1, AccountCategory = AccountCategory.Assets, AccountNature = AccountNature.Debit, IsGroup = false, Level = 2, IsActive = true },
                new GLAccount { Id = 5, Code = "110101", NameAr = "الخزينة الرئيسية", NameEn = "Main Cash", ParentId = 1, AccountCategory = AccountCategory.Assets, AccountNature = AccountNature.Debit, IsGroup = false, Level = 2, IsActive = true },
                new GLAccount { Id = 6, Code = "410101", NameAr = "مبيعات محلية", NameEn = "Local Sales", AccountCategory = AccountCategory.Revenues, AccountNature = AccountNature.Credit, IsGroup = false, Level = 1, IsActive = true },
                new GLAccount { Id = 7, Code = "510101", NameAr = "تكلفة المبيعات", NameEn = "COGS", AccountCategory = AccountCategory.Expenses, AccountNature = AccountNature.Debit, IsGroup = false, Level = 1, IsActive = true },
                new GLAccount { Id = 8, Code = "210101", NameAr = "مراقبة الموردين", NameEn = "AP Control", AccountCategory = AccountCategory.Liabilities, AccountNature = AccountNature.Credit, IsGroup = false, IsControlAccount = true, IsReconciliationAccount = true, SubLedgerType = SubLedgerType.Vendor, Level = 1, IsActive = true }
            );

            db.Warehouses.Add(new Warehouse { Id = 1, BranchId = 1, Code = "WH01", NameAr = "مخزن 1", NameEn = "WH 1", IsActive = true });
            db.Units.Add(new UnitEntity { Id = 1, Code = "PCS", NameAr = "قطعة", NameEn = "Piece", IsActive = true });
            db.ItemGroups.Add(new ItemGroup { Id = 1, Code = "G1", NameAr = "عام", NameEn = "General", IsActive = true });
            db.Items.Add(new Item { Id = 1, Code = "ITM01", NameAr = "صنف 1", NameEn = "Item 1", ItemGroupId = 1, TrackingType = ItemTrackingType.None, IsActive = true });
            db.ItemUnits.Add(new ItemUnit { Id = 1, ItemId = 1, UnitId = 1, ConversionFactor = 1m, IsDefaultPurchase = true, IsDefaultSales = true, PurchasePrice = 100m, SalesPrice = 150m, IsActive = true });

            db.Items.Add(new Item { Id = 2, Code = "ITM-SN", NameAr = "صنف سيريال", NameEn = "Serial Item", ItemGroupId = 1, TrackingType = ItemTrackingType.SerialNumber, IsActive = true });
            db.ItemUnits.Add(new ItemUnit { Id = 2, ItemId = 2, UnitId = 1, ConversionFactor = 1m, IsDefaultPurchase = true, IsDefaultSales = true, PurchasePrice = 500m, SalesPrice = 800m, IsActive = true });

            db.CustomerCategories.Add(new CustomerCategory { Id = 1, BranchId = 1, Code = "CC1", NameAr = "عملاء محليين", NameEn = "Local Customers", ControlAccountId = 3, IsActive = true });
            db.Customers.Add(new Customer { Id = 1, BranchId = 1, Code = "C001", NameAr = "عميل الفرع 1", NameEn = "Customer B1", CustomerCategoryId = 1, FinancialAccountId = 3, CurrencyId = 1, IsActive = true });

            if (includeSecondBranch)
            {
                db.Warehouses.Add(new Warehouse { Id = 2, BranchId = 2, Code = "WH02", NameAr = "مخزن 2", NameEn = "WH 2", IsActive = true });
                db.CustomerCategories.Add(new CustomerCategory { Id = 2, BranchId = 2, Code = "CC2", NameAr = "عملاء فرع 2", NameEn = "B2 Customers", ControlAccountId = 3, IsActive = true });
                db.Customers.Add(new Customer { Id = 2, BranchId = 2, Code = "C002", NameAr = "عميل الفرع 2", NameEn = "Customer B2", CustomerCategoryId = 2, FinancialAccountId = 3, CurrencyId = 1, IsActive = true });
            }

            db.TransactionTypes.AddRange(
                new TransactionType
                {
                    Id = 1,
                    Code = "PI",
                    NameAr = "فاتورة مشتريات",
                    NameEn = "Purchase Invoice",
                    Module = TransactionModule.Purchase,
                    BaseNature = DocumentBaseNature.Invoice,
                    InventoryEffect = InventoryEffect.ReceiveStock,
                    AccountingEffect = AccountingEffect.FullInvoiceAndCOGS,
                    IsCashAllowed = true,
                    IsCreditAllowed = true,
                    DefaultWarehouseId = 1,
                    DefaultDebitAccountId = 4,
                    DefaultCreditAccountId = 8,
                    DefaultInventoryAccountId = 4,
                    IsActive = true
                },
                new TransactionType
                {
                    Id = 2,
                    Code = "SI",
                    NameAr = "فاتورة مبيعات",
                    NameEn = "Sales Invoice",
                    Module = TransactionModule.Sales,
                    BaseNature = DocumentBaseNature.Invoice,
                    InventoryEffect = InventoryEffect.IssueStock,
                    AccountingEffect = AccountingEffect.FullInvoiceAndCOGS,
                    IsCashAllowed = true,
                    IsCreditAllowed = true,
                    DefaultWarehouseId = 1,
                    DefaultDebitAccountId = 3,
                    DefaultCreditAccountId = 6,
                    DefaultInventoryAccountId = 4,
                    DefaultCogsAccountId = 7,
                    IsActive = true
                },
                new TransactionType
                {
                    Id = 3,
                    Code = "SR",
                    NameAr = "مرتجع مبيعات",
                    NameEn = "Sales Return",
                    Module = TransactionModule.Sales,
                    BaseNature = DocumentBaseNature.Return,
                    InventoryEffect = InventoryEffect.ReceiveStock,
                    AccountingEffect = AccountingEffect.FullInvoiceAndCOGS,
                    IsCashAllowed = true,
                    IsCreditAllowed = true,
                    DefaultWarehouseId = 1,
                    DefaultDebitAccountId = 3,
                    DefaultCreditAccountId = 6,
                    DefaultInventoryAccountId = 4,
                    DefaultCogsAccountId = 7,
                    IsActive = true
                }
            );

            await db.SaveChangesAsync();
        }

        // ─── 1. Valid / Missing / Invalid Inputs ──────────────────────────────

        [Fact]
        public async Task JournalEntryValidation_RejectsUnbalancedEntry_AndGroupAccount_AndZeroLines()
        {
            var dbName = Guid.NewGuid().ToString("N");
            await using var db = CreateDbContext(dbName);
            await SeedBaseErpDataAsync(db);
            var validator = new JournalEntryValidationService(db);

            // Missing lines
            var emptyEntry = new JournalEntryHeader
            {
                BranchId = 1,
                FiscalYearId = 1,
                EntryDate = new DateTime(2026, 5, 10),
                SourceDocumentType = SourceDocumentType.ManualJV,
                Lines = new List<JournalEntryLine>()
            };
            await Assert.ThrowsAsync<InvalidOperationException>(() => validator.ValidateAsync(emptyEntry));

            // Group account line
            var groupEntry = new JournalEntryHeader
            {
                BranchId = 1,
                FiscalYearId = 1,
                EntryDate = new DateTime(2026, 5, 10),
                SourceDocumentType = SourceDocumentType.ManualJV,
                Lines = new List<JournalEntryLine>
                {
                    new() { AccountId = 1, CurrencyId = 1, ExchangeRate = 1m, DebitForeign = 100m, DebitLocal = 100m },
                    new() { AccountId = 5, CurrencyId = 1, ExchangeRate = 1m, CreditForeign = 100m, CreditLocal = 100m }
                }
            };
            await Assert.ThrowsAsync<InvalidOperationException>(() => validator.ValidateAsync(groupEntry));

            // Unbalanced entry
            var unbalancedEntry = new JournalEntryHeader
            {
                BranchId = 1,
                FiscalYearId = 1,
                EntryDate = new DateTime(2026, 5, 10),
                SourceDocumentType = SourceDocumentType.ManualJV,
                Lines = new List<JournalEntryLine>
                {
                    new() { AccountId = 4, CurrencyId = 1, ExchangeRate = 1m, DebitForeign = 150m, DebitLocal = 150m },
                    new() { AccountId = 5, CurrencyId = 1, ExchangeRate = 1m, CreditForeign = 100m, CreditLocal = 100m }
                }
            };
            await Assert.ThrowsAsync<InvalidOperationException>(() => validator.ValidateAsync(unbalancedEntry));
        }

        [Fact]
        public async Task CurrencyRate_ValidatesPositiveRate_AndRejectsFutureRate_AndReturnsLatestOnOrBeforeDate()
        {
            var dbName = Guid.NewGuid().ToString("N");
            await using var db = CreateDbContext(dbName);
            await SeedBaseErpDataAsync(db);

            var userCtx = CreateUserContext();
            var audit = new Mock<IAuditService>();
            var svc = new CurrencyRateService(db, audit.Object, userCtx.Object);

            // Invalid zero/negative rate rejected
            var badRate = await svc.SaveDailyRateAsync(new CreateOrUpdateDailyRateDto
            {
                CurrencyId = 2,
                RateDate = new DateTime(2026, 5, 1),
                ExchangeRate = 0m
            }, "audit-user-1");
            Assert.False(badRate.Success);

            // Save 10-May = 49.0 and 20-May = 51.0
            Assert.True((await svc.SaveDailyRateAsync(new CreateOrUpdateDailyRateDto { CurrencyId = 2, RateDate = new DateTime(2026, 5, 10), ExchangeRate = 49.0m }, "audit-user-1")).Success);
            Assert.True((await svc.SaveDailyRateAsync(new CreateOrUpdateDailyRateDto { CurrencyId = 2, RateDate = new DateTime(2026, 5, 20), ExchangeRate = 51.0m }, "audit-user-1")).Success);

            // Document on 15-May must resolve 49.0 (NOT future 51.0)
            var mid = await svc.ResolveExchangeRateAsync(2, new DateTime(2026, 5, 15));
            Assert.True(mid.Success);
            Assert.Equal(49.0m, mid.Rate);

            // Document before earliest rate (05-May) must fail
            var before = await svc.ResolveExchangeRateAsync(2, new DateTime(2026, 5, 5));
            Assert.False(before.Success);
        }

        // ─── 2. Duplicate Cheque & Duplicate Serial in Batch ──────────────────

        [Fact]
        public async Task IncomingCheque_RejectsDuplicateChequeNumberInSameBranchAndBank()
        {
            var dbName = Guid.NewGuid().ToString("N");
            await using var db = CreateDbContext(dbName);
            await SeedBaseErpDataAsync(db);

            db.Banks.Add(new Bank { Id = 1, Code = "NBE", NameAr = "البنك الأهلي", NameEn = "NBE", IsActive = true });
            await db.SaveChangesAsync();

            var userCtx = CreateUserContext(branchId: 1);
            var audit = new Mock<IAuditService>();
            var seq = new CodeSequenceService(db);
            var fp = new FiscalPeriodService(db, audit.Object);
            var validator = new JournalEntryValidationService(db);
            var chequeSvc = new ChequeService(db, userCtx.Object, audit.Object, seq, fp, validator);

            var dto = new CreateIncomingChequeReceiptDto
            {
                ReceiptDate = new DateTime(2026, 5, 15),
                CustomerId = 1,
                ReceivedAccountId = 2,
                CurrencyId = 1,
                ExchangeRate = 1m,
                Cheques = new List<CreateIncomingChequeLineDto>
                {
                    new()
                    {
                        ChequeNumber = "CHK-DUP-001",
                        BankId = 1,
                        ChequeDate = new DateTime(2026, 5, 15),
                        DueDate = new DateTime(2026, 6, 15),
                        AmountForeign = 5000m
                    }
                }
            };

            var first = await chequeSvc.ReceiveIncomingChequesAsync(dto);
            Assert.True(first.Success, first.Message);

            var duplicate = await chequeSvc.ReceiveIncomingChequesAsync(dto);
            Assert.False(duplicate.Success);
            Assert.Equal(1, await db.Cheques.CountAsync(c => c.ChequeNumber == "CHK-DUP-001"));
        }

        [Fact]
        public async Task SerialNumber_Receive_RejectsDuplicateSerialInSameBatch()
        {
            var dbName = Guid.NewGuid().ToString("N");
            await using var db = CreateDbContext(dbName);
            await SeedBaseErpDataAsync(db);

            var serialSvc = new SerialNumberService(db);

            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                serialSvc.RegisterReceivedSerialsAsync(
                    documentId: 1,
                    docType: "PI",
                    itemId: 2,
                    warehouseId: 1,
                    branchId: 1,
                    serialNumbers: new[] { "SN-BATCH-001", "SN-BATCH-001" },
                    docNumber: "PI-0001"));

            Assert.Equal(0, await db.ItemSerialNumbers.CountAsync());
        }

        // ─── 3. Double-Save / Double-Post Idempotency ─────────────────────────

        [Fact]
        public async Task UniversalDocument_DoublePostAlreadyPostedDocument_DoesNotDuplicateJournalEntriesOrCostHistory()
        {
            var dbName = Guid.NewGuid().ToString("N");
            await using var db = CreateDbContext(dbName);
            await SeedBaseErpDataAsync(db);

            var userCtx = CreateUserContext(branchId: 1);
            var audit = new Mock<IAuditService>();
            var seq = new Mock<ICodeSequenceService>();
            var cache = new MemoryCache(new MemoryCacheOptions());
            var serialSvc = new SerialNumberService(db);
            var ttSvc = new TransactionTypeService(db, cache, userCtx.Object, audit.Object);
            var fpSvc = new FiscalPeriodService(db, audit.Object);
            var docSvc = new UniversalDocumentService(db, ttSvc, serialSvc, seq.Object, userCtx.Object, audit.Object, fpSvc);

            var createRes = await docSvc.CreateDocumentAsync(new DocumentHeaderDto
            {
                BranchId = 1,
                TransactionTypeId = 1,
                DocumentDate = new DateTime(2026, 5, 10),
                WarehouseId = 1,
                CurrencyId = 1,
                PaymentMethod = VoucherPaymentMethod.Cash,
                CashBankAccountId = 5,
                Lines = new List<DocumentLineDto>
                {
                    new() { ItemId = 1, UnitId = 1, Quantity = 5, UnitPrice = 100m }
                }
            }, "audit-user-1", postImmediately: true);

            Assert.True(createRes.Success, createRes.Message);
            int docId = createRes.DocumentId!.Value;

            // Attempt second post on already-posted document
            var secondPost = await docSvc.PostDocumentAsync(docId, "audit-user-1");
            Assert.False(secondPost.Success);

            Assert.Equal(1, await db.ItemCostHistories.CountAsync(h => h.DocumentHeaderId == docId));
            Assert.Equal(5m, (await db.ItemWarehouseCosts.FirstAsync(c => c.ItemId == 1 && c.WarehouseId == 1)).CurrentQuantity);
        }

        // ─── 4. Two Branches Isolation & Unauthorized Branch Tampering ────────

        [Fact]
        public async Task TwoBranches_SwitchBranchContext_StrictlyIsolatesCustomersDocumentsAndVouchers()
        {
            var dbName = Guid.NewGuid().ToString("N");

            await using (var seedDb = CreateDbContext(dbName, branchId: 0, isSuperAdmin: true))
            {
                await SeedBaseErpDataAsync(seedDb, includeSecondBranch: true);
                seedDb.DocumentHeaders.AddRange(
                    new DocumentHeader { Id = 10, BranchId = 1, FiscalYearId = 1, TransactionTypeId = 2, DocumentNumber = "SI-B1-1", DocumentDate = new DateTime(2026, 5, 1), WarehouseId = 1, CurrencyId = 1, Status = DocumentStatus.Posted },
                    new DocumentHeader { Id = 20, BranchId = 2, FiscalYearId = 1, TransactionTypeId = 2, DocumentNumber = "SI-B2-1", DocumentDate = new DateTime(2026, 5, 1), WarehouseId = 2, CurrencyId = 1, Status = DocumentStatus.Posted }
                );
                seedDb.VoucherHeaders.AddRange(
                    new VoucherHeader { Id = 10, BranchId = 1, FiscalYearId = 1, VoucherType = VoucherType.Receipt, VoucherNumber = "RV-B1-1", VoucherDate = new DateTime(2026, 5, 1), CashBankAccountId = 5, CurrencyId = 1, ExchangeRate = 1m, Status = VoucherStatus.Posted },
                    new VoucherHeader { Id = 20, BranchId = 2, FiscalYearId = 1, VoucherType = VoucherType.Receipt, VoucherNumber = "RV-B2-1", VoucherDate = new DateTime(2026, 5, 1), CashBankAccountId = 5, CurrencyId = 1, ExchangeRate = 1m, Status = VoucherStatus.Posted }
                );
                await seedDb.SaveChangesAsync();
            }

            // Session in Branch 1
            await using (var b1Db = CreateDbContext(dbName, branchId: 1, isSuperAdmin: false))
            {
                Assert.Single(await b1Db.Customers.ToListAsync());
                Assert.All(await b1Db.Customers.ToListAsync(), c => Assert.Equal(1, c.BranchId));
                Assert.Single(await b1Db.DocumentHeaders.ToListAsync());
                Assert.Equal("SI-B1-1", (await b1Db.DocumentHeaders.SingleAsync()).DocumentNumber);
                Assert.Single(await b1Db.VoucherHeaders.ToListAsync());
                Assert.Equal("RV-B1-1", (await b1Db.VoucherHeaders.SingleAsync()).VoucherNumber);
            }

            // Switch session to Branch 2
            await using (var b2Db = CreateDbContext(dbName, branchId: 2, isSuperAdmin: false))
            {
                Assert.Single(await b2Db.Customers.ToListAsync());
                Assert.All(await b2Db.Customers.ToListAsync(), c => Assert.Equal(2, c.BranchId));
                Assert.Single(await b2Db.DocumentHeaders.ToListAsync());
                Assert.Equal("SI-B2-1", (await b2Db.DocumentHeaders.SingleAsync()).DocumentNumber);
                Assert.Single(await b2Db.VoucherHeaders.ToListAsync());
                Assert.Equal("RV-B2-1", (await b2Db.VoucherHeaders.SingleAsync()).VoucherNumber);
            }
        }

        [Fact]
        public async Task UnauthorizedBranch_SaveChanges_BlocksBranchIdTamperingForNonSuperAdmin()
        {
            var dbName = Guid.NewGuid().ToString("N");

            await using (var seedDb = CreateDbContext(dbName, branchId: 0, isSuperAdmin: true))
            {
                await SeedBaseErpDataAsync(seedDb, includeSecondBranch: true);
            }

            // Non-superadmin user in Branch 1 attempts to insert a Customer claiming BranchId = 2
            await using (var b1UserDb = CreateDbContext(dbName, branchId: 1, isSuperAdmin: false))
            {
                var spoofed = new Customer
                {
                    Id = 99,
                    BranchId = 2, // Attempted tampering
                    Code = "C-SPOOF",
                    NameAr = "عميل مزور",
                    NameEn = "Spoofed Customer",
                    CustomerCategoryId = 1,
                    FinancialAccountId = 3,
                    CurrencyId = 1,
                    IsActive = true
                };
                b1UserDb.Customers.Add(spoofed);
                await b1UserDb.SaveChangesAsync();

                Assert.Equal(1, spoofed.BranchId);

                // Attempt to mutate BranchId on existing Branch 1 customer to Branch 2
                spoofed.BranchId = 2;
                b1UserDb.Entry(spoofed).State = EntityState.Modified;
                await b1UserDb.SaveChangesAsync();
            }

            await using (var verifyDb = CreateDbContext(dbName, branchId: 0, isSuperAdmin: true))
            {
                var saved = await verifyDb.Customers.SingleAsync(c => c.Id == 99);
                Assert.Equal(1, saved.BranchId);
            }
        }

        // ─── 5. Closing Fiscal Period Mid-Edit ────────────────────────────────

        [Fact]
        public async Task ClosingFiscalPeriodMidEdit_BlocksSavingUpdateAndDeleteOnPreviouslyLoadedOpenDocument()
        {
            var dbName = Guid.NewGuid().ToString("N");
            await using var db = CreateDbContext(dbName);
            await SeedBaseErpDataAsync(db);

            var userCtx = CreateUserContext(branchId: 1);
            var audit = new Mock<IAuditService>();
            var seq = new Mock<ICodeSequenceService>();
            var cache = new MemoryCache(new MemoryCacheOptions());
            var serialSvc = new SerialNumberService(db);
            var ttSvc = new TransactionTypeService(db, cache, userCtx.Object, audit.Object);
            var fpSvc = new FiscalPeriodService(db, audit.Object);
            var docSvc = new UniversalDocumentService(db, ttSvc, serialSvc, seq.Object, userCtx.Object, audit.Object, fpSvc);

            // Step 1: Create & post document while May 2026 (Period 5) is OPEN
            var createRes = await docSvc.CreateDocumentAsync(new DocumentHeaderDto
            {
                BranchId = 1,
                TransactionTypeId = 1,
                DocumentDate = new DateTime(2026, 5, 12),
                WarehouseId = 1,
                CurrencyId = 1,
                PaymentMethod = VoucherPaymentMethod.Cash,
                CashBankAccountId = 5,
                Lines = new List<DocumentLineDto>
                {
                    new() { ItemId = 1, UnitId = 1, Quantity = 4, UnitPrice = 100m }
                }
            }, "audit-user-1", postImmediately: true);
            Assert.True(createRes.Success, createRes.Message);
            int docId = createRes.DocumentId!.Value;

            // Step 2: User A loads document while Period 5 is still open
            var loadedDto = await docSvc.GetDocumentByIdAsync(docId);
            Assert.NotNull(loadedDto);
            loadedDto!.Notes = "تعديل بعد إغلاق الفترة";

            // Step 3: Admin closes Period 5 mid-edit
            var period5 = await db.FiscalPeriods.SingleAsync(p => p.Id == 5);
            period5.IsClosed = true;
            await db.SaveChangesAsync();

            // Step 4: User A tries to save update & delete -> BOTH must be rejected!
            var updateRes = await docSvc.UpdateDocumentAsync(loadedDto, "audit-user-1");
            Assert.False(updateRes.Success);
            Assert.Contains("مغلق", updateRes.Message);

            var deleteRes = await docSvc.DeleteDocumentAsync(docId, "audit-user-1");
            Assert.False(deleteRes.Success);
            Assert.Contains("مغلق", deleteRes.Message);

            // Verify state untouched in DB
            var persisted = await db.DocumentHeaders.AsNoTracking().SingleAsync(d => d.Id == docId);
            Assert.NotEqual("تعديل بعد إغلاق الفترة", persisted.Notes);
        }

        // ─── 6. Moving Average Cost & COGS Invariant ──────────────────────────

        [Fact]
        public async Task MovingAverageCost_PurchaseThenSaleThenSalesReturn_PreservesExpectedWeightedAverageAndCogs()
        {
            var dbName = Guid.NewGuid().ToString("N");
            await using var db = CreateDbContext(dbName);
            await SeedBaseErpDataAsync(db);

            var userCtx = CreateUserContext(branchId: 1);
            var audit = new Mock<IAuditService>();
            var seq = new Mock<ICodeSequenceService>();
            var cache = new MemoryCache(new MemoryCacheOptions());
            var serialSvc = new SerialNumberService(db);
            var ttSvc = new TransactionTypeService(db, cache, userCtx.Object, audit.Object);
            var fpSvc = new FiscalPeriodService(db, audit.Object);
            var costingSvc = new InventoryCostingService(db, audit.Object, fpSvc);
            var docSvc = new UniversalDocumentService(db, ttSvc, serialSvc, seq.Object, userCtx.Object, audit.Object, fpSvc, costingService: costingSvc);

            // Purchase 1: 10 units @ 100 = 1000
            var p1 = await docSvc.CreateDocumentAsync(new DocumentHeaderDto
            {
                BranchId = 1,
                TransactionTypeId = 1,
                DocumentDate = new DateTime(2026, 6, 1),
                WarehouseId = 1,
                CurrencyId = 1,
                PaymentMethod = VoucherPaymentMethod.Cash,
                CashBankAccountId = 5,
                Lines = new List<DocumentLineDto> { new() { ItemId = 1, UnitId = 1, Quantity = 10, UnitPrice = 100m } }
            }, "audit-user-1", postImmediately: true);
            Assert.True(p1.Success, p1.Message);

            // Purchase 2: 10 units @ 200 = 2000 -> total 20 units @ weighted avg 150
            var p2 = await docSvc.CreateDocumentAsync(new DocumentHeaderDto
            {
                BranchId = 1,
                TransactionTypeId = 1,
                DocumentDate = new DateTime(2026, 6, 2),
                WarehouseId = 1,
                CurrencyId = 1,
                PaymentMethod = VoucherPaymentMethod.Cash,
                CashBankAccountId = 5,
                Lines = new List<DocumentLineDto> { new() { ItemId = 1, UnitId = 1, Quantity = 10, UnitPrice = 200m } }
            }, "audit-user-1", postImmediately: true);
            Assert.True(p2.Success, p2.Message);

            var costAfterPurchases = await db.ItemWarehouseCosts.AsNoTracking().SingleAsync(c => c.ItemId == 1 && c.WarehouseId == 1);
            Assert.Equal(20m, costAfterPurchases.CurrentQuantity);
            Assert.Equal(150m, costAfterPurchases.MovingAverageCost);

            // Sale: 5 units (COGS = 5 * 150 = 750) -> 15 remaining @ 150
            var sale = await docSvc.CreateDocumentAsync(new DocumentHeaderDto
            {
                BranchId = 1,
                TransactionTypeId = 2,
                DocumentDate = new DateTime(2026, 6, 5),
                WarehouseId = 1,
                CurrencyId = 1,
                PartyType = DocumentPartyType.Customer,
                PartyId = 1,
                PaymentMethod = VoucherPaymentMethod.Cash,
                CashBankAccountId = 5,
                Lines = new List<DocumentLineDto> { new() { ItemId = 1, UnitId = 1, Quantity = 5, UnitPrice = 250m } }
            }, "audit-user-1", postImmediately: true);
            Assert.True(sale.Success, sale.Message);

            var costAfterSale = await db.ItemWarehouseCosts.AsNoTracking().SingleAsync(c => c.ItemId == 1 && c.WarehouseId == 1);
            Assert.Equal(15m, costAfterSale.CurrentQuantity);
            Assert.Equal(150m, costAfterSale.MovingAverageCost);

            var saleLineId = await db.DocumentLines.Where(l => l.DocumentHeaderId == sale.DocumentId!.Value).Select(l => l.Id).SingleAsync();

            // Sales Return linked to original sale line: 2 units -> 17 remaining @ 150
            var ret = await docSvc.CreateDocumentAsync(new DocumentHeaderDto
            {
                BranchId = 1,
                TransactionTypeId = 3,
                DocumentDate = new DateTime(2026, 6, 6),
                WarehouseId = 1,
                CurrencyId = 1,
                PartyType = DocumentPartyType.Customer,
                PartyId = 1,
                PaymentMethod = VoucherPaymentMethod.Cash,
                CashBankAccountId = 5,
                Lines = new List<DocumentLineDto>
                {
                    new() { ItemId = 1, UnitId = 1, Quantity = 2, UnitPrice = 250m, SourceDocumentLineId = saleLineId }
                }
            }, "audit-user-1", postImmediately: true);
            Assert.True(ret.Success, ret.Message);

            var costAfterReturn = await db.ItemWarehouseCosts.AsNoTracking().SingleAsync(c => c.ItemId == 1 && c.WarehouseId == 1);
            Assert.Equal(17m, costAfterReturn.CurrentQuantity);
            Assert.Equal(150m, costAfterReturn.MovingAverageCost);
            Assert.Equal(2550m, costAfterReturn.TotalCost);
        }
    }
}
