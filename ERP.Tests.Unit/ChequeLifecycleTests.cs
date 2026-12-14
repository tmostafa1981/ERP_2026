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
using Moq;
using Xunit;

namespace ERP.Tests.Unit
{
    public class ChequeLifecycleTests : IDisposable
    {
        private readonly ErpDbContext _db;
        private readonly Mock<ICurrentUserContext> _userMock;
        private readonly Mock<ICurrentUserService> _dbUserMock;
        private readonly Mock<IAuditService> _auditMock;
        private readonly Mock<ICodeSequenceService> _codeSeqMock;
        private readonly IFiscalPeriodService _fiscalPeriodService;
        private readonly IJournalEntryValidationService _validationService;
        private readonly IChequeService _chequeService;

        private readonly Company _company;
        private readonly Branch _branch1;
        private readonly Branch _branch2;
        private readonly FiscalYear _fy2026;
        private readonly FiscalPeriod _periodOpen;
        private readonly FiscalPeriod _periodClosed;
        private readonly Currency _egp;
        private readonly GLAccount _portfolioAcc;
        private readonly GLAccount _underCollectionAcc;
        private readonly GLAccount _bankAcc;
        private readonly GLAccount _cashboxAcc;
        private readonly GLAccount _custControlAcc;
        private readonly Customer _customer;
        private int _seqCounter = 1;

        public ChequeLifecycleTests()
        {
            var options = new DbContextOptionsBuilder<ErpDbContext>()
                .UseInMemoryDatabase(Guid.NewGuid().ToString())
                .ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning))
                .Options;

            _userMock = new Mock<ICurrentUserContext>();
            _userMock.Setup(u => u.UserId).Returns("USR-TEST");
            _userMock.Setup(u => u.Username).Returns("TestUser");
            _userMock.Setup(u => u.BranchId).Returns(1);
            _userMock.Setup(u => u.HasAllBranches).Returns(false);

            _dbUserMock = new Mock<ICurrentUserService>();
            _dbUserMock.Setup(u => u.BranchId).Returns(1);
            _dbUserMock.Setup(u => u.IsSuperAdmin).Returns(false);

            _db = new ErpDbContext(options, _dbUserMock.Object);
            _auditMock = new Mock<IAuditService>();
            _codeSeqMock = new Mock<ICodeSequenceService>();
            _codeSeqMock.Setup(c => c.GetNextCodeAsync(It.IsAny<string>(), It.IsAny<int?>()))
                .ReturnsAsync((string entity, int? b) => $"{entity.Substring(0, 3).ToUpper()}-{_seqCounter++:D5}");

            _fiscalPeriodService = new FiscalPeriodService(_db, _auditMock.Object);
            _validationService = new JournalEntryValidationService(_db);
            _chequeService = new ChequeService(_db, _userMock.Object, _auditMock.Object, _codeSeqMock.Object, _fiscalPeriodService, _validationService);

            _company = new Company { Id = 1, Code = "C1", NameAr = "الشركة", NameEn = "Co", IsActive = true };
            _branch1 = new Branch { Id = 1, CompanyId = 1, Code = "BR1", BranchCode = "BR1", NameAr = "فرع 1", NameEn = "Br1", IsActive = true };
            _branch2 = new Branch { Id = 2, CompanyId = 1, Code = "BR2", BranchCode = "BR2", NameAr = "فرع 2", NameEn = "Br2", IsActive = true };
            _fy2026 = new FiscalYear { Id = 1, Year = "2026", NameAr = "2026", NameEn = "2026", StartDate = new DateTime(2026, 1, 1), EndDate = new DateTime(2026, 12, 31), IsActive = true, IsClosed = false };
            _periodOpen = new FiscalPeriod { Id = 1, FiscalYearId = 1, PeriodNumber = 11, NameAr = "نوفمبر", NameEn = "Nov", StartDate = new DateTime(2026, 11, 1), EndDate = new DateTime(2026, 11, 30), IsClosed = false };
            _periodClosed = new FiscalPeriod { Id = 2, FiscalYearId = 1, PeriodNumber = 10, NameAr = "أكتوبر", NameEn = "Oct", StartDate = new DateTime(2026, 10, 1), EndDate = new DateTime(2026, 10, 31), IsClosed = true };
            _egp = new Currency { Id = 1, Code = "EGP", NameAr = "جنيه", NameEn = "EGP", IsBaseCurrency = true, IsActive = true };

            _portfolioAcc = new GLAccount { Id = 1, Code = "11010301", NameAr = "حافظة الشيكات", NameEn = "Portfolio", IsActive = true, IsGroup = false, AccountCategory = AccountCategory.Assets, AccountNature = AccountNature.Debit };
            _underCollectionAcc = new GLAccount { Id = 2, Code = "11010302", NameAr = "شيكات تحت التحصيل", NameEn = "Under Collection", IsActive = true, IsGroup = false, AccountCategory = AccountCategory.Assets, AccountNature = AccountNature.Debit };
            _bankAcc = new GLAccount { Id = 3, Code = "11010201", NameAr = "البنك الأهلي", NameEn = "NBE", IsActive = true, IsGroup = false, SubLedgerType = SubLedgerType.Bank, AccountCategory = AccountCategory.Assets, AccountNature = AccountNature.Debit };
            _cashboxAcc = new GLAccount { Id = 4, Code = "11010101", NameAr = "الخزينة الرئيسية", NameEn = "Cashbox", IsActive = true, IsGroup = false, SubLedgerType = SubLedgerType.Bank, AccountCategory = AccountCategory.Assets, AccountNature = AccountNature.Debit };
            _custControlAcc = new GLAccount { Id = 5, Code = "110201", NameAr = "العملاء", NameEn = "AR", IsActive = true, IsGroup = false, IsControlAccount = true, SubLedgerType = SubLedgerType.Customer, AccountCategory = AccountCategory.Assets, AccountNature = AccountNature.Debit };

            _customer = new Customer { Id = 1, BranchId = 1, Code = "CUS-01", NameAr = "عميل اختبار", NameEn = "Test Cust", CustomerCategoryId = 1, IsActive = true };

            _db.Companies.Add(_company);
            _db.Branches.AddRange(_branch1, _branch2);
            _db.FiscalYears.Add(_fy2026);
            _db.FiscalPeriods.AddRange(_periodOpen, _periodClosed);
            _db.Currencies.Add(_egp);
            _db.GLAccounts.AddRange(_portfolioAcc, _underCollectionAcc, _bankAcc, _cashboxAcc, _custControlAcc);
            _db.CustomerCategories.Add(new CustomerCategory { Id = 1, BranchId = 1, Code = "CAT-01", NameAr = "عام", NameEn = "General", ControlAccountId = _custControlAcc.Id, IsActive = true });
            _db.Customers.Add(_customer);
            _db.SystemSettings.AddRange(
                new SystemSetting { SettingKey = "Cheques.PortfolioAccountCode", SettingValue = "11010301" },
                new SystemSetting { SettingKey = "Cheques.UnderCollectionAccountCode", SettingValue = "11010302" }
            );
            _db.SaveChanges();
        }

        private Cheque SeedCheque(decimal amount = 100000m, int branchId = 1)
        {
            var vh = new VoucherHeader
            {
                BranchId = branchId,
                FiscalYearId = 1,
                VoucherType = VoucherType.Receipt,
                VoucherNumber = $"RV-{_seqCounter++:D5}",
                VoucherDate = new DateTime(2026, 11, 10),
                CashBankAccountId = _portfolioAcc.Id,
                CurrencyId = 1,
                ExchangeRate = 1m,
                TotalAmountForeign = amount,
                TotalAmountLocal = amount,
                Status = VoucherStatus.Posted
            };
            _db.VoucherHeaders.Add(vh);
            _db.SaveChanges();

            var vl = new VoucherLine
            {
                VoucherHeaderId = vh.Id,
                LineNumber = 1,
                LineType = VoucherLineType.Customer,
                SubLedgerId = _customer.Id,
                AccountId = _custControlAcc.Id,
                AmountForeign = amount,
                AmountLocal = amount,
                PaymentMethod = VoucherPaymentMethod.Cheque,
                ChequeNumber = $"CHQ-{_seqCounter++}",
                DueDate = new DateTime(2026, 11, 25),
                ChequeStatus = ChequeStatus.InPortfolio
            };
            _db.VoucherLines.Add(vl);
            _db.SaveChanges();

            var cheque = new Cheque
            {
                BranchId = branchId,
                FiscalYearId = 1,
                VoucherHeaderId = vh.Id,
                VoucherLineId = vl.Id,
                CustomerId = _customer.Id,
                CustomerAccountId = _custControlAcc.Id,
                ReceivedAccountId = _portfolioAcc.Id,
                ChequeNumber = vl.ChequeNumber!,
                DueDate = vl.DueDate!.Value,
                CurrencyId = 1,
                ExchangeRate = 1m,
                OriginalAmountForeign = amount,
                OriginalAmountLocal = amount,
                RemainingAmountForeign = amount,
                RemainingAmountLocal = amount,
                Status = ChequeStatus.InPortfolio
            };
            _db.Cheques.Add(cheque);
            _db.SaveChanges();
            return cheque;
        }

        [Fact]
        public async Task FullCycle_DepositAndFullCollection_ShouldUpdateStatusAndCreateCorrectJournalEntries()
        {
            var cheque = SeedCheque(100000m);

            var depRes = await _chequeService.DepositChequesAsync(new CreateChequeDepositDto
            {
                DepositDate = new DateTime(2026, 11, 15),
                BankAccountId = _bankAcc.Id,
                ChequeIds = new List<int> { cheque.Id }
            });
            Assert.True(depRes.Success, depRes.Message);

            var afterDep = await _chequeService.GetChequeDetailsAsync(cheque.Id);
            Assert.NotNull(afterDep);
            Assert.Equal(ChequeStatus.Deposited, afterDep!.Status);
            Assert.Equal(100000m, afterDep.RemainingAmountForeign);

            // Deposit JV must debit UnderCollection (11010302) and credit Portfolio (11010301), NOT Bank or Customer
            var depJv = await _db.JournalEntryHeaders.Include(j => j.Lines).FirstAsync(j => j.Id == depRes.JournalEntryHeaderId);
            Assert.Contains(depJv.Lines, l => l.AccountId == _underCollectionAcc.Id && l.DebitLocal == 100000m);
            Assert.Contains(depJv.Lines, l => l.AccountId == _portfolioAcc.Id && l.CreditLocal == 100000m);
            Assert.DoesNotContain(depJv.Lines, l => l.AccountId == _bankAcc.Id || l.AccountId == _custControlAcc.Id);

            // Full Collection on Bank
            var colRes = await _chequeService.CollectChequeAsync(new CreateChequeCollectionDto
            {
                ChequeId = cheque.Id,
                CollectionDate = new DateTime(2026, 11, 20),
                CollectionMethod = ChequeCollectionMethod.Bank,
                TargetAccountId = _bankAcc.Id,
                AmountForeign = 100000m
            });
            Assert.True(colRes.Success, colRes.Message);

            var afterCol = await _chequeService.GetChequeDetailsAsync(cheque.Id);
            Assert.Equal(ChequeStatus.FullyCollected, afterCol!.Status);
            Assert.Equal(0m, afterCol.RemainingAmountForeign);
            Assert.Equal(100000m, afterCol.CollectedAmountForeign);

            var colJv = await _db.JournalEntryHeaders.Include(j => j.Lines).FirstAsync(j => j.Id == colRes.JournalEntryHeaderId);
            Assert.Contains(colJv.Lines, l => l.AccountId == _bankAcc.Id && l.DebitLocal == 100000m);
            Assert.Contains(colJv.Lines, l => l.AccountId == _underCollectionAcc.Id && l.CreditLocal == 100000m);
            Assert.DoesNotContain(colJv.Lines, l => l.AccountId == _custControlAcc.Id);
        }

        [Fact]
        public async Task PartialCollection_MultiplePaymentsOnBankAndCashbox_ShouldTrackRemainingAndCreateThreeJVs()
        {
            var cheque = SeedCheque(100000m);
            await _chequeService.DepositChequesAsync(new CreateChequeDepositDto
            {
                DepositDate = new DateTime(2026, 11, 11),
                BankAccountId = _bankAcc.Id,
                ChequeIds = new List<int> { cheque.Id }
            });

            var c1 = await _chequeService.CollectChequeAsync(new CreateChequeCollectionDto
            {
                ChequeId = cheque.Id,
                CollectionDate = new DateTime(2026, 11, 12),
                CollectionMethod = ChequeCollectionMethod.Bank,
                TargetAccountId = _bankAcc.Id,
                AmountForeign = 40000m
            });
            Assert.True(c1.Success);

            var d1 = await _chequeService.GetChequeDetailsAsync(cheque.Id);
            Assert.Equal(ChequeStatus.PartiallyCollected, d1!.Status);
            Assert.Equal(60000m, d1.RemainingAmountForeign);

            var c2 = await _chequeService.CollectChequeAsync(new CreateChequeCollectionDto
            {
                ChequeId = cheque.Id,
                CollectionDate = new DateTime(2026, 11, 14),
                CollectionMethod = ChequeCollectionMethod.Cashbox,
                TargetAccountId = _cashboxAcc.Id,
                AmountForeign = 20000m
            });
            Assert.True(c2.Success);

            var d2 = await _chequeService.GetChequeDetailsAsync(cheque.Id);
            Assert.Equal(ChequeStatus.PartiallyCollected, d2!.Status);
            Assert.Equal(40000m, d2.RemainingAmountForeign);

            var c3 = await _chequeService.CollectChequeAsync(new CreateChequeCollectionDto
            {
                ChequeId = cheque.Id,
                CollectionDate = new DateTime(2026, 11, 16),
                CollectionMethod = ChequeCollectionMethod.Bank,
                TargetAccountId = _bankAcc.Id,
                AmountForeign = 40000m
            });
            Assert.True(c3.Success);

            var d3 = await _chequeService.GetChequeDetailsAsync(cheque.Id);
            Assert.Equal(ChequeStatus.FullyCollected, d3!.Status);
            Assert.Equal(0m, d3.RemainingAmountForeign);
            Assert.Equal(100000m, d3.CollectedAmountForeign);
            Assert.Equal(100000m, d3.OriginalAmountForeign);
            Assert.Equal(3, d3.Collections.Count);
        }

        [Fact]
        public async Task OverCollection_AndInvalidStatusCollection_ShouldBeRejected()
        {
            var cheque = SeedCheque(50000m);

            var zeroRes = await _chequeService.CollectChequeAsync(new CreateChequeCollectionDto
            {
                ChequeId = cheque.Id,
                CollectionDate = new DateTime(2026, 11, 15),
                CollectionMethod = ChequeCollectionMethod.Bank,
                TargetAccountId = _bankAcc.Id,
                AmountForeign = 0m
            });
            Assert.False(zeroRes.Success);

            var overRes = await _chequeService.CollectChequeAsync(new CreateChequeCollectionDto
            {
                ChequeId = cheque.Id,
                CollectionDate = new DateTime(2026, 11, 15),
                CollectionMethod = ChequeCollectionMethod.Bank,
                TargetAccountId = _bankAcc.Id,
                AmountForeign = 60000m
            });
            Assert.False(overRes.Success);

            // Cancel a second cheque and verify cancelled status cannot be collected
            var cancelledCheque = SeedCheque(15000m);
            await _chequeService.CancelChequeAsync(cancelledCheque.Id, "إلغاء اختباري");
            var cancelledRes = await _chequeService.CollectChequeAsync(new CreateChequeCollectionDto
            {
                ChequeId = cancelledCheque.Id,
                CollectionDate = new DateTime(2026, 11, 15),
                CollectionMethod = ChequeCollectionMethod.Bank,
                TargetAccountId = _bankAcc.Id,
                AmountForeign = 15000m
            });
            Assert.False(cancelledRes.Success);

            // Direct collection from InPortfolio (without prior deposit) should credit Portfolio (_portfolioAcc)
            var directColRes = await _chequeService.CollectChequeAsync(new CreateChequeCollectionDto
            {
                ChequeId = cheque.Id,
                CollectionDate = new DateTime(2026, 11, 15),
                CollectionMethod = ChequeCollectionMethod.Bank,
                TargetAccountId = _bankAcc.Id,
                AmountForeign = 50000m
            });
            Assert.True(directColRes.Success, directColRes.Message);

            var secondRes = await _chequeService.CollectChequeAsync(new CreateChequeCollectionDto
            {
                ChequeId = cheque.Id,
                CollectionDate = new DateTime(2026, 11, 16),
                CollectionMethod = ChequeCollectionMethod.Bank,
                TargetAccountId = _bankAcc.Id,
                AmountForeign = 1000m
            });
            Assert.False(secondRes.Success);
        }

        [Fact]
        public async Task ReturnCheque_AfterPartialCollection_ShouldReverseAndReopenBalance()
        {
            var cheque = SeedCheque(100000m);
            await _chequeService.DepositChequesAsync(new CreateChequeDepositDto
            {
                DepositDate = new DateTime(2026, 11, 11),
                BankAccountId = _bankAcc.Id,
                ChequeIds = new List<int> { cheque.Id }
            });
            var col = await _chequeService.CollectChequeAsync(new CreateChequeCollectionDto
            {
                ChequeId = cheque.Id,
                CollectionDate = new DateTime(2026, 11, 12),
                CollectionMethod = ChequeCollectionMethod.Bank,
                TargetAccountId = _bankAcc.Id,
                AmountForeign = 40000m
            });
            Assert.True(col.Success);

            // Attempt return > collected
            var badRet = await _chequeService.ReturnChequeAsync(new CreateChequeReturnDto
            {
                ChequeId = cheque.Id,
                ChequeCollectionId = col.OperationId,
                ReturnDate = new DateTime(2026, 11, 15),
                ReturnReason = "مرتجع",
                AmountForeign = 50000m,
                ReopenChequeBalance = true
            });
            Assert.False(badRet.Success);

            // Valid return of 40,000
            var ret = await _chequeService.ReturnChequeAsync(new CreateChequeReturnDto
            {
                ChequeId = cheque.Id,
                ChequeCollectionId = col.OperationId,
                ReturnDate = new DateTime(2026, 11, 15),
                ReturnReason = "عدم كفاية الرصيد",
                AmountForeign = 40000m,
                ReopenChequeBalance = true
            });
            Assert.True(ret.Success, ret.Message);

            var details = await _chequeService.GetChequeDetailsAsync(cheque.Id);
            Assert.Equal(ChequeStatus.Deposited, details!.Status);
            Assert.Equal(40000m, details.ReturnedAmountForeign);
            Assert.Equal(100000m, details.RemainingAmountForeign);
        }

        [Fact]
        public async Task ClosedFiscalPeriod_ShouldRejectCollection()
        {
            var cheque = SeedCheque(25000m);
            var res = await _chequeService.CollectChequeAsync(new CreateChequeCollectionDto
            {
                ChequeId = cheque.Id,
                CollectionDate = new DateTime(2026, 10, 15), // Closed period
                CollectionMethod = ChequeCollectionMethod.Bank,
                TargetAccountId = _bankAcc.Id,
                AmountForeign = 25000m
            });
            Assert.False(res.Success);
        }

        [Fact]
        public async Task BranchIsolation_ShouldPreventOperatingOnOtherBranchCheque()
        {
            _dbUserMock.Setup(u => u.IsSuperAdmin).Returns(true);
            var chequeBranch2 = SeedCheque(30000m, branchId: 2);
            _dbUserMock.Setup(u => u.IsSuperAdmin).Returns(false);
            Assert.Equal(2, chequeBranch2.BranchId);

            var res = await _chequeService.CollectChequeAsync(new CreateChequeCollectionDto
            {
                ChequeId = chequeBranch2.Id,
                CollectionDate = new DateTime(2026, 11, 15),
                CollectionMethod = ChequeCollectionMethod.Bank,
                TargetAccountId = _bankAcc.Id,
                AmountForeign = 30000m
            });
            Assert.False(res.Success);
        }

        [Fact]
        public async Task ReceiveIncomingCheques_MultiCheque_ShouldCreateReceiptAndPostToPortfolioWithoutVoucher()
        {
            var res = await _chequeService.ReceiveIncomingChequesAsync(new CreateIncomingChequeReceiptDto
            {
                ReceiptDate = new DateTime(2026, 11, 10),
                CustomerId = _customer.Id,
                CurrencyId = _egp.Id,
                ExchangeRate = 1m,
                Notes = "استلام شيكين",
                Cheques = new List<CreateIncomingChequeLineDto>
                {
                    new() { ChequeNumber = "INC-1001", BankName = "البنك الأهلي", BankBranchName = "المعادي", DueDate = new DateTime(2026, 12, 1), AmountForeign = 25000m },
                    new() { ChequeNumber = "INC-1002", BankName = "بنك مصر", DueDate = new DateTime(2026, 12, 15), AmountForeign = 15000m }
                }
            });

            Assert.True(res.Success, res.Message);
            Assert.NotNull(res.OperationId);
            Assert.NotNull(res.JournalEntryHeaderId);

            var details = await _chequeService.GetIncomingReceiptDetailsAsync(res.OperationId!.Value);
            Assert.NotNull(details);
            Assert.Equal(2, details!.Cheques.Count);
            Assert.Equal(40000m, details.TotalAmountForeign);
            Assert.All(details.Cheques, c =>
            {
                Assert.Null(c.VoucherHeaderId);
                Assert.Equal(ChequeStatus.Received, c.Status);
            });

            var jv = await _db.JournalEntryHeaders.Include(j => j.Lines).FirstOrDefaultAsync(j => j.Id == res.JournalEntryHeaderId);
            Assert.NotNull(jv);
            Assert.Equal(SourceDocumentType.IncomingChequeReceipt, jv!.SourceDocumentType);
            Assert.Equal(40000m, jv.TotalDebitLocal);
            Assert.Equal(40000m, jv.TotalCreditLocal);
            Assert.Contains(jv.Lines, l => l.AccountId == _portfolioAcc.Id && l.DebitLocal == 40000m);
            Assert.Contains(jv.Lines, l => l.AccountId == _custControlAcc.Id && l.CreditLocal == 40000m && l.SubLedgerType == SubLedgerType.Customer && l.SubLedgerId == _customer.Id);

            var dupRes = await _chequeService.ReceiveIncomingChequesAsync(new CreateIncomingChequeReceiptDto
            {
                ReceiptDate = new DateTime(2026, 11, 11),
                CustomerId = _customer.Id,
                CurrencyId = _egp.Id,
                Cheques = new List<CreateIncomingChequeLineDto>
                {
                    new() { ChequeNumber = "INC-1001", BankName = "البنك الأهلي", DueDate = new DateTime(2026, 12, 1), AmountForeign = 1000m }
                }
            });
            Assert.False(dupRes.Success);
        }

        [Fact]
        public async Task ReceiveIncomingCheques_OtherBranchCustomer_ShouldBeRejected()
        {
            _dbUserMock.Setup(u => u.IsSuperAdmin).Returns(true);
            var otherCust = new Customer { Id = 99, BranchId = 2, Code = "CUS-BR2", NameAr = "عميل فرع 2", NameEn = "Br2 Cust", CustomerCategoryId = 1, IsActive = true };
            _db.Customers.Add(otherCust);
            await _db.SaveChangesAsync();
            _dbUserMock.Setup(u => u.IsSuperAdmin).Returns(false);

            var res = await _chequeService.ReceiveIncomingChequesAsync(new CreateIncomingChequeReceiptDto
            {
                ReceiptDate = new DateTime(2026, 11, 10),
                CustomerId = otherCust.Id,
                CurrencyId = _egp.Id,
                Cheques = new List<CreateIncomingChequeLineDto>
                {
                    new() { ChequeNumber = "INC-BR2-01", BankName = "CIB", DueDate = new DateTime(2026, 12, 1), AmountForeign = 5000m }
                }
            });

            Assert.False(res.Success);
        }

        [Fact]
        public async Task ReturnCheque_FullCollectionReturnWithReopen_ShouldRestoreDepositedStatus()
        {
            var cheque = SeedCheque(100000m);
            await _chequeService.DepositChequesAsync(new CreateChequeDepositDto
            {
                DepositDate = new DateTime(2026, 11, 11),
                BankAccountId = _bankAcc.Id,
                ChequeIds = new List<int> { cheque.Id }
            });

            var colRes = await _chequeService.CollectChequeAsync(new CreateChequeCollectionDto
            {
                ChequeId = cheque.Id,
                CollectionDate = new DateTime(2026, 11, 12),
                CollectionMethod = ChequeCollectionMethod.Bank,
                TargetAccountId = _bankAcc.Id,
                AmountForeign = 40000m
            });
            Assert.True(colRes.Success);

            var retRes = await _chequeService.ReturnChequeAsync(new CreateChequeReturnDto
            {
                ChequeId = cheque.Id,
                ChequeCollectionId = colRes.OperationId,
                ReturnDate = new DateTime(2026, 11, 15),
                ReturnReason = "عدم كفاية الرصيد",
                AmountForeign = 40000m,
                ReopenChequeBalance = true
            });
            Assert.True(retRes.Success, retRes.Message);

            var details = await _chequeService.GetChequeDetailsAsync(cheque.Id);
            Assert.Equal(ChequeStatus.Deposited, details!.Status);
            Assert.Equal(100000m, details.RemainingAmountForeign);
        }

        [Fact]
        public async Task ReturnCheque_UncollectedDepositedCheque_ShouldReverseDepositAndRejectOverReturn()
        {
            var cheque = SeedCheque(60000m);
            await _chequeService.DepositChequesAsync(new CreateChequeDepositDto
            {
                DepositDate = new DateTime(2026, 11, 11),
                BankAccountId = _bankAcc.Id,
                ChequeIds = new List<int> { cheque.Id }
            });

            var overRet = await _chequeService.ReturnChequeAsync(new CreateChequeReturnDto
            {
                ChequeId = cheque.Id,
                ReturnDate = new DateTime(2026, 11, 15),
                ReturnReason = "توقيع غير مطابق",
                AmountForeign = 70000m
            });
            Assert.False(overRet.Success);

            var retRes = await _chequeService.ReturnChequeAsync(new CreateChequeReturnDto
            {
                ChequeId = cheque.Id,
                ReturnDate = new DateTime(2026, 11, 15),
                ReturnReason = "توقيع غير مطابق",
                AmountForeign = 60000m,
                ReopenChequeBalance = false
            });
            Assert.True(retRes.Success, retRes.Message);

            var details = await _chequeService.GetChequeDetailsAsync(cheque.Id);
            Assert.Equal(ChequeStatus.Returned, details!.Status);
            Assert.Equal(0m, details.RemainingAmountForeign);
            Assert.Equal(60000m, details.ReturnedAmountForeign);
        }

        [Fact]
        public async Task CollectCheque_BlockedAccountPermission_ShouldBeRejectedServerSide()
        {
            var cheque = SeedCheque(30000m);
            await _chequeService.DepositChequesAsync(new CreateChequeDepositDto
            {
                DepositDate = new DateTime(2026, 11, 11),
                BankAccountId = _bankAcc.Id,
                ChequeIds = new List<int> { cheque.Id }
            });

            _db.AccountPermissions.Add(new AccountPermission
            {
                UserId = "USR-TEST",
                AccountId = _cashboxAcc.Id,
                CanView = true,
                CanPost = false
            });
            await _db.SaveChangesAsync();

            var colRes = await _chequeService.CollectChequeAsync(new CreateChequeCollectionDto
            {
                ChequeId = cheque.Id,
                CollectionDate = new DateTime(2026, 11, 12),
                CollectionMethod = ChequeCollectionMethod.Cashbox,
                TargetAccountId = _cashboxAcc.Id,
                AmountForeign = 10000m
            });
            Assert.False(colRes.Success);
        }

        [Fact]
        public async Task BatchCollectCheques_ShouldCollectMultipleChequesWithIndependentJVs()
        {
            var chq1 = SeedCheque(25000m);
            var chq2 = SeedCheque(35000m);

            await _chequeService.DepositChequesAsync(new CreateChequeDepositDto
            {
                DepositDate = new DateTime(2026, 11, 11),
                BankAccountId = _bankAcc.Id,
                ChequeIds = new List<int> { chq1.Id }
            });

            var batchRes = await _chequeService.BatchCollectChequesAsync(new BatchCollectChequesDto
            {
                CollectionDate = new DateTime(2026, 11, 15),
                CollectionMethod = ChequeCollectionMethod.Bank,
                TargetAccountId = _bankAcc.Id,
                Notes = "تحصيل مجمع اختباري",
                Items = new List<BatchCollectChequeLineDto>
                {
                    new() { ChequeId = chq1.Id, AmountForeign = 25000m },
                    new() { ChequeId = chq2.Id, AmountForeign = 15000m }
                }
            });

            Assert.True(batchRes.Success, batchRes.Message);
            Assert.Equal(2, batchRes.CollectedCount);
            Assert.Equal(40000m, batchRes.TotalCollectedForeign);
            Assert.Equal(2, batchRes.JournalEntryIds.Count);
            Assert.Equal(2, batchRes.JournalEntryIds.Distinct().Count());

            var d1 = await _chequeService.GetChequeDetailsAsync(chq1.Id);
            var d2 = await _chequeService.GetChequeDetailsAsync(chq2.Id);
            Assert.Equal(ChequeStatus.FullyCollected, d1!.Status);
            Assert.Equal(0m, d1.RemainingAmountForeign);
            Assert.Equal(ChequeStatus.PartiallyCollected, d2!.Status);
            Assert.Equal(20000m, d2.RemainingAmountForeign);
        }

        [Fact]
        public async Task EditIncomingCheque_ShouldUpdateChequeAndSyncReceiptJV_AndRejectAfterDeposit()
        {
            var recRes = await _chequeService.ReceiveIncomingChequesAsync(new CreateIncomingChequeReceiptDto
            {
                ReceiptDate = new DateTime(2026, 11, 10),
                CustomerId = _customer.Id,
                CurrencyId = _egp.Id,
                Notes = "استلام للتعديل",
                Cheques = new List<CreateIncomingChequeLineDto>
                {
                    new()
                    {
                        ChequeNumber = "EDIT-IN-001",
                        DueDate = new DateTime(2026, 12, 1),
                        BankName = "بنك مصر",
                        DrawerName = "الساحب الأصلي",
                        AmountForeign = 10000m
                    }
                }
            });
            Assert.True(recRes.Success, recRes.Message);

            var altRecAcc = new GLAccount
            {
                Code = "11010399",
                NameAr = "أوراق قبض بديل",
                NameEn = "Alt Notes Receivable",
                AccountCategory = AccountCategory.Assets,
                AccountNature = AccountNature.Debit,
                IsActive = true,
                IsGroup = false,
                CurrencyId = _egp.Id
            };
            _db.GLAccounts.Add(altRecAcc);
            await _db.SaveChangesAsync();

            var cheque = await _db.Cheques.FirstAsync(c => c.ChequeNumber == "EDIT-IN-001");
            var editRes = await _chequeService.EditChequeAsync(new EditChequeDto
            {
                ChequeId = cheque.Id,
                ChequeNumber = "EDIT-IN-001-MOD",
                ChequeDate = new DateTime(2026, 11, 9),
                DueDate = new DateTime(2026, 12, 15),
                BankName = "البنك التجاري الدولي",
                DrawerName = "الساحب المعدل",
                ReceivedAccountId = altRecAcc.Id,
                OriginalAmountForeign = 12500m,
                Notes = "تم التعديل"
            });
            Assert.True(editRes.Success, editRes.Message);

            var updated = await _db.Cheques.AsNoTracking().FirstAsync(c => c.Id == cheque.Id);
            Assert.Equal("EDIT-IN-001-MOD", updated.ChequeNumber);
            Assert.Equal(12500m, updated.OriginalAmountForeign);
            Assert.Equal(12500m, updated.RemainingAmountForeign);
            Assert.Equal("الساحب المعدل", updated.DrawerName);
            Assert.Equal(altRecAcc.Id, updated.ReceivedAccountId);

            var receipt = await _db.IncomingChequeReceipts.AsNoTracking().FirstAsync(r => r.Id == updated.IncomingChequeReceiptId!.Value);
            Assert.Equal(12500m, receipt.TotalAmountLocal);
            Assert.Equal(altRecAcc.Id, receipt.ReceivedAccountId);
            var jv = await _db.JournalEntryHeaders.Include(j => j.Lines).AsNoTracking().FirstAsync(j => j.Id == receipt.JournalEntryHeaderId!.Value);
            Assert.Equal(12500m, jv.TotalDebitLocal);
            Assert.Contains(jv.Lines, l => l.DebitLocal == 12500m && l.AccountId == altRecAcc.Id);
            Assert.Contains(jv.Lines, l => l.CreditLocal == 12500m);

            // Collect cheque, then edit must be rejected
            var colRes = await _chequeService.CollectChequeAsync(new CreateChequeCollectionDto
            {
                ChequeId = cheque.Id,
                CollectionDate = new DateTime(2026, 11, 12),
                CollectionMethod = ChequeCollectionMethod.Bank,
                TargetAccountId = _bankAcc.Id,
                AmountForeign = 5000m
            });
            Assert.True(colRes.Success, colRes.Message);

            var postColEdit = await _chequeService.EditChequeAsync(new EditChequeDto
            {
                ChequeId = cheque.Id,
                ChequeNumber = "EDIT-FAIL",
                DueDate = new DateTime(2026, 12, 20),
                BankName = "بنك مصر",
                OriginalAmountForeign = 13000m
            });
            Assert.False(postColEdit.Success);
        }

        [Fact]
        public async Task ReceiveIncomingCheque_ReturnToCustomer_DebitsCustomerAndCreditsPortfolio()
        {
            var recRes = await _chequeService.ReceiveIncomingChequesAsync(new CreateIncomingChequeReceiptDto
            {
                ReceiptDate = new DateTime(2026, 11, 10),
                CustomerId = _customer.Id,
                Cheques = new List<CreateIncomingChequeLineDto>
                {
                    new()
                    {
                        ChequeNumber = "CHQ-RET-CUST-1",
                        DueDate = new DateTime(2026, 12, 10),
                        BankName = "بنك مصر",
                        AmountForeign = 25000m
                    }
                }
            });
            Assert.True(recRes.Success, recRes.Message);

            var cheque = await _db.Cheques.FirstAsync(c => c.ChequeNumber == "CHQ-RET-CUST-1");
            var retRes = await _chequeService.ReturnChequeAsync(new CreateChequeReturnDto
            {
                ChequeId = cheque.Id,
                ReturnDate = new DateTime(2026, 11, 15),
                ReturnReason = "مرتجع على حساب العميل",
                AmountForeign = 25000m,
                ReturnToCustomer = true
            });
            Assert.True(retRes.Success, retRes.Message);
            Assert.True(retRes.JournalEntryHeaderId.HasValue);

            var updated = await _chequeService.GetChequeDetailsAsync(cheque.Id);
            Assert.Equal(ChequeStatus.Returned, updated!.Status);
            Assert.Equal(0m, updated.RemainingAmountForeign);

            var jv = await _db.JournalEntryHeaders.Include(j => j.Lines)
                .FirstOrDefaultAsync(j => j.Id == retRes.JournalEntryHeaderId!.Value);
            Assert.NotNull(jv);
            Assert.Equal(25000m, jv!.TotalDebitLocal);
            Assert.Equal(25000m, jv.TotalCreditLocal);
            Assert.Contains(jv.Lines, l => l.AccountId == (_customer.FinancialAccountId ?? 5) && l.SubLedgerType == SubLedgerType.Customer && l.SubLedgerId == _customer.Id && l.DebitLocal == 25000m);
            Assert.Contains(jv.Lines, l => l.AccountId == _portfolioAcc.Id && l.CreditLocal == 25000m);
        }

        [Fact]
        public async Task CancelIncomingReceipt_ShouldCancelAllChequesAndReverseJV_AndRejectIfDeposited()
        {
            var recRes = await _chequeService.ReceiveIncomingChequesAsync(new CreateIncomingChequeReceiptDto
            {
                ReceiptDate = new DateTime(2026, 11, 10),
                CustomerId = _customer.Id,
                Cheques = new List<CreateIncomingChequeLineDto>
                {
                    new() { ChequeNumber = "CHQ-CAN-1", DueDate = new DateTime(2026, 12, 10), BankName = "بنك مصر", AmountForeign = 10000m },
                    new() { ChequeNumber = "CHQ-CAN-2", DueDate = new DateTime(2026, 12, 15), BankName = "بنك مصر", AmountForeign = 15000m }
                }
            });
            Assert.True(recRes.Success, recRes.Message);

            var cancelRes = await _chequeService.CancelIncomingReceiptAsync(recRes.OperationId!.Value, "تسجيل بالخطأ");
            Assert.True(cancelRes.Success, cancelRes.Message);
            Assert.NotNull(cancelRes.JournalEntryHeaderId);

            var cheques = await _db.Cheques.AsNoTracking()
                .Where(c => c.IncomingChequeReceiptId == recRes.OperationId.Value)
                .ToListAsync();
            Assert.Equal(2, cheques.Count);
            Assert.All(cheques, c =>
            {
                Assert.Equal(ChequeStatus.Cancelled, c.Status);
                Assert.Equal(0m, c.RemainingAmountForeign);
            });

            var revJv = await _db.JournalEntryHeaders.Include(j => j.Lines).AsNoTracking()
                .FirstAsync(j => j.Id == cancelRes.JournalEntryHeaderId!.Value);
            Assert.Equal(25000m, revJv.TotalDebitLocal);
            Assert.Contains(revJv.Lines, l => l.SubLedgerType == SubLedgerType.Customer && l.DebitLocal == 25000m);
            Assert.Contains(revJv.Lines, l => l.AccountId == _portfolioAcc.Id && l.CreditLocal == 25000m);

            // Second receipt with 1 deposited cheque must reject CancelIncomingReceiptAsync
            var rec2 = await _chequeService.ReceiveIncomingChequesAsync(new CreateIncomingChequeReceiptDto
            {
                ReceiptDate = new DateTime(2026, 11, 11),
                CustomerId = _customer.Id,
                Cheques = new List<CreateIncomingChequeLineDto>
                {
                    new() { ChequeNumber = "CHQ-CAN-DEP", DueDate = new DateTime(2026, 12, 18), BankName = "بنك مصر", AmountForeign = 5000m }
                }
            });
            Assert.True(rec2.Success, rec2.Message);
            var depChq = await _db.Cheques.FirstAsync(c => c.ChequeNumber == "CHQ-CAN-DEP");
            var depRes = await _chequeService.DepositChequesAsync(new CreateChequeDepositDto
            {
                DepositDate = new DateTime(2026, 11, 12),
                BankAccountId = _bankAcc.Id,
                ChequeIds = new List<int> { depChq.Id }
            });
            Assert.True(depRes.Success, depRes.Message);

            var failCancel = await _chequeService.CancelIncomingReceiptAsync(rec2.OperationId!.Value, "محاولة إلغاء بعد الإيداع");
            Assert.False(failCancel.Success);
        }

        [Fact]
        public async Task DeleteIncomingReceipt_AndDeleteCheque_ShouldRemoveUnoperatedEntitiesAndJV()
        {
            // 1. Delete single cheque -> removes cheque, receipt, and JV completely
            var rec1 = await _chequeService.ReceiveIncomingChequesAsync(new CreateIncomingChequeReceiptDto
            {
                ReceiptDate = new DateTime(2026, 11, 10),
                CustomerId = _customer.Id,
                Cheques = new List<CreateIncomingChequeLineDto>
                {
                    new() { ChequeNumber = "CHQ-DEL-1", DueDate = new DateTime(2026, 12, 10), BankName = "بنك مصر", AmountForeign = 8000m }
                }
            });
            Assert.True(rec1.Success, rec1.Message);
            var chq1 = await _db.Cheques.FirstAsync(c => c.ChequeNumber == "CHQ-DEL-1");
            int jv1Id = rec1.JournalEntryHeaderId!.Value;

            var delChqRes = await _chequeService.DeleteChequeAsync(chq1.Id);
            Assert.True(delChqRes.Success, delChqRes.Message);
            Assert.False(await _db.Cheques.AnyAsync(c => c.Id == chq1.Id));
            Assert.False(await _db.IncomingChequeReceipts.AnyAsync(r => r.Id == rec1.OperationId!.Value));
            Assert.False(await _db.JournalEntryHeaders.AnyAsync(j => j.Id == jv1Id));

            // 2. Delete entire multi-cheque receipt -> removes all cheques, receipt, and JV
            var rec2 = await _chequeService.ReceiveIncomingChequesAsync(new CreateIncomingChequeReceiptDto
            {
                ReceiptDate = new DateTime(2026, 11, 11),
                CustomerId = _customer.Id,
                Cheques = new List<CreateIncomingChequeLineDto>
                {
                    new() { ChequeNumber = "CHQ-DEL-2A", DueDate = new DateTime(2026, 12, 12), BankName = "بنك مصر", AmountForeign = 4000m },
                    new() { ChequeNumber = "CHQ-DEL-2B", DueDate = new DateTime(2026, 12, 15), BankName = "بنك مصر", AmountForeign = 6000m }
                }
            });
            Assert.True(rec2.Success, rec2.Message);
            int jv2Id = rec2.JournalEntryHeaderId!.Value;

            var delRecRes = await _chequeService.DeleteIncomingReceiptAsync(rec2.OperationId!.Value);
            Assert.True(delRecRes.Success, delRecRes.Message);
            Assert.False(await _db.IncomingChequeReceipts.AnyAsync(r => r.Id == rec2.OperationId.Value));
            Assert.False(await _db.Cheques.AnyAsync(c => c.IncomingChequeReceiptId == rec2.OperationId.Value));
            Assert.False(await _db.JournalEntryHeaders.AnyAsync(j => j.Id == jv2Id));
        }

        [Fact]
        public async Task ForeignCurrencyCheque_ShouldCollectAtRecordedChequeExchangeRate_EvenWhenProgramRateChanges()
        {
            var usd = new Currency
            {
                Id = 2,
                Code = "USD",
                NameAr = "دولار أمريكي",
                NameEn = "USD",
                ExchangeRate = 55.0000m,
                IsBaseCurrency = false,
                IsActive = true
            };
            var usdBankAcc = new GLAccount
            {
                Id = 60,
                Code = "11010260",
                NameAr = "بنك دولار",
                NameEn = "USD Bank",
                IsActive = true,
                IsGroup = false,
                CurrencyId = usd.Id,
                SubLedgerType = SubLedgerType.Bank,
                AccountCategory = AccountCategory.Assets,
                AccountNature = AccountNature.Debit
            };
            var egpBankAcc = new GLAccount
            {
                Id = 61,
                Code = "11010261",
                NameAr = "بنك مصري",
                NameEn = "EGP Bank",
                IsActive = true,
                IsGroup = false,
                CurrencyId = _egp.Id,
                SubLedgerType = SubLedgerType.Bank,
                AccountCategory = AccountCategory.Assets,
                AccountNature = AccountNature.Debit
            };
            _db.Currencies.Add(usd);
            _db.GLAccounts.AddRange(usdBankAcc, egpBankAcc);
            await _db.SaveChangesAsync();

            var recRes = await _chequeService.ReceiveIncomingChequesAsync(new CreateIncomingChequeReceiptDto
            {
                ReceiptDate = new DateTime(2026, 11, 10),
                CustomerId = _customer.Id,
                CurrencyId = usd.Id,
                ExchangeRate = 55.0000m,
                Cheques = new List<CreateIncomingChequeLineDto>
                {
                    new() { ChequeNumber = "CHQ-USD-1", DueDate = new DateTime(2026, 12, 10), BankName = "CIB", AmountForeign = 10000m },
                    new() { ChequeNumber = "CHQ-USD-2", DueDate = new DateTime(2026, 12, 12), BankName = "CIB", AmountForeign = 2000m }
                }
            });
            Assert.True(recRes.Success, recRes.Message);

            var cheques = await _db.Cheques
                .Where(c => c.IncomingChequeReceiptId == recRes.OperationId!.Value)
                .OrderBy(c => c.Id)
                .ToListAsync();
            Assert.Equal(2, cheques.Count);
            var chq1 = cheques[0];
            var chq2 = cheques[1];

            // Simulate program currency rate changing after receipt
            usd.ExchangeRate = 60.0000m;
            await _db.SaveChangesAsync();

            // 1. Partial collection (4,000 USD) into EGP bank account must use cheque's recorded rate (55), not 60
            var col1 = await _chequeService.CollectChequeAsync(new CreateChequeCollectionDto
            {
                ChequeId = chq1.Id,
                CollectionDate = new DateTime(2026, 11, 15),
                CollectionMethod = ChequeCollectionMethod.Bank,
                TargetAccountId = egpBankAcc.Id,
                AmountForeign = 4000m
            });
            Assert.True(col1.Success, col1.Message);

            var col1Entity = await _db.ChequeCollections.FirstAsync(c => c.Id == col1.OperationId!.Value);
            Assert.Equal(55.0000m, col1Entity.ExchangeRate);
            Assert.Equal(220000m, col1Entity.AmountLocal);

            var col1Jv = await _db.JournalEntryHeaders.Include(j => j.Lines).FirstAsync(j => j.Id == col1.JournalEntryHeaderId!.Value);
            Assert.Equal(220000m, col1Jv.TotalDebitLocal);
            Assert.Equal(220000m, col1Jv.TotalCreditLocal);
            Assert.Contains(col1Jv.Lines, l => l.AccountId == egpBankAcc.Id && l.CurrencyId == _egp.Id && l.ExchangeRate == 1.0m && l.DebitForeign == 220000m && l.DebitLocal == 220000m);
            Assert.Contains(col1Jv.Lines, l => l.AccountId == _portfolioAcc.Id && l.CurrencyId == usd.Id && l.ExchangeRate == 55.0000m && l.CreditForeign == 4000m && l.CreditLocal == 220000m);

            // 2. Remaining full collection (6,000 USD) into USD bank account must also use 55 and zero out RemainingAmountLocal
            var col2 = await _chequeService.CollectChequeAsync(new CreateChequeCollectionDto
            {
                ChequeId = chq1.Id,
                CollectionDate = new DateTime(2026, 11, 16),
                CollectionMethod = ChequeCollectionMethod.Bank,
                TargetAccountId = usdBankAcc.Id,
                AmountForeign = 6000m
            });
            Assert.True(col2.Success, col2.Message);

            var chq1After = await _db.Cheques.AsNoTracking().FirstAsync(c => c.Id == chq1.Id);
            Assert.Equal(ChequeStatus.FullyCollected, chq1After.Status);
            Assert.Equal(0m, chq1After.RemainingAmountForeign);
            Assert.Equal(0m, chq1After.RemainingAmountLocal);
            Assert.Equal(550000m, chq1After.CollectedAmountLocal);

            var col2Jv = await _db.JournalEntryHeaders.Include(j => j.Lines).FirstAsync(j => j.Id == col2.JournalEntryHeaderId!.Value);
            Assert.Equal(330000m, col2Jv.TotalDebitLocal);
            Assert.Contains(col2Jv.Lines, l => l.AccountId == usdBankAcc.Id && l.CurrencyId == usd.Id && l.ExchangeRate == 55.0000m && l.DebitForeign == 6000m && l.DebitLocal == 330000m);

            // 3. Batch collection of chq2 (2,000 USD) must also use 55, not 60
            var batchRes = await _chequeService.BatchCollectChequesAsync(new BatchCollectChequesDto
            {
                CollectionDate = new DateTime(2026, 11, 17),
                CollectionMethod = ChequeCollectionMethod.Bank,
                TargetAccountId = egpBankAcc.Id,
                Items = new List<BatchCollectChequeLineDto>
                {
                    new() { ChequeId = chq2.Id, AmountForeign = 2000m }
                }
            });
            Assert.True(batchRes.Success, batchRes.Message);

            var chq2After = await _db.Cheques.AsNoTracking().FirstAsync(c => c.Id == chq2.Id);
            Assert.Equal(ChequeStatus.FullyCollected, chq2After.Status);
            Assert.Equal(0m, chq2After.RemainingAmountLocal);
            Assert.Equal(110000m, chq2After.CollectedAmountLocal);
        }

        [Fact]
        public async Task ForeignCurrencyCheque_WhenCollectionRateOverridden_ShouldPostFxGainOrLossAndCloseChequeAtRecordedRate()
        {
            var usd = new Currency
            {
                Id = 3,
                Code = "USD",
                NameAr = "دولار أمريكي",
                NameEn = "USD",
                ExchangeRate = 50.0000m,
                IsBaseCurrency = false,
                IsActive = true
            };
            var fxGainAcc = new GLAccount
            {
                Id = 70,
                Code = "420101",
                NameAr = "أرباح فروق عملة",
                NameEn = "Exchange Gain",
                IsActive = true,
                IsGroup = false,
                CurrencyId = _egp.Id,
                AccountCategory = AccountCategory.Revenues,
                AccountNature = AccountNature.Credit
            };
            var fxLossAcc = new GLAccount
            {
                Id = 71,
                Code = "520101",
                NameAr = "خسائر فروق عملة",
                NameEn = "Exchange Loss",
                IsActive = true,
                IsGroup = false,
                CurrencyId = _egp.Id,
                AccountCategory = AccountCategory.Expenses,
                AccountNature = AccountNature.Debit
            };
            var usdBankAcc = new GLAccount
            {
                Id = 72,
                Code = "11010272",
                NameAr = "بنك دولار",
                NameEn = "USD Bank",
                IsActive = true,
                IsGroup = false,
                CurrencyId = usd.Id,
                SubLedgerType = SubLedgerType.Bank,
                AccountCategory = AccountCategory.Assets,
                AccountNature = AccountNature.Debit
            };
            _db.Currencies.Add(usd);
            _db.GLAccounts.AddRange(fxGainAcc, fxLossAcc, usdBankAcc);
            await _db.SaveChangesAsync();

            var recRes = await _chequeService.ReceiveIncomingChequesAsync(new CreateIncomingChequeReceiptDto
            {
                ReceiptDate = new DateTime(2026, 11, 10),
                CustomerId = _customer.Id,
                CurrencyId = usd.Id,
                ExchangeRate = 50.0000m,
                Cheques = new List<CreateIncomingChequeLineDto>
                {
                    new() { ChequeNumber = "CHQ-FX-1", DueDate = new DateTime(2026, 12, 10), BankName = "CIB", AmountForeign = 1000m },
                    new() { ChequeNumber = "CHQ-FX-2", DueDate = new DateTime(2026, 12, 11), BankName = "CIB", AmountForeign = 1000m }
                }
            });
            Assert.True(recRes.Success, recRes.Message);

            var cheques = await _db.Cheques
                .Where(c => c.IncomingChequeReceiptId == recRes.OperationId!.Value)
                .OrderBy(c => c.Id)
                .ToListAsync();
            var chqGain = cheques[0];
            var chqLoss = cheques[1];

            // 1. Collect chqGain at higher rate (52.00) -> Debit 52,000, Credit portfolio 50,000, Credit FX Gain 2,000
            var colGain = await _chequeService.CollectChequeAsync(new CreateChequeCollectionDto
            {
                ChequeId = chqGain.Id,
                CollectionDate = new DateTime(2026, 11, 15),
                CollectionMethod = ChequeCollectionMethod.Bank,
                TargetAccountId = usdBankAcc.Id,
                AmountForeign = 1000m,
                ExchangeRate = 52.0000m
            });
            Assert.True(colGain.Success, colGain.Message);

            var gainJv = await _db.JournalEntryHeaders.Include(j => j.Lines).FirstAsync(j => j.Id == colGain.JournalEntryHeaderId!.Value);
            Assert.Equal(52000m, gainJv.TotalDebitLocal);
            Assert.Equal(52000m, gainJv.TotalCreditLocal);
            Assert.Contains(gainJv.Lines, l => l.AccountId == usdBankAcc.Id && l.DebitLocal == 52000m && l.ExchangeRate == 52.0000m);
            Assert.Contains(gainJv.Lines, l => l.AccountId == _portfolioAcc.Id && l.CreditLocal == 50000m && l.ExchangeRate == 50.0000m);
            Assert.Contains(gainJv.Lines, l => l.AccountId == fxGainAcc.Id && l.CreditLocal == 2000m);

            var chqGainAfter = await _db.Cheques.AsNoTracking().FirstAsync(c => c.Id == chqGain.Id);
            Assert.Equal(ChequeStatus.FullyCollected, chqGainAfter.Status);
            Assert.Equal(0m, chqGainAfter.RemainingAmountLocal);

            // 2. Batch collect chqLoss at lower rate (48.00) -> Debit 48,000, Debit FX Loss 2,000, Credit portfolio 50,000
            var batchLoss = await _chequeService.BatchCollectChequesAsync(new BatchCollectChequesDto
            {
                CollectionDate = new DateTime(2026, 11, 16),
                CollectionMethod = ChequeCollectionMethod.Bank,
                TargetAccountId = usdBankAcc.Id,
                Items = new List<BatchCollectChequeLineDto>
                {
                    new() { ChequeId = chqLoss.Id, AmountForeign = 1000m, ExchangeRate = 48.0000m }
                }
            });
            Assert.True(batchLoss.Success, batchLoss.Message);

            var lossJv = await _db.JournalEntryHeaders.Include(j => j.Lines).FirstAsync(j => j.Id == batchLoss.JournalEntryIds[0]);
            Assert.Equal(50000m, lossJv.TotalDebitLocal);
            Assert.Equal(50000m, lossJv.TotalCreditLocal);
            Assert.Contains(lossJv.Lines, l => l.AccountId == usdBankAcc.Id && l.DebitLocal == 48000m && l.ExchangeRate == 48.0000m);
            Assert.Contains(lossJv.Lines, l => l.AccountId == fxLossAcc.Id && l.DebitLocal == 2000m);
            Assert.Contains(lossJv.Lines, l => l.AccountId == _portfolioAcc.Id && l.CreditLocal == 50000m && l.ExchangeRate == 50.0000m);

            var chqLossAfter = await _db.Cheques.AsNoTracking().FirstAsync(c => c.Id == chqLoss.Id);
            Assert.Equal(ChequeStatus.FullyCollected, chqLossAfter.Status);
            Assert.Equal(0m, chqLossAfter.RemainingAmountLocal);
        }

        public void Dispose()
        {
            _db.Dispose();
        }
    }
}
