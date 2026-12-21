using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using System.Threading.Tasks;
using ERP.Application.Interfaces;
using ERP.Domain.Entities;
using ERP.Domain.Enums;
using ERP.Infrastructure.Data;
using ERP.Infrastructure.Services;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Moq;
using Xunit;
using UnitEntity = ERP.Domain.Entities.Unit;

namespace ERP.Tests.Unit
{
    /// <summary>
    /// Real SQL Server integration tests executed ONLY against a disposable database
    /// on (localdb)\MSSQLLocalDB. Never touches appsettings.json or production SQL Server.
    /// </summary>
    public class SqlServerIsolatedIntegrationTests : IAsyncLifetime
    {
        private readonly string _dbName = $"ERP_AuditTest_{Guid.NewGuid():N}";
        private string _connectionString = string.Empty;

        private ErpDbContext CreateDbContext(int branchId = 1, bool isSuperAdmin = true)
        {
            AssertLocalDbSafetyGuard(_connectionString);

            var userMock = new Mock<ICurrentUserService>();
            userMock.Setup(u => u.BranchId).Returns(branchId);
            userMock.Setup(u => u.IsSuperAdmin).Returns(isSuperAdmin);
            userMock.Setup(u => u.IsAuthenticated).Returns(true);

            var options = new DbContextOptionsBuilder<ErpDbContext>()
                .UseSqlServer(_connectionString)
                .Options;

            return new ErpDbContext(options, userMock.Object);
        }

        private static void AssertLocalDbSafetyGuard(string cs)
        {
            if (string.IsNullOrWhiteSpace(cs) ||
                !cs.Contains("(localdb)", StringComparison.OrdinalIgnoreCase) ||
                !cs.Contains("ERP_AuditTest_", StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException("SAFETY ABORT: Integration tests may ONLY connect to a disposable (localdb) ERP_AuditTest_* database.");
            }
        }

        public async Task InitializeAsync()
        {
            _connectionString = $"Server=(localdb)\\MSSQLLocalDB;Database={_dbName};Trusted_Connection=True;TrustServerCertificate=True;MultipleActiveResultSets=false;";
            AssertLocalDbSafetyGuard(_connectionString);

            try
            {
                await using var db = CreateDbContext(branchId: 0, isSuperAdmin: true);
                // Uses EnsureCreatedAsync because fresh-DB MigrateAsync currently fails at
                // 20261010110743_AddDefaultPartiesAndCashAccountToTransactionType (TransactionTypes missing from migrations).
                await db.Database.EnsureCreatedAsync();
            }
            catch
            {
                await DisposeAsync();
                throw;
            }
        }

        public async Task DisposeAsync()
        {
            if (string.IsNullOrWhiteSpace(_connectionString))
                return;

            AssertLocalDbSafetyGuard(_connectionString);
            try
            {
                SqlConnection.ClearAllPools();
                await using var db = CreateDbContext(branchId: 0, isSuperAdmin: true);
                await db.Database.EnsureDeletedAsync();
            }
            catch
            {
                // Best-effort cleanup of disposable LocalDB database
            }
        }

        private async Task<(int CompanyId, int BranchId, int FiscalYearId, int CurrencyId, int TransactionTypeId)> SeedMinimalSqlGraphAsync(ErpDbContext db)
        {
            var company = new Company
            {
                Code = "TC01",
                Name = "Test Co",
                NameAr = "شركة اختبار",
                NameEn = "Test Co",
                IsActive = true
            };
            db.Companies.Add(company);
            await db.SaveChangesAsync();

            var branch = new Branch
            {
                CompanyId = company.Id,
                Code = "TB01",
                BranchCode = "TB01",
                Name = "Test Branch",
                NameAr = "فرع اختبار",
                NameEn = "Test Branch",
                IsActive = true
            };
            db.Branches.Add(branch);

            var currency = new Currency
            {
                Code = "EGP",
                NameAr = "جنيه مصري",
                NameEn = "EGP",
                Symbol = "ج.م",
                ExchangeRate = 1m,
                IsBaseCurrency = true,
                IsActive = true
            };
            db.Currencies.Add(currency);

            var fy = new FiscalYear
            {
                Year = "2026",
                Name = "2026",
                NameAr = "2026",
                StartDate = new DateTime(2026, 1, 1),
                EndDate = new DateTime(2026, 12, 31),
                IsActive = true,
                IsClosed = false
            };
            db.FiscalYears.Add(fy);
            await db.SaveChangesAsync();

            db.FiscalPeriods.Add(new FiscalPeriod
            {
                FiscalYearId = fy.Id,
                PeriodNumber = 1,
                NameAr = "يناير 2026",
                NameEn = "Jan 2026",
                StartDate = new DateTime(2026, 1, 1),
                EndDate = new DateTime(2026, 1, 31),
                IsClosed = false
            });

            var tt = new TransactionType
            {
                Code = "TSI",
                NameAr = "فاتورة بيع اختبار",
                NameEn = "Test Sales Invoice",
                Module = TransactionModule.Sales,
                BaseNature = DocumentBaseNature.Invoice,
                InventoryEffect = InventoryEffect.IssueStock,
                AccountingEffect = AccountingEffect.FullInvoiceAndCOGS,
                IsCashAllowed = true,
                IsCreditAllowed = true,
                IsActive = true
            };
            db.TransactionTypes.Add(tt);
            await db.SaveChangesAsync();

            return (company.Id, branch.Id, fy.Id, currency.Id, tt.Id);
        }

        [Fact]
        public async Task SqlServer_ModelSchemaCreatedCleanly_AndSixHardenedFKsAreNoAction()
        {
            await using var db = CreateDbContext(branchId: 0, isSuperAdmin: true);

            var conn = (SqlConnection)db.Database.GetDbConnection();
            await conn.OpenAsync();
            try
            {
                using (var countCmd = conn.CreateCommand())
                {
                    countCmd.CommandText = "SELECT COUNT(*) FROM sys.tables WHERE is_ms_shipped = 0";
                    var tableCount = Convert.ToInt32(await countCmd.ExecuteScalarAsync());
                    Assert.Equal(87, tableCount);
                }

                using var cmd = conn.CreateCommand();
                cmd.CommandText = @"
                    SELECT OBJECT_NAME(fk.parent_object_id) + '->' + OBJECT_NAME(fk.referenced_object_id) AS PairKey,
                           fk.delete_referential_action_desc
                    FROM sys.foreign_keys fk
                    WHERE (OBJECT_NAME(fk.parent_object_id) = 'ItemUnits' AND OBJECT_NAME(fk.referenced_object_id) = 'Items')
                       OR (OBJECT_NAME(fk.parent_object_id) = 'FiscalPeriods' AND OBJECT_NAME(fk.referenced_object_id) = 'FiscalYears')
                       OR (OBJECT_NAME(fk.parent_object_id) = 'ItemSerialMovements' AND OBJECT_NAME(fk.referenced_object_id) = 'ItemSerialNumbers')
                       OR (OBJECT_NAME(fk.parent_object_id) = 'AssetTransactions' AND OBJECT_NAME(fk.referenced_object_id) = 'FixedAssets')
                       OR (OBJECT_NAME(fk.parent_object_id) = 'LandedCostAllocations' AND OBJECT_NAME(fk.referenced_object_id) = 'ImportShipments')
                       OR (OBJECT_NAME(fk.parent_object_id) = 'OutgoingCheques' AND OBJECT_NAME(fk.referenced_object_id) = 'OutgoingChequeIssues')";

                var results = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                using var reader = await cmd.ExecuteReaderAsync();
                while (await reader.ReadAsync())
                {
                    results[reader.GetString(0)] = reader.GetString(1);
                }

                Assert.Equal(6, results.Count);
                foreach (var kv in results)
                {
                    Assert.Equal("NO_ACTION", kv.Value);
                }
            }
            finally
            {
                if (conn.State == ConnectionState.Open)
                    await conn.CloseAsync();
            }
        }

        [Fact]
        public async Task SqlServer_DeleteReferencedRecord_BlockedByForeignKeyRestrict()
        {
            await using var db = CreateDbContext(branchId: 0, isSuperAdmin: true);
            var (_, _, fyId, _, _) = await SeedMinimalSqlGraphAsync(db);

            // Attempt raw SQL delete on FiscalYear referenced by FiscalPeriod -> must hit SQL FK violation 547
            var ex = await Assert.ThrowsAsync<SqlException>(async () =>
            {
                await db.Database.ExecuteSqlRawAsync("DELETE FROM dbo.FiscalYears WHERE Id = {0}", fyId);
            });
            Assert.Equal(547, ex.Number);
        }

        [Fact]
        public async Task SqlServer_OptimisticConcurrency_RowVersionConflictThrowsDbUpdateConcurrencyException()
        {
            int branchId;
            await using (var seedDb = CreateDbContext(branchId: 0, isSuperAdmin: true))
            {
                var graph = await SeedMinimalSqlGraphAsync(seedDb);
                branchId = graph.BranchId;
            }

            await using var ctx1 = CreateDbContext(branchId: 0, isSuperAdmin: true);
            await using var ctx2 = CreateDbContext(branchId: 0, isSuperAdmin: true);

            var branchInCtx1 = await ctx1.Branches.SingleAsync(b => b.Id == branchId);
            var branchInCtx2 = await ctx2.Branches.SingleAsync(b => b.Id == branchId);

            // User 1 updates and commits first
            branchInCtx1.NameEn = "Updated By User 1";
            await ctx1.SaveChangesAsync();

            // User 2 tries to save with stale RowVersion -> must throw DbUpdateConcurrencyException
            branchInCtx2.NameEn = "Updated By User 2";
            await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => ctx2.SaveChangesAsync());
        }

        [Fact]
        public async Task SqlServer_UniqueConstraint_RejectsDuplicateDocumentNumberInSameBranchFyType()
        {
            await using var db = CreateDbContext(branchId: 0, isSuperAdmin: true);
            var (_, branchId, fyId, currencyId, ttId) = await SeedMinimalSqlGraphAsync(db);

            db.DocumentHeaders.Add(new DocumentHeader
            {
                BranchId = branchId,
                FiscalYearId = fyId,
                TransactionTypeId = ttId,
                DocumentNumber = "SI-UNIQ-0001",
                DocumentDate = new DateTime(2026, 1, 10),
                CurrencyId = currencyId,
                ExchangeRate = 1m,
                Status = DocumentStatus.Posted
            });
            await db.SaveChangesAsync();

            await using var db2 = CreateDbContext(branchId: 0, isSuperAdmin: true);
            db2.DocumentHeaders.Add(new DocumentHeader
            {
                BranchId = branchId,
                FiscalYearId = fyId,
                TransactionTypeId = ttId,
                DocumentNumber = "SI-UNIQ-0001",
                DocumentDate = new DateTime(2026, 1, 11),
                CurrencyId = currencyId,
                ExchangeRate = 1m,
                Status = DocumentStatus.Posted
            });

            var ex = await Assert.ThrowsAsync<DbUpdateException>(() => db2.SaveChangesAsync());
            var sqlEx = Assert.IsType<SqlException>(ex.InnerException);
            Assert.True(sqlEx.Number is 2601 or 2627, $"Expected SQL unique constraint error (2601/2627), got {sqlEx.Number}");
        }

        [Fact]
        public async Task SqlServer_ConcurrentCodeSequenceService_20ParallelTasksGenerate20UniqueSequentialCodes()
        {
            int branchId;
            await using (var seedDb = CreateDbContext(branchId: 0, isSuperAdmin: true))
            {
                var graph = await SeedMinimalSqlGraphAsync(seedDb);
                branchId = graph.BranchId;

                seedDb.CodeSequences.Add(new CodeSequence
                {
                    EntityName = "Customer",
                    BranchId = branchId,
                    Prefix = "CUS",
                    LastNumber = 0,
                    PaddingLength = 6,
                    IsAuto = true,
                    IsManualAllowed = true
                });
                await seedDb.SaveChangesAsync();
            }

            var generated = new ConcurrentBag<string>();
            var tasks = Enumerable.Range(0, 20).Select(_ => Task.Run(async () =>
            {
                await using var db = CreateDbContext(branchId: branchId, isSuperAdmin: false);
                var seq = new CodeSequenceService(db);
                var code = await seq.GetNextCodeAsync("Customer", branchId);
                generated.Add(code);
            }));

            await Task.WhenAll(tasks);

            Assert.Equal(20, generated.Count);
            Assert.Equal(20, generated.Distinct(StringComparer.OrdinalIgnoreCase).Count());
            Assert.Contains("TB01-C000001", generated);
            Assert.Contains("TB01-C000020", generated);
        }
    }
}
