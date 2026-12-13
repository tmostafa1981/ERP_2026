using System;
using System.Collections.Generic;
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
    public class OutgoingChequeTests : IDisposable
    {
        private readonly ErpDbContext _db;
        private readonly Mock<ICurrentUserContext> _userMock;
        private readonly Mock<ICurrentUserService> _dbUserMock;
        private readonly Mock<IAuditService> _auditMock;
        private readonly Mock<ICodeSequenceService> _codeSeqMock;
        private readonly IOutgoingChequeService _service;

        private readonly GLAccount _vendorControlAcc;
        private readonly GLAccount _notesPayableAcc;
        private readonly GLAccount _bankAcc;
        private readonly Vendor _vendor;
        private readonly Currency _egp;
        private int _seq = 1;

        public OutgoingChequeTests()
        {
            var options = new DbContextOptionsBuilder<ErpDbContext>()
                .UseInMemoryDatabase(Guid.NewGuid().ToString())
                .ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning))
                .Options;

            _userMock = new Mock<ICurrentUserContext>();
            _userMock.Setup(u => u.UserId).Returns("USR-TEST");
            _userMock.Setup(u => u.BranchId).Returns(1);

            _dbUserMock = new Mock<ICurrentUserService>();
            _dbUserMock.Setup(u => u.BranchId).Returns(1);
            _dbUserMock.Setup(u => u.IsSuperAdmin).Returns(false);

            _db = new ErpDbContext(options, _dbUserMock.Object);
            _auditMock = new Mock<IAuditService>();
            _codeSeqMock = new Mock<ICodeSequenceService>();
            _codeSeqMock.Setup(c => c.GetNextCodeAsync(It.IsAny<string>(), It.IsAny<int?>()))
                .ReturnsAsync((string e, int? b) => $"{e.Substring(0, 3).ToUpper()}-{_seq++:D5}");

            var fp = new FiscalPeriodService(_db, _auditMock.Object);
            var val = new JournalEntryValidationService(_db);
            _service = new OutgoingChequeService(_db, _userMock.Object, _auditMock.Object, _codeSeqMock.Object, fp, val);

            _db.Companies.Add(new Company { Id = 1, Code = "C1", NameAr = "الشركة", NameEn = "Co", IsActive = true });
            _db.Branches.AddRange(
                new Branch { Id = 1, CompanyId = 1, Code = "BR1", BranchCode = "BR1", NameAr = "فرع 1", NameEn = "Br1", IsActive = true },
                new Branch { Id = 2, CompanyId = 1, Code = "BR2", BranchCode = "BR2", NameAr = "فرع 2", NameEn = "Br2", IsActive = true });
            _db.FiscalYears.Add(new FiscalYear { Id = 1, Year = "2026", NameAr = "2026", NameEn = "2026", StartDate = new DateTime(2026, 1, 1), EndDate = new DateTime(2026, 12, 31), IsActive = true, IsClosed = false });
            _db.FiscalPeriods.AddRange(
                new FiscalPeriod { Id = 1, FiscalYearId = 1, PeriodNumber = 11, NameAr = "نوفمبر", NameEn = "Nov", StartDate = new DateTime(2026, 11, 1), EndDate = new DateTime(2026, 11, 30), IsClosed = false },
                new FiscalPeriod { Id = 2, FiscalYearId = 1, PeriodNumber = 10, NameAr = "أكتوبر", NameEn = "Oct", StartDate = new DateTime(2026, 10, 1), EndDate = new DateTime(2026, 10, 31), IsClosed = true });
            _egp = new Currency { Id = 1, Code = "EGP", NameAr = "جنيه", NameEn = "EGP", IsBaseCurrency = true, IsActive = true };
            _db.Currencies.Add(_egp);

            _vendorControlAcc = new GLAccount { Id = 1, Code = "210101", NameAr = "الموردين", NameEn = "AP", IsActive = true, IsGroup = false, IsControlAccount = true, SubLedgerType = SubLedgerType.Vendor, AccountCategory = AccountCategory.Liabilities, AccountNature = AccountNature.Credit };
            _notesPayableAcc = new GLAccount { Id = 2, Code = "210103", NameAr = "أوراق الدفع", NameEn = "Notes Payable", IsActive = true, IsGroup = false, AccountCategory = AccountCategory.Liabilities, AccountNature = AccountNature.Credit };
            _bankAcc = new GLAccount { Id = 3, Code = "11010201", NameAr = "البنك الأهلي", NameEn = "NBE", IsActive = true, IsGroup = false, SubLedgerType = SubLedgerType.Bank, AccountCategory = AccountCategory.Assets, AccountNature = AccountNature.Debit };
            _db.GLAccounts.AddRange(_vendorControlAcc, _notesPayableAcc, _bankAcc);

            _db.VendorCategories.Add(new VendorCategory { Id = 1, BranchId = 1, Code = "VC1", NameAr = "عام", NameEn = "General", ControlAccountId = _vendorControlAcc.Id, IsActive = true });
            _vendor = new Vendor { Id = 1, BranchId = 1, Code = "VEN-01", NameAr = "مورد اختبار", NameEn = "Test Vendor", VendorCategoryId = 1, IsActive = true };
            _db.Vendors.Add(_vendor);
            _db.SaveChanges();
        }

        [Fact]
        public async Task IssueAndClearOutgoingCheque_ShouldPostNotesPayableThenDeductBank()
        {
            var issueRes = await _service.IssueChequesAsync(new CreateOutgoingChequeIssueDto
            {
                IssueDate = new DateTime(2026, 11, 10),
                VendorId = _vendor.Id,
                CurrencyId = _egp.Id,
                Cheques = new List<CreateOutgoingChequeLineDto>
                {
                    new() { ChequeNumber = "OUT-1001", BankAccountId = _bankAcc.Id, DueDate = new DateTime(2026, 12, 1), AmountForeign = 50000m }
                }
            });

            Assert.True(issueRes.Success, issueRes.Message);
            var issueJv = await _db.JournalEntryHeaders.Include(j => j.Lines).FirstOrDefaultAsync(j => j.Id == issueRes.JournalEntryHeaderId);
            Assert.NotNull(issueJv);
            Assert.Equal(SourceDocumentType.OutgoingChequeIssue, issueJv!.SourceDocumentType);
            Assert.Contains(issueJv.Lines, l => l.AccountId == _vendorControlAcc.Id && l.DebitLocal == 50000m && l.SubLedgerId == _vendor.Id);
            Assert.Contains(issueJv.Lines, l => l.AccountId == _notesPayableAcc.Id && l.CreditLocal == 50000m);

            // Duplicate cheque on same bank account must fail
            var dupRes = await _service.IssueChequesAsync(new CreateOutgoingChequeIssueDto
            {
                IssueDate = new DateTime(2026, 11, 11),
                VendorId = _vendor.Id,
                CurrencyId = _egp.Id,
                Cheques = new List<CreateOutgoingChequeLineDto>
                {
                    new() { ChequeNumber = "OUT-1001", BankAccountId = _bankAcc.Id, DueDate = new DateTime(2026, 12, 1), AmountForeign = 1000m }
                }
            });
            Assert.False(dupRes.Success);

            var chq = await _db.OutgoingCheques.FirstAsync();
            var clearRes = await _service.ClearChequeAsync(new ClearOutgoingChequeDto
            {
                OutgoingChequeId = chq.Id,
                ClearDate = new DateTime(2026, 11, 20),
                ClearanceReference = "BNK-REF-99"
            });

            Assert.True(clearRes.Success, clearRes.Message);
            var updated = await _db.OutgoingCheques.FirstAsync();
            Assert.Equal(OutgoingChequeStatus.Cleared, updated.Status);

            var clearJv = await _db.JournalEntryHeaders.Include(j => j.Lines).FirstOrDefaultAsync(j => j.Id == clearRes.JournalEntryHeaderId);
            Assert.NotNull(clearJv);
            Assert.Equal(SourceDocumentType.OutgoingChequeClearance, clearJv!.SourceDocumentType);
            Assert.Contains(clearJv.Lines, l => l.AccountId == _notesPayableAcc.Id && l.DebitLocal == 50000m);
            Assert.Contains(clearJv.Lines, l => l.AccountId == _bankAcc.Id && l.CreditLocal == 50000m);
        }

        [Fact]
        public async Task IssueOutgoingCheque_OtherBranchVendor_AndClosedPeriod_ShouldBeRejected()
        {
            _dbUserMock.Setup(u => u.IsSuperAdmin).Returns(true);
            var otherVendor = new Vendor { Id = 99, BranchId = 2, Code = "VEN-BR2", NameAr = "مورد فرع 2", NameEn = "Br2 Vendor", VendorCategoryId = 1, IsActive = true };
            _db.Vendors.Add(otherVendor);
            await _db.SaveChangesAsync();
            _dbUserMock.Setup(u => u.IsSuperAdmin).Returns(false);

            var brRes = await _service.IssueChequesAsync(new CreateOutgoingChequeIssueDto
            {
                IssueDate = new DateTime(2026, 11, 10),
                VendorId = otherVendor.Id,
                CurrencyId = _egp.Id,
                Cheques = new List<CreateOutgoingChequeLineDto>
                {
                    new() { ChequeNumber = "OUT-BR2", BankAccountId = _bankAcc.Id, DueDate = new DateTime(2026, 12, 1), AmountForeign = 1000m }
                }
            });
            Assert.False(brRes.Success);

            var closedRes = await _service.IssueChequesAsync(new CreateOutgoingChequeIssueDto
            {
                IssueDate = new DateTime(2026, 10, 15),
                VendorId = _vendor.Id,
                CurrencyId = _egp.Id,
                Cheques = new List<CreateOutgoingChequeLineDto>
                {
                    new() { ChequeNumber = "OUT-CLOSED", BankAccountId = _bankAcc.Id, DueDate = new DateTime(2026, 12, 1), AmountForeign = 1000m }
                }
            });
            Assert.False(closedRes.Success);
        }

        [Fact]
        public async Task EditOutgoingCheque_ShouldUpdateChequeAndSyncIssueJV_AndRejectAfterClear()
        {
            var issueRes = await _service.IssueChequesAsync(new CreateOutgoingChequeIssueDto
            {
                IssueDate = new DateTime(2026, 11, 10),
                VendorId = _vendor.Id,
                CurrencyId = _egp.Id,
                Cheques = new List<CreateOutgoingChequeLineDto>
                {
                    new()
                    {
                        ChequeNumber = "EDIT-OUT-001",
                        BankAccountId = _bankAcc.Id,
                        DueDate = new DateTime(2026, 12, 1),
                        AmountForeign = 20000m,
                        PayeeName = "المستفيد الأصلي"
                    }
                }
            });
            Assert.True(issueRes.Success, issueRes.Message);

            var altNpAcc = new GLAccount
            {
                Code = "21020299",
                NameAr = "أوراق دفع بديل",
                NameEn = "Alt Notes Payable",
                AccountCategory = AccountCategory.Liabilities,
                AccountNature = AccountNature.Credit,
                IsActive = true,
                IsGroup = false,
                CurrencyId = _egp.Id
            };
            _db.GLAccounts.Add(altNpAcc);
            await _db.SaveChangesAsync();

            var cheque = await _db.OutgoingCheques.FirstAsync(c => c.ChequeNumber == "EDIT-OUT-001");
            var editRes = await _service.EditChequeAsync(new EditOutgoingChequeDto
            {
                OutgoingChequeId = cheque.Id,
                ChequeNumber = "EDIT-OUT-001-MOD",
                ChequeDate = new DateTime(2026, 11, 9),
                DueDate = new DateTime(2026, 12, 20),
                BankAccountId = _bankAcc.Id,
                NotesPayableAccountId = altNpAcc.Id,
                PayeeName = "المستفيد المعدل",
                AmountForeign = 25000m,
                Notes = "تعديل شيك صادر"
            });
            Assert.True(editRes.Success, editRes.Message);

            var updated = await _db.OutgoingCheques.AsNoTracking().FirstAsync(c => c.Id == cheque.Id);
            Assert.Equal("EDIT-OUT-001-MOD", updated.ChequeNumber);
            Assert.Equal(25000m, updated.AmountForeign);
            Assert.Equal("المستفيد المعدل", updated.PayeeName);
            Assert.Equal(altNpAcc.Id, updated.NotesPayableAccountId);

            var issue = await _db.OutgoingChequeIssues.AsNoTracking().FirstAsync(i => i.Id == updated.OutgoingChequeIssueId);
            Assert.Equal(25000m, issue.TotalAmountLocal);
            Assert.Equal(altNpAcc.Id, issue.NotesPayableAccountId);
            var jv = await _db.JournalEntryHeaders.Include(j => j.Lines).AsNoTracking().FirstAsync(j => j.Id == issue.JournalEntryHeaderId!.Value);
            Assert.Equal(25000m, jv.TotalDebitLocal);
            Assert.Contains(jv.Lines, l => l.DebitLocal == 25000m);
            Assert.Contains(jv.Lines, l => l.CreditLocal == 25000m && l.AccountId == altNpAcc.Id);

            // Clear cheque, then edit must be rejected
            var clearRes = await _service.ClearChequeAsync(new ClearOutgoingChequeDto
            {
                OutgoingChequeId = cheque.Id,
                ClearDate = new DateTime(2026, 11, 15),
                BankAccountId = _bankAcc.Id
            });
            Assert.True(clearRes.Success, clearRes.Message);

            var postClearEdit = await _service.EditChequeAsync(new EditOutgoingChequeDto
            {
                OutgoingChequeId = cheque.Id,
                ChequeNumber = "EDIT-OUT-FAIL",
                DueDate = new DateTime(2026, 12, 25),
                BankAccountId = _bankAcc.Id,
                AmountForeign = 30000m
            });
            Assert.False(postClearEdit.Success);
        }

        public void Dispose() => _db.Dispose();
    }
}
