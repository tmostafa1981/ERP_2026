using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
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

namespace ERP.Tests.Unit
{
    public class AuditP3RemediationTests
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

        private static Mock<ICurrentUserContext> CreateUserContext(string userId, int companyId, int branchId, bool hasAllBranches)
        {
            var mock = new Mock<ICurrentUserContext>();
            mock.Setup(u => u.IsAuthenticated).Returns(true);
            mock.Setup(u => u.UserId).Returns(userId);
            mock.Setup(u => u.Username).Returns(userId);
            mock.Setup(u => u.CompanyId).Returns(companyId);
            mock.Setup(u => u.BranchId).Returns(branchId);
            mock.Setup(u => u.FiscalYearId).Returns(1);
            mock.Setup(u => u.HasAllBranches).Returns(hasAllBranches);
            mock.Setup(u => u.CanAccessBranch(It.IsAny<int>())).Returns<int>(b => hasAllBranches || b == branchId);
            mock.Setup(u => u.CanAccessCompany(It.IsAny<int>())).Returns<int>(c => hasAllBranches || c == companyId);
            return mock;
        }

        [Fact]
        public async Task LayoutContextService_ScopesCompaniesAndBranches_AndCachesByExpectedKeys()
        {
            using var db = CreateDbContext(Guid.NewGuid().ToString());
            db.Companies.AddRange(
                new Company { Id = 1, Code = "C1", Name = "Co1", NameAr = "شركة 1", IsActive = true },
                new Company { Id = 2, Code = "C2", Name = "Co2", NameAr = "شركة 2", IsActive = true });
            db.Branches.AddRange(
                new Branch { Id = 1, CompanyId = 1, Code = "B1", BranchCode = "B1", Name = "Br1", NameAr = "فرع 1", IsActive = true },
                new Branch { Id = 2, CompanyId = 1, Code = "B2", BranchCode = "B2", Name = "Br2", NameAr = "فرع 2", IsActive = true },
                new Branch { Id = 3, CompanyId = 2, Code = "B3", BranchCode = "B3", Name = "Br3", NameAr = "فرع 3", IsActive = true });
            db.FiscalYears.Add(new FiscalYear { Id = 1, Year = "2026", Name = "2026", StartDate = new DateTime(2026, 1, 1), EndDate = new DateTime(2026, 12, 31), IsActive = true });
            db.UserBranches.Add(new UserBranch { UserId = "u-single", BranchId = 1 });
            await db.SaveChangesAsync();

            using var cache = new MemoryCache(new MemoryCacheOptions());

            // Admin sees all companies & branches of current company
            var adminSvc = new LayoutContextService(db, CreateUserContext("u-admin", companyId: 1, branchId: 1, hasAllBranches: true).Object, cache);
            var adminCtx = await adminSvc.GetLayoutContextAsync();
            Assert.Single(adminCtx.ActiveFiscalYears);
            Assert.Equal(2, adminCtx.AllowedCompanies.Count);
            Assert.Equal(2, adminCtx.AllowedBranches.Count);
            Assert.True(cache.TryGetValue("layout_active_fiscal_years", out _));
            Assert.True(cache.TryGetValue("layout_companies_all", out _));
            Assert.True(cache.TryGetValue("layout_branches_all_1", out _));

            // Restricted user sees only assigned company & branch
            var userSvc = new LayoutContextService(db, CreateUserContext("u-single", companyId: 1, branchId: 1, hasAllBranches: false).Object, cache);
            var userCtx = await userSvc.GetLayoutContextAsync();
            Assert.Single(userCtx.AllowedCompanies);
            Assert.Single(userCtx.AllowedBranches);
            Assert.Equal(1, userCtx.AllowedBranches[0].Id);
            Assert.True(cache.TryGetValue("layout_companies_u-single", out _));
            Assert.True(cache.TryGetValue("layout_branches_u-single_1", out _));
        }

        [Fact]
        public async Task JournalPostingService_ValidatesPeriod_RoundsTotals_AndNumbersAtomically()
        {
            using var db = CreateDbContext(Guid.NewGuid().ToString());
            db.Companies.Add(new Company { Id = 1, Code = "C1", Name = "Co1", IsActive = true });
            db.Branches.Add(new Branch { Id = 1, CompanyId = 1, Code = "B1", BranchCode = "B1", Name = "Br1", IsActive = true });
            db.Currencies.Add(new Currency { Id = 1, Code = "EGP", NameAr = "جنيه", ExchangeRate = 1m, IsBaseCurrency = true, IsActive = true });
            db.FiscalYears.Add(new FiscalYear { Id = 1, Year = "2026", Name = "2026", StartDate = new DateTime(2026, 1, 1), EndDate = new DateTime(2026, 12, 31), IsActive = true, IsClosed = false });
            db.FiscalPeriods.AddRange(
                new FiscalPeriod { Id = 1, FiscalYearId = 1, PeriodNumber = 1, NameAr = "يناير", StartDate = new DateTime(2026, 1, 1), EndDate = new DateTime(2026, 1, 31), IsClosed = true },
                new FiscalPeriod { Id = 2, FiscalYearId = 1, PeriodNumber = 2, NameAr = "فبراير", StartDate = new DateTime(2026, 2, 1), EndDate = new DateTime(2026, 2, 28), IsClosed = false });
            db.GLAccounts.AddRange(
                new GLAccount { Id = 1, Code = "1101", NameAr = "خزينة", AccountCategory = AccountCategory.Assets, AccountNature = AccountNature.Debit, IsActive = true },
                new GLAccount { Id = 2, Code = "4101", NameAr = "إيراد", AccountCategory = AccountCategory.Revenues, AccountNature = AccountNature.Credit, IsActive = true });
            await db.SaveChangesAsync();

            var audit = new Mock<IAuditService>().Object;
            var svc = new JournalPostingService(
                db,
                new FiscalPeriodService(db, audit),
                new JournalEntryValidationService(db),
                new CodeSequenceService(db));

            // Closed period rejected
            var closedEntry = new JournalEntryHeader
            {
                BranchId = 1, FiscalYearId = 1, EntryDate = new DateTime(2026, 1, 15),
                Description = "Closed", SourceDocumentType = SourceDocumentType.ManualJV,
                Lines = new List<JournalEntryLine>
                {
                    new JournalEntryLine { LineNumber = 1, AccountId = 1, CurrencyId = 1, DebitLocal = 10m, DebitForeign = 10m, Description = "D" },
                    new JournalEntryLine { LineNumber = 2, AccountId = 2, CurrencyId = 1, CreditLocal = 10m, CreditForeign = 10m, Description = "C" }
                }
            };
            var closedRes = await svc.PostJournalEntryAsync(closedEntry, "u1", isManualAction: true);
            Assert.False(closedRes.Success);

            // Open period succeeds with MidpointRounding.AwayFromZero and sequential numbering
            var openEntry = new JournalEntryHeader
            {
                BranchId = 1, FiscalYearId = 1, EntryDate = new DateTime(2026, 2, 10),
                Description = "Open", SourceDocumentType = SourceDocumentType.ManualJV,
                Lines = new List<JournalEntryLine>
                {
                    new JournalEntryLine { LineNumber = 1, AccountId = 1, CurrencyId = 1, DebitLocal = 100.12345m, DebitForeign = 100.12345m, Description = "D" },
                    new JournalEntryLine { LineNumber = 2, AccountId = 2, CurrencyId = 1, CreditLocal = 100.12345m, CreditForeign = 100.12345m, Description = "C" }
                }
            };
            var openRes = await svc.PostJournalEntryAsync(openEntry, "u1", isManualAction: true);
            Assert.True(openRes.Success, openRes.Message);
            Assert.Equal("JV-1-2026-00001", openRes.Entry!.EntryNumber);
            Assert.Equal(100.1235m, openRes.Entry.TotalDebitLocal);
            Assert.Equal(JournalEntryStatus.Posted, openRes.Entry.Status);
        }

        [Fact]
        public void ApplicationAssembly_HasNoClosedXmlReference()
        {
            var refs = typeof(ILayoutContextService).Assembly.GetReferencedAssemblies();
            Assert.DoesNotContain(refs, r => r.Name != null && r.Name.Contains("ClosedXML", StringComparison.OrdinalIgnoreCase));
        }
    }
}
