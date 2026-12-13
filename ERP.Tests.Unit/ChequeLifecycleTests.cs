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

        public void Dispose()
        {
            _db.Dispose();
        }
    }
}
