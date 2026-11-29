using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using ERP.Application.DTOs;
using ERP.Application.Interfaces;
using ERP.Domain.Entities;
using ERP.Domain.Enums;
using ERP.Infrastructure.Data;
using ERP.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;
using Moq;
using Xunit;

namespace ERP.Tests.Unit
{
    public class TransactionNavigationServiceTests
    {
        private static ErpDbContext CreateDbContext(string dbName, ICurrentUserContext userContext)
        {
            var options = new DbContextOptionsBuilder<ErpDbContext>()
                .UseInMemoryDatabase(databaseName: dbName)
                .Options;
            return new ErpDbContext(options);
        }

        private static Mock<ICurrentUserContext> CreateUserContextMock(
            string userId = "user-1",
            int companyId = 1,
            int branchId = 1,
            int fiscalYearId = 1,
            bool hasAllBranches = false,
            params string[] permissions)
        {
            var permSet = new HashSet<string>(permissions, StringComparer.OrdinalIgnoreCase);
            var mock = new Mock<ICurrentUserContext>();
            mock.SetupGet(x => x.IsAuthenticated).Returns(true);
            mock.SetupGet(x => x.UserId).Returns(userId);
            mock.SetupGet(x => x.CompanyId).Returns(companyId);
            mock.SetupGet(x => x.BranchId).Returns(branchId);
            mock.SetupGet(x => x.BranchName).Returns($"Branch {branchId}");
            mock.SetupGet(x => x.FiscalYearId).Returns(fiscalYearId);
            mock.SetupGet(x => x.FiscalYearName).Returns($"FY-{fiscalYearId}");
            mock.SetupGet(x => x.HasAllBranches).Returns(hasAllBranches);
            mock.Setup(x => x.CanAccessCompany(It.IsAny<int>())).Returns<int>(cid => cid == companyId);
            mock.Setup(x => x.CanAccessBranch(It.IsAny<int>())).Returns<int>(bid => hasAllBranches || bid == branchId);
            mock.Setup(x => x.HasPermission(It.IsAny<string>())).Returns<string>(p => permSet.Contains(p));
            return mock;
        }

        private static Mock<ITransactionTypeService> CreateTtServiceMock(bool canView = true, bool canEdit = true)
        {
            var mock = new Mock<ITransactionTypeService>();
            mock.Setup(x => x.HasPermissionAsync(It.IsAny<string>(), It.IsAny<int>(), "view")).ReturnsAsync(canView);
            mock.Setup(x => x.HasPermissionAsync(It.IsAny<string>(), It.IsAny<int>(), "edit")).ReturnsAsync(canEdit);
            return mock;
        }

        private static async Task SeedBaseLookupsAsync(ErpDbContext db)
        {
            db.Companies.Add(new Company { Id = 1, Code = "C1", Name = "Main Co", NameAr = "الشركة الرئيسية", NameEn = "Main Co" });
            db.Branches.AddRange(
                new Branch { Id = 1, CompanyId = 1, Code = "B1", BranchCode = "B1", Name = "Branch 1", NameAr = "الفرع الأول", NameEn = "Branch 1" },
                new Branch { Id = 2, CompanyId = 1, Code = "B2", BranchCode = "B2", Name = "Branch 2", NameAr = "الفرع الثاني", NameEn = "Branch 2" });
            db.FiscalYears.AddRange(
                new FiscalYear { Id = 1, Year = "2026", Name = "2026", StartDate = new DateTime(2026, 1, 1), EndDate = new DateTime(2026, 12, 31), IsActive = true },
                new FiscalYear { Id = 2, Year = "2025", Name = "2025", StartDate = new DateTime(2025, 1, 1), EndDate = new DateTime(2025, 12, 31), IsActive = false });
            db.TransactionTypes.AddRange(
                new TransactionType { Id = 10, Code = "SI", NameAr = "فاتورة مبيعات", NameEn = "Sales Invoice", Module = TransactionModule.Sales },
                new TransactionType { Id = 20, Code = "PI", NameAr = "فاتورة مشتريات", NameEn = "Purchase Invoice", Module = TransactionModule.Purchase });
            await db.SaveChangesAsync();
        }

        [Fact]
        public async Task UniversalDocument_KeysetNavigation_RespectsDateThenIdOrderingAndBoundaries()
        {
            var userMock = CreateUserContextMock(branchId: 1, fiscalYearId: 1);
            var ttMock = CreateTtServiceMock(canView: true, canEdit: true);
            await using var db = CreateDbContext(nameof(UniversalDocument_KeysetNavigation_RespectsDateThenIdOrderingAndBoundaries), userMock.Object);
            await SeedBaseLookupsAsync(db);

            // Seed 4 docs in Branch 1, FY 1, Type 10 (two on same date to test tie-breaking by Id)
            db.DocumentHeaders.AddRange(
                new DocumentHeader { Id = 101, BranchId = 1, FiscalYearId = 1, TransactionTypeId = 10, DocumentNumber = "SI-1-2026-00001", DocumentDate = new DateTime(2026, 1, 10) },
                new DocumentHeader { Id = 102, BranchId = 1, FiscalYearId = 1, TransactionTypeId = 10, DocumentNumber = "SI-1-2026-00002", DocumentDate = new DateTime(2026, 1, 15) },
                new DocumentHeader { Id = 103, BranchId = 1, FiscalYearId = 1, TransactionTypeId = 10, DocumentNumber = "SI-1-2026-00003", DocumentDate = new DateTime(2026, 1, 15) },
                new DocumentHeader { Id = 104, BranchId = 1, FiscalYearId = 1, TransactionTypeId = 10, DocumentNumber = "SI-1-2026-00004", DocumentDate = new DateTime(2026, 1, 20) },
                // Noise in other branch / other FY / other Type (must be excluded)
                new DocumentHeader { Id = 201, BranchId = 2, FiscalYearId = 1, TransactionTypeId = 10, DocumentNumber = "SI-2-2026-00001", DocumentDate = new DateTime(2026, 1, 1) },
                new DocumentHeader { Id = 202, BranchId = 1, FiscalYearId = 2, TransactionTypeId = 10, DocumentNumber = "SI-1-2025-00001", DocumentDate = new DateTime(2025, 12, 1) },
                new DocumentHeader { Id = 203, BranchId = 1, FiscalYearId = 1, TransactionTypeId = 20, DocumentNumber = "PI-1-2026-00001", DocumentDate = new DateTime(2026, 1, 12) }
            );
            await db.SaveChangesAsync();

            var svc = new TransactionNavigationService(db, userMock.Object, ttMock.Object);

            // At First (101)
            var state1 = await svc.GetNavigationStateAsync(new TransactionNavigationRequestDto
            {
                EntityKind = TransactionEntityKind.UniversalDocument,
                CurrentId = 101,
                TransactionTypeId = 10
            });
            Assert.True(state1.Authorized);
            Assert.True(state1.IsFirst);
            Assert.False(state1.HasPrevious);
            Assert.True(state1.HasNext);
            Assert.Equal(101, state1.FirstId);
            Assert.Null(state1.PreviousId);
            Assert.Equal(102, state1.NextId);
            Assert.Equal(104, state1.LastId);

            // At Middle same-date (102) -> Prev=101, Next=103
            var state2 = await svc.GetNavigationStateAsync(new TransactionNavigationRequestDto
            {
                EntityKind = TransactionEntityKind.UniversalDocument,
                CurrentId = 102,
                TransactionTypeId = 10
            });
            Assert.Equal(101, state2.PreviousId);
            Assert.Equal(103, state2.NextId);

            // At Middle same-date (103) -> Prev=102, Next=104
            var state3 = await svc.GetNavigationStateAsync(new TransactionNavigationRequestDto
            {
                EntityKind = TransactionEntityKind.UniversalDocument,
                CurrentId = 103,
                TransactionTypeId = 10
            });
            Assert.Equal(102, state3.PreviousId);
            Assert.Equal(104, state3.NextId);

            // At Last (104)
            var state4 = await svc.GetNavigationStateAsync(new TransactionNavigationRequestDto
            {
                EntityKind = TransactionEntityKind.UniversalDocument,
                CurrentId = 104,
                TransactionTypeId = 10
            });
            Assert.True(state4.IsLast);
            Assert.True(state4.HasPrevious);
            Assert.False(state4.HasNext);
            Assert.Equal(103, state4.PreviousId);
            Assert.Null(state4.NextId);

            // On Create screen (CurrentId = null) -> Previous jumps to Last (104)
            var createState = await svc.GetNavigationStateAsync(new TransactionNavigationRequestDto
            {
                EntityKind = TransactionEntityKind.UniversalDocument,
                CurrentId = null,
                TransactionTypeId = 10
            });
            Assert.Equal(101, createState.FirstId);
            Assert.Equal(104, createState.PreviousId);
            Assert.Null(createState.NextId);
            Assert.Equal(104, createState.LastId);
        }

        [Fact]
        public async Task UniversalDocument_Search_RespectsBranchFiscalYearAndTypeIsolation()
        {
            var userMock = CreateUserContextMock(branchId: 1, fiscalYearId: 1);
            var ttMock = CreateTtServiceMock(canView: true, canEdit: false);
            await using var db = CreateDbContext(nameof(UniversalDocument_Search_RespectsBranchFiscalYearAndTypeIsolation), userMock.Object);
            await SeedBaseLookupsAsync(db);

            db.DocumentHeaders.AddRange(
                new DocumentHeader { Id = 1, BranchId = 1, FiscalYearId = 1, TransactionTypeId = 10, DocumentNumber = "SI-1-2026-00015", DocumentDate = new DateTime(2026, 2, 1) },
                new DocumentHeader { Id = 2, BranchId = 2, FiscalYearId = 1, TransactionTypeId = 10, DocumentNumber = "SI-2-2026-00099", DocumentDate = new DateTime(2026, 2, 2) },
                new DocumentHeader { Id = 3, BranchId = 1, FiscalYearId = 2, TransactionTypeId = 10, DocumentNumber = "SI-1-2025-00077", DocumentDate = new DateTime(2025, 2, 2) },
                new DocumentHeader { Id = 4, BranchId = 1, FiscalYearId = 1, TransactionTypeId = 20, DocumentNumber = "PI-1-2026-00055", DocumentDate = new DateTime(2026, 2, 2) }
            );
            await db.SaveChangesAsync();

            var svc = new TransactionNavigationService(db, userMock.Object, ttMock.Object);

            // Exact match in scope
            var foundExact = await svc.SearchByNumberAsync(TransactionEntityKind.UniversalDocument, "SI-1-2026-00015", transactionTypeId: 10);
            Assert.True(foundExact.Found);
            Assert.Equal(1, foundExact.DocumentId);
            Assert.Equal("/Documents/Details/1", foundExact.TargetUrl);

            // Numeric suffix match in scope
            var foundSuffix = await svc.SearchByNumberAsync(TransactionEntityKind.UniversalDocument, "15", transactionTypeId: 10);
            Assert.True(foundSuffix.Found);
            Assert.Equal(1, foundSuffix.DocumentId);

            // Other branch -> NOT found
            var otherBranch = await svc.SearchByNumberAsync(TransactionEntityKind.UniversalDocument, "SI-2-2026-00099", transactionTypeId: 10);
            Assert.False(otherBranch.Found);

            // Other fiscal year -> NOT found
            var otherFy = await svc.SearchByNumberAsync(TransactionEntityKind.UniversalDocument, "SI-1-2025-00077", transactionTypeId: 10);
            Assert.False(otherFy.Found);

            // Other transaction type -> NOT found
            var otherType = await svc.SearchByNumberAsync(TransactionEntityKind.UniversalDocument, "PI-1-2026-00055", transactionTypeId: 10);
            Assert.False(otherType.Found);

            // Direct state access to another branch's DocumentId -> Unauthorized
            var unauthorizedBranchState = await svc.GetNavigationStateAsync(new TransactionNavigationRequestDto
            {
                EntityKind = TransactionEntityKind.UniversalDocument,
                CurrentId = 2,
                TransactionTypeId = 10
            });
            Assert.False(unauthorizedBranchState.Authorized);
        }

        [Fact]
        public async Task Permissions_DeniedWhenUserLacksViewPermission()
        {
            var userMock = CreateUserContextMock(branchId: 1, fiscalYearId: 1); // No permissions granted
            var ttMock = CreateTtServiceMock(canView: false, canEdit: false);
            await using var db = CreateDbContext(nameof(Permissions_DeniedWhenUserLacksViewPermission), userMock.Object);
            await SeedBaseLookupsAsync(db);

            var svc = new TransactionNavigationService(db, userMock.Object, ttMock.Object);

            var docState = await svc.GetNavigationStateAsync(new TransactionNavigationRequestDto
            {
                EntityKind = TransactionEntityKind.UniversalDocument,
                TransactionTypeId = 10
            });
            Assert.False(docState.Authorized);

            var jvState = await svc.GetNavigationStateAsync(new TransactionNavigationRequestDto
            {
                EntityKind = TransactionEntityKind.JournalEntry
            });
            Assert.False(jvState.Authorized);

            var voucherSearch = await svc.SearchByNumberAsync(TransactionEntityKind.CashBankVoucher, "RV-1", voucherType: (int)VoucherType.Receipt);
            Assert.False(voucherSearch.Found);
        }

        [Fact]
        public async Task CashBankVoucher_And_JournalEntry_NavigationAndSearch_WorkIndependently()
        {
            var userMock = CreateUserContextMock(
                branchId: 1,
                fiscalYearId: 1,
                permissions: new[] { "Cash.ReceiptVoucher.View", "Accounting.JournalVoucher.View", "Accounting.JournalVoucher.Edit" });
            var ttMock = CreateTtServiceMock();
            await using var db = CreateDbContext(nameof(CashBankVoucher_And_JournalEntry_NavigationAndSearch_WorkIndependently), userMock.Object);
            await SeedBaseLookupsAsync(db);

            db.VoucherHeaders.AddRange(
                new VoucherHeader { Id = 11, BranchId = 1, FiscalYearId = 1, VoucherType = VoucherType.Receipt, VoucherNumber = "RV-1-2026-00001", VoucherDate = new DateTime(2026, 3, 1) },
                new VoucherHeader { Id = 12, BranchId = 1, FiscalYearId = 1, VoucherType = VoucherType.Receipt, VoucherNumber = "RV-1-2026-00002", VoucherDate = new DateTime(2026, 3, 2) },
                new VoucherHeader { Id = 13, BranchId = 1, FiscalYearId = 1, VoucherType = VoucherType.Payment, VoucherNumber = "PV-1-2026-00001", VoucherDate = new DateTime(2026, 3, 1) }
            );
            db.JournalEntryHeaders.AddRange(
                new JournalEntryHeader { Id = 31, BranchId = 1, FiscalYearId = 1, EntryNumber = "JV-1-2026-00001", EntryDate = new DateTime(2026, 3, 1), SourceDocumentType = SourceDocumentType.ManualJV },
                new JournalEntryHeader { Id = 32, BranchId = 1, FiscalYearId = 1, EntryNumber = "JV-1-2026-00002", EntryDate = new DateTime(2026, 3, 5), SourceDocumentType = SourceDocumentType.SalesInvoice }
            );
            await db.SaveChangesAsync();

            var svc = new TransactionNavigationService(db, userMock.Object, ttMock.Object);

            // Receipt voucher must NOT cross into Payment voucher
            var rvState = await svc.GetNavigationStateAsync(new TransactionNavigationRequestDto
            {
                EntityKind = TransactionEntityKind.CashBankVoucher,
                CurrentId = 11,
                VoucherType = (int)VoucherType.Receipt
            });
            Assert.Equal(11, rvState.FirstId);
            Assert.Equal(12, rvState.NextId);
            Assert.Equal(12, rvState.LastId);

            // JournalEntry in Edit mode: manual JV links to Edit, auto JV links to Details
            var jvState = await svc.GetNavigationStateAsync(new TransactionNavigationRequestDto
            {
                EntityKind = TransactionEntityKind.JournalEntry,
                CurrentId = 31,
                Mode = "Edit"
            });
            Assert.Equal("/JournalEntries/Edit/31", jvState.FirstUrl);
            Assert.Equal("/JournalEntries/Details/32", jvState.NextUrl);
        }

        [Fact]
        public async Task HighVolumeDataset_And_ConcurrentUsers_PerformFastKeysetNavigation()
        {
            const int totalDocs = 3000;
            var seedUser = CreateUserContextMock(branchId: 1, fiscalYearId: 1);
            var dbName = nameof(HighVolumeDataset_And_ConcurrentUsers_PerformFastKeysetNavigation);

            await using (var seedDb = CreateDbContext(dbName, seedUser.Object))
            {
                await SeedBaseLookupsAsync(seedDb);
                var baseDate = new DateTime(2026, 1, 1);
                var batch = new List<DocumentHeader>(totalDocs);
                for (int i = 1; i <= totalDocs; i++)
                {
                    int branchId = (i % 2 == 0) ? 2 : 1;
                    batch.Add(new DocumentHeader
                    {
                        Id = i,
                        BranchId = branchId,
                        FiscalYearId = 1,
                        TransactionTypeId = 10,
                        DocumentNumber = $"SI-{branchId}-2026-{i:D5}",
                        DocumentDate = baseDate.AddDays(i / 10)
                    });
                }
                seedDb.DocumentHeaders.AddRange(batch);
                await seedDb.SaveChangesAsync();
            }

            var ttMock = CreateTtServiceMock(canView: true, canEdit: true);
            var sw = Stopwatch.StartNew();

            // Simulate 10 concurrent users across Branch 1 and Branch 2 navigating simultaneously
            var tasks = Enumerable.Range(0, 10).Select(async workerIdx =>
            {
                int branchId = (workerIdx % 2 == 0) ? 1 : 2;
                var user = CreateUserContextMock(userId: $"u-{workerIdx}", branchId: branchId, fiscalYearId: 1);
                await using var db = CreateDbContext(dbName, user.Object);
                var svc = new TransactionNavigationService(db, user.Object, ttMock.Object);

                int targetId = branchId == 1 ? 1501 : 1502;
                var nav = await svc.GetNavigationStateAsync(new TransactionNavigationRequestDto
                {
                    EntityKind = TransactionEntityKind.UniversalDocument,
                    CurrentId = targetId,
                    TransactionTypeId = 10
                });

                Assert.True(nav.Authorized);
                Assert.True(nav.HasPrevious);
                Assert.True(nav.HasNext);
                Assert.Equal(targetId - 2, nav.PreviousId);
                Assert.Equal(targetId + 2, nav.NextId);
            });

            await Task.WhenAll(tasks);
            sw.Stop();

            Assert.True(sw.ElapsedMilliseconds < 5000, $"Concurrent Keyset navigation took too long: {sw.ElapsedMilliseconds}ms");
        }
    }
}
