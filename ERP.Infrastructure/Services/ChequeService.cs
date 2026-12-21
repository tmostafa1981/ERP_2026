using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using System.Threading.Tasks;
using ERP.Application.DTOs;
using ERP.Application.Interfaces;
using ERP.Domain.Entities;
using ERP.Domain.Enums;
using ERP.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace ERP.Infrastructure.Services
{
    public class ChequeService : IChequeService
    {
        private readonly ErpDbContext _context;
        private readonly ICurrentUserContext _currentUser;
        private readonly IAuditService _audit;
        private readonly ICodeSequenceService _codeSequence;
        private readonly IFiscalPeriodService _fiscalPeriodService;
        private readonly IJournalEntryValidationService _validationService;
        private readonly ICurrencyRateService? _currencyRateService;

        private const string SC_Code = "CHEQUE_MGMT";
        private const string SC_Name = "Cheques";
        private const string SC_Module = "Cash";

        public ChequeService(
            ErpDbContext context,
            ICurrentUserContext currentUser,
            IAuditService audit,
            ICodeSequenceService codeSequence,
            IFiscalPeriodService fiscalPeriodService,
            IJournalEntryValidationService validationService,
            ICurrencyRateService? currencyRateService = null)
        {
            _context = context;
            _currentUser = currentUser;
            _audit = audit;
            _codeSequence = codeSequence;
            _fiscalPeriodService = fiscalPeriodService;
            _validationService = validationService;
            _currencyRateService = currencyRateService;
        }

        public async Task<ChequePagedResultDto> GetPagedChequesAsync(ChequeListFilterDto filter)
        {
            var query = _context.Cheques
                .Include(c => c.Customer)
                .Include(c => c.Bank)
                .Include(c => c.Currency)
                .Include(c => c.Branch)
                .Include(c => c.VoucherHeader)
                .Include(c => c.IncomingChequeReceipt)
                .Include(c => c.DepositBankAccount)
                .AsNoTracking();

            int branchId = filter.BranchId ?? _currentUser.BranchId;
            if (branchId > 0)
            {
                query = query.Where(c => c.BranchId == branchId);
            }

            int totalRecords = await query.CountAsync();

            if (!string.IsNullOrWhiteSpace(filter.Search))
            {
                var s = filter.Search.Trim();
                query = query.Where(c =>
                    c.ChequeNumber.Contains(s) ||
                    (c.BankName != null && c.BankName.Contains(s)) ||
                    (c.DrawerName != null && c.DrawerName.Contains(s)) ||
                    (c.VoucherHeader != null && c.VoucherHeader.VoucherNumber.Contains(s)) ||
                    (c.IncomingChequeReceipt != null && c.IncomingChequeReceipt.ReceiptNumber.Contains(s)) ||
                    (c.Customer != null && (c.Customer.Code.Contains(s) || c.Customer.NameAr.Contains(s) || c.Customer.NameEn.Contains(s))));
            }

            if (!string.IsNullOrWhiteSpace(filter.ChequeNumber))
            {
                var cn = filter.ChequeNumber.Trim();
                query = query.Where(c => c.ChequeNumber.Contains(cn));
            }

            if (!string.IsNullOrWhiteSpace(filter.CustomerSearch))
            {
                var cs = filter.CustomerSearch.Trim();
                query = query.Where(c => c.Customer != null &&
                    (c.Customer.Code.Contains(cs) || c.Customer.NameAr.Contains(cs) || c.Customer.NameEn.Contains(cs)));
            }

            if (filter.BankId.HasValue && filter.BankId.Value > 0)
                query = query.Where(c => c.BankId == filter.BankId.Value);

            if (filter.DepositBankAccountId.HasValue && filter.DepositBankAccountId.Value > 0)
                query = query.Where(c => c.DepositBankAccountId == filter.DepositBankAccountId.Value);

            if (filter.Status.HasValue && filter.Status.Value != ChequeStatus.None)
                query = query.Where(c => c.Status == filter.Status.Value);

            if (filter.ChequeDateFrom.HasValue)
                query = query.Where(c => c.ChequeDate >= filter.ChequeDateFrom.Value.Date);

            if (filter.ChequeDateTo.HasValue)
                query = query.Where(c => c.ChequeDate <= filter.ChequeDateTo.Value.Date);

            if (filter.DueDateFrom.HasValue)
                query = query.Where(c => c.DueDate >= filter.DueDateFrom.Value.Date);

            if (filter.DueDateTo.HasValue)
                query = query.Where(c => c.DueDate <= filter.DueDateTo.Value.Date);

            if (!string.IsNullOrWhiteSpace(filter.VoucherNumber))
            {
                var vn = filter.VoucherNumber.Trim();
                query = query.Where(c =>
                    (c.VoucherHeader != null && c.VoucherHeader.VoucherNumber.Contains(vn)) ||
                    (c.IncomingChequeReceipt != null && c.IncomingChequeReceipt.ReceiptNumber.Contains(vn)));
            }

            int filteredRecords = await query.CountAsync();

            var items = await query
                .OrderByDescending(c => c.DueDate)
                .ThenByDescending(c => c.Id)
                .Skip(Math.Max(0, filter.Start))
                .Take(filter.Length <= 0 ? 25 : Math.Min(filter.Length, 200))
                .Select(c => new ChequeListItemDto
                {
                    Id = c.Id,
                    ChequeNumber = c.ChequeNumber,
                    CustomerId = c.CustomerId,
                    CustomerCode = c.Customer != null ? c.Customer.Code : null,
                    CustomerName = c.Customer != null ? c.Customer.LocalizedName : null,
                    BankName = c.Bank != null ? c.Bank.LocalizedName : c.BankName,
                    BankBranchName = c.BankBranchName,
                    DrawerName = c.DrawerName,
                    ChequeDate = c.ChequeDate,
                    DueDate = c.DueDate,
                    CurrencyCode = c.Currency != null ? c.Currency.Code : "EGP",
                    IsBaseCurrency = c.Currency != null && c.Currency.IsBaseCurrency,
                    ExchangeRate = c.ExchangeRate,
                    OriginalAmountForeign = c.OriginalAmountForeign,
                    OriginalAmountLocal = c.OriginalAmountLocal,
                    CollectedAmountForeign = c.CollectedAmountForeign,
                    ReturnedAmountForeign = c.ReturnedAmountForeign,
                    RemainingAmountForeign = c.RemainingAmountForeign,
                    Status = c.Status,
                    StatusText = GetStatusTextAr(c.Status),
                    BranchId = c.BranchId,
                    BranchName = c.Branch != null ? c.Branch.LocalizedName : "",
                    VoucherHeaderId = c.VoucherHeaderId,
                    VoucherNumber = c.VoucherHeader != null ? c.VoucherHeader.VoucherNumber : (c.IncomingChequeReceipt != null ? c.IncomingChequeReceipt.ReceiptNumber : ""),
                    IncomingChequeReceiptId = c.IncomingChequeReceiptId,
                    ReceiptNumber = c.IncomingChequeReceipt != null ? c.IncomingChequeReceipt.ReceiptNumber : null,
                    DepositBankAccountName = c.DepositBankAccount != null ? $"{c.DepositBankAccount.Code} - {c.DepositBankAccount.LocalizedName}" : null
                })
                .ToListAsync();

            return new ChequePagedResultDto
            {
                TotalRecords = totalRecords,
                FilteredRecords = filteredRecords,
                Data = items
            };
        }

        public async Task<ChequeDetailsDto?> GetChequeDetailsAsync(int id)
        {
            var cheque = await _context.Cheques
                .Include(c => c.Branch)
                .Include(c => c.Customer)
                .Include(c => c.Bank)
                .Include(c => c.Currency)
                .Include(c => c.VoucherHeader)
                .Include(c => c.IncomingChequeReceipt)
                .Include(c => c.ReceivedAccount)
                .Include(c => c.DepositBankAccount)
                .Include(c => c.Collections)
                    .ThenInclude(col => col.TargetAccount)
                .Include(c => c.Collections)
                    .ThenInclude(col => col.JournalEntryHeader)
                .Include(c => c.Returns)
                    .ThenInclude(ret => ret.Bank)
                .Include(c => c.Returns)
                    .ThenInclude(ret => ret.ChequeCollection)
                .Include(c => c.Returns)
                    .ThenInclude(ret => ret.JournalEntryHeader)
                .Include(c => c.Histories)
                    .ThenInclude(h => h.Account)
                .AsNoTracking()
                .AsSplitQuery()
                .FirstOrDefaultAsync(c => c.Id == id);

            if (cheque == null) return null;
            if (_currentUser.BranchId > 0 && cheque.BranchId != _currentUser.BranchId) return null;

            return new ChequeDetailsDto
            {
                Id = cheque.Id,
                RowVersionBase64 = Convert.ToBase64String(cheque.RowVersion),
                ChequeNumber = cheque.ChequeNumber,
                CustomerId = cheque.CustomerId,
                CustomerCode = cheque.Customer?.Code,
                CustomerName = cheque.Customer?.LocalizedName,
                BankId = cheque.BankId,
                BankName = cheque.Bank?.LocalizedName ?? cheque.BankName,
                BankBranchName = cheque.BankBranchName,
                DrawerName = cheque.DrawerName,
                ChequeDate = cheque.ChequeDate,
                DueDate = cheque.DueDate,
                CurrencyId = cheque.CurrencyId,
                CurrencyCode = cheque.Currency?.Code ?? "EGP",
                IsBaseCurrency = cheque.Currency?.IsBaseCurrency ?? false,
                ExchangeRate = cheque.ExchangeRate,
                OriginalAmountForeign = cheque.OriginalAmountForeign,
                OriginalAmountLocal = cheque.OriginalAmountLocal,
                CollectedAmountForeign = cheque.CollectedAmountForeign,
                CollectedAmountLocal = cheque.CollectedAmountLocal,
                ReturnedAmountForeign = cheque.ReturnedAmountForeign,
                ReturnedAmountLocal = cheque.ReturnedAmountLocal,
                RemainingAmountForeign = cheque.RemainingAmountForeign,
                RemainingAmountLocal = cheque.RemainingAmountLocal,
                Status = cheque.Status,
                StatusText = GetStatusTextAr(cheque.Status),
                BranchId = cheque.BranchId,
                BranchName = cheque.Branch?.LocalizedName ?? "",
                VoucherHeaderId = cheque.VoucherHeaderId,
                VoucherNumber = cheque.VoucherHeader?.VoucherNumber ?? cheque.IncomingChequeReceipt?.ReceiptNumber ?? "",
                IncomingChequeReceiptId = cheque.IncomingChequeReceiptId,
                ReceiptNumber = cheque.IncomingChequeReceipt?.ReceiptNumber,
                AttachmentPath = cheque.AttachmentPath,
                ReceivedAccountId = cheque.ReceivedAccountId,
                ReceivedAccountName = cheque.ReceivedAccount != null ? $"{cheque.ReceivedAccount.Code} - {cheque.ReceivedAccount.LocalizedName}" : "",
                DepositBankAccountId = cheque.DepositBankAccountId,
                DepositBankAccountName = cheque.DepositBankAccount != null ? $"{cheque.DepositBankAccount.Code} - {cheque.DepositBankAccount.LocalizedName}" : null,
                DepositedAt = cheque.DepositedAt,
                Notes = cheque.Notes,
                CancellationReason = cheque.CancellationReason,
                Collections = cheque.Collections
                    .OrderByDescending(col => col.CollectionDate)
                    .ThenByDescending(col => col.Id)
                    .Select(col => new ChequeCollectionItemDto
                    {
                        Id = col.Id,
                        CollectionNumber = col.CollectionNumber,
                        BankReferenceNumber = col.BankReferenceNumber,
                        CollectionDate = col.CollectionDate,
                        CollectionMethod = col.CollectionMethod,
                        CollectionMethodText = col.CollectionMethod == ChequeCollectionMethod.Bank ? "بنك" : "خزينة",
                        TargetAccountId = col.TargetAccountId,
                        TargetAccountName = col.TargetAccount != null ? $"{col.TargetAccount.Code} - {col.TargetAccount.LocalizedName}" : "",
                        AmountForeign = col.AmountForeign,
                        AmountLocal = col.AmountLocal,
                        ReturnedAmountForeign = col.ReturnedAmountForeign,
                        JournalEntryHeaderId = col.JournalEntryHeaderId,
                        JournalEntryNumber = col.JournalEntryHeader?.EntryNumber,
                        Notes = col.Notes,
                        CreatedByUserId = col.CreatedByUserId
                    }).ToList(),
                Returns = cheque.Returns
                    .OrderByDescending(r => r.ReturnDate)
                    .ThenByDescending(r => r.Id)
                    .Select(r => new ChequeReturnItemDto
                    {
                        Id = r.Id,
                        ReturnNumber = r.ReturnNumber,
                        ReturnDate = r.ReturnDate,
                        ChequeCollectionId = r.ChequeCollectionId,
                        CollectionNumber = r.ChequeCollection?.CollectionNumber,
                        BankName = r.Bank?.LocalizedName,
                        ReturnReason = r.ReturnReason,
                        AmountForeign = r.AmountForeign,
                        AmountLocal = r.AmountLocal,
                        BankFeeAmountForeign = r.BankFeeAmountForeign,
                        BankFeeAmountLocal = r.BankFeeAmountLocal,
                        ReopenChequeBalance = r.ReopenChequeBalance,
                        JournalEntryHeaderId = r.JournalEntryHeaderId,
                        JournalEntryNumber = r.JournalEntryHeader?.EntryNumber,
                        Notes = r.Notes
                    }).ToList(),
                Histories = cheque.Histories
                    .OrderByDescending(h => h.OperationDate)
                    .ThenByDescending(h => h.Id)
                    .Select(h => new ChequeHistoryItemDto
                    {
                        Id = h.Id,
                        OperationDate = h.OperationDate,
                        OperationType = h.OperationType,
                        OperationTypeText = GetOperationTextAr(h.OperationType),
                        OldStatus = h.OldStatus,
                        NewStatus = h.NewStatus,
                        OldStatusText = GetStatusTextAr(h.OldStatus),
                        NewStatusText = GetStatusTextAr(h.NewStatus),
                        AmountForeign = h.AmountForeign,
                        AmountLocal = h.AmountLocal,
                        ReferenceType = h.ReferenceType,
                        ReferenceId = h.ReferenceId,
                        ReferenceNumber = h.ReferenceNumber,
                        JournalEntryHeaderId = h.JournalEntryHeaderId,
                        AccountName = h.Account != null ? $"{h.Account.Code} - {h.Account.LocalizedName}" : null,
                        Notes = h.Notes,
                        CreatedByUserId = h.CreatedByUserId
                    }).ToList()
            };
        }

        public async Task<List<ChequeListItemDto>> GetDepositableChequesAsync()
        {
            var result = await GetPagedChequesAsync(new ChequeListFilterDto
            {
                Length = 200
            });
            return result.Data
                .Where(c => (c.Status == ChequeStatus.Received || c.Status == ChequeStatus.InPortfolio)
                         && c.RemainingAmountForeign > 0
                         && c.CollectedAmountForeign == 0)
                .ToList();
        }

        public async Task<List<ChequeListItemDto>> GetCollectibleChequesAsync(ChequeListFilterDto? filter = null)
        {
            int branchId = _currentUser.BranchId;
            var query = _context.Cheques
                .Include(c => c.Customer)
                .Include(c => c.Bank)
                .Include(c => c.Currency)
                .Include(c => c.Branch)
                .Include(c => c.VoucherHeader)
                .Include(c => c.IncomingChequeReceipt)
                .Include(c => c.DepositBankAccount)
                .AsNoTracking()
                .Where(c => c.RemainingAmountForeign > 0 &&
                            (c.Status == ChequeStatus.Received ||
                             c.Status == ChequeStatus.InPortfolio ||
                             c.Status == ChequeStatus.Deposited ||
                             c.Status == ChequeStatus.PartiallyCollected));

            if (branchId > 0)
                query = query.Where(c => c.BranchId == branchId);

            if (filter != null)
            {
                if (!string.IsNullOrWhiteSpace(filter.ChequeNumber))
                {
                    var cn = filter.ChequeNumber.Trim();
                    query = query.Where(c => c.ChequeNumber.Contains(cn));
                }
                if (!string.IsNullOrWhiteSpace(filter.CustomerSearch))
                {
                    var cs = filter.CustomerSearch.Trim();
                    query = query.Where(c =>
                        (c.Customer != null && (c.Customer.NameAr.Contains(cs) || c.Customer.NameEn.Contains(cs) || c.Customer.Code.Contains(cs))) ||
                        (c.DrawerName != null && c.DrawerName.Contains(cs)));
                }
                if (filter.BankId.HasValue && filter.BankId.Value > 0)
                    query = query.Where(c => c.BankId == filter.BankId.Value);
                if (filter.DepositBankAccountId.HasValue && filter.DepositBankAccountId.Value > 0)
                    query = query.Where(c => c.DepositBankAccountId == filter.DepositBankAccountId.Value);
                if (filter.Status.HasValue && filter.Status.Value > 0)
                    query = query.Where(c => c.Status == filter.Status.Value);
                if (filter.DueDateFrom.HasValue)
                    query = query.Where(c => c.DueDate >= filter.DueDateFrom.Value.Date);
                if (filter.DueDateTo.HasValue)
                    query = query.Where(c => c.DueDate <= filter.DueDateTo.Value.Date);
                if (filter.ChequeDateFrom.HasValue)
                    query = query.Where(c => c.ChequeDate >= filter.ChequeDateFrom.Value.Date);
                if (filter.ChequeDateTo.HasValue)
                    query = query.Where(c => c.ChequeDate <= filter.ChequeDateTo.Value.Date);
            }

            return await query
                .OrderBy(c => c.DueDate)
                .ThenBy(c => c.Id)
                .Take(filter?.Length > 0 ? filter.Length : 200)
                .Select(c => new ChequeListItemDto
                {
                    Id = c.Id,
                    ChequeNumber = c.ChequeNumber,
                    CustomerId = c.CustomerId,
                    CustomerCode = c.Customer != null ? c.Customer.Code : null,
                    CustomerName = c.Customer != null ? c.Customer.LocalizedName : null,
                    BankName = c.Bank != null ? c.Bank.LocalizedName : c.BankName,
                    BankBranchName = c.BankBranchName,
                    DrawerName = c.DrawerName,
                    ChequeDate = c.ChequeDate,
                    DueDate = c.DueDate,
                    CurrencyCode = c.Currency != null ? c.Currency.Code : "EGP",
                    IsBaseCurrency = c.Currency != null && c.Currency.IsBaseCurrency,
                    ExchangeRate = c.ExchangeRate,
                    OriginalAmountForeign = c.OriginalAmountForeign,
                    OriginalAmountLocal = c.OriginalAmountLocal,
                    CollectedAmountForeign = c.CollectedAmountForeign,
                    ReturnedAmountForeign = c.ReturnedAmountForeign,
                    RemainingAmountForeign = c.RemainingAmountForeign,
                    Status = c.Status,
                    StatusText = GetStatusTextAr(c.Status),
                    BranchId = c.BranchId,
                    BranchName = c.Branch != null ? c.Branch.LocalizedName : "",
                    VoucherHeaderId = c.VoucherHeaderId,
                    VoucherNumber = c.VoucherHeader != null ? c.VoucherHeader.VoucherNumber : (c.IncomingChequeReceipt != null ? c.IncomingChequeReceipt.ReceiptNumber : ""),
                    IncomingChequeReceiptId = c.IncomingChequeReceiptId,
                    ReceiptNumber = c.IncomingChequeReceipt != null ? c.IncomingChequeReceipt.ReceiptNumber : null,
                    DepositBankAccountName = c.DepositBankAccount != null ? $"{c.DepositBankAccount.Code} - {c.DepositBankAccount.LocalizedName}" : null
                })
                .ToListAsync();
        }

        public async Task<ChequeOperationResultDto> DepositChequesAsync(CreateChequeDepositDto dto)
        {
            if (dto.ChequeIds == null || !dto.ChequeIds.Any())
                return Fail("يجب اختيار شيك واحد على الأقل للإيداع.");

            if (dto.BankAccountId <= 0)
                return Fail("يرجى اختيار الحساب البنكي المودع به.");

            var (isPeriodAllowed, periodError) = await _fiscalPeriodService.ValidateDatePeriodAsync(dto.DepositDate);
            if (!isPeriodAllowed)
                return Fail(periodError ?? "الفترة المالية مغلقة.");

            int currentBranchId = _currentUser.BranchId;
            var activeFy = await _context.FiscalYears.AsNoTracking()
                .FirstOrDefaultAsync(f => f.IsActive && !f.IsClosed && dto.DepositDate >= f.StartDate && dto.DepositDate <= f.EndDate);
            if (activeFy == null)
                return Fail("لا توجد سنة مالية نشطة ومفتوحة تغطي تاريخ الإيداع.");

            var bankAccount = await _context.GLAccounts.AsNoTracking().FirstOrDefaultAsync(a => a.Id == dto.BankAccountId && a.IsActive && !a.IsGroup);
            if (bankAccount == null)
                return Fail("الحساب البنكي المحدد غير موجود أو غير نشط.");

            if (bankAccount.BranchId.HasValue && currentBranchId > 0 && bankAccount.BranchId.Value != currentBranchId)
                return Fail("الحساب البنكي المحدد مخصص لفرع آخر.");

            bool isDepositAccountBlocked = await _context.AccountPermissions.AsNoTracking()
                .AnyAsync(p => p.UserId == _currentUser.UserId && p.AccountId == dto.BankAccountId && !p.CanPost);
            if (isDepositAccountBlocked)
                return Fail("غير مصرح لك باستخدام الحساب البنكي المحدد.");

            var underCollectionAccount = await ResolveSystemChequeAccountAsync("Cheques.UnderCollectionAccountCode", "11010302");
            if (underCollectionAccount == null)
                return Fail("حساب شيكات تحت التحصيل (11010302) غير موجود في شجرة الحسابات.");

            var distinctIds = dto.ChequeIds.Distinct().ToList();

            var strategy = _context.Database.CreateExecutionStrategy();
            return await strategy.ExecuteAsync(async () =>
            {
                using var transaction = await _context.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
                try
                {
                    var cheques = new List<Cheque>();
                    foreach (var cid in distinctIds)
                    {
                        var chq = await LockChequeAsync(cid);
                        if (chq == null)
                            return Fail($"الشيك رقم {cid} غير موجود.");
                        if (currentBranchId > 0 && chq.BranchId != currentBranchId)
                            return Fail($"غير مصرح لك بالتعامل مع الشيك رقم ({chq.ChequeNumber}) لأنه تابع لفرع آخر.");
                        if ((chq.Status != ChequeStatus.Received && chq.Status != ChequeStatus.InPortfolio) || chq.CurrentDepositId.HasValue || chq.CollectedAmountForeign > 0 || chq.RemainingAmountForeign <= 0)
                            return Fail($"الشيك رقم ({chq.ChequeNumber}) غير متاح للإيداع (حالته الحالية: {GetStatusTextAr(chq.Status)}).");
                        cheques.Add(chq);
                    }

                    string depositNumber = await _codeSequence.GetNextCodeAsync("ChequeDeposit", currentBranchId > 0 ? currentBranchId : cheques.First().BranchId);

                    var deposit = new ChequeDeposit
                    {
                        BranchId = currentBranchId > 0 ? currentBranchId : cheques.First().BranchId,
                        FiscalYearId = activeFy.Id,
                        DepositNumber = depositNumber,
                        DepositDate = dto.DepositDate.Date,
                        BankId = dto.BankId,
                        BankAccountId = dto.BankAccountId,
                        UnderCollectionAccountId = underCollectionAccount.Id,
                        DepositSlipNumber = dto.DepositSlipNumber?.Trim(),
                        AttachmentPath = dto.AttachmentPath?.Trim(),
                        TotalAmountForeign = cheques.Sum(c => c.RemainingAmountForeign),
                        TotalAmountLocal = cheques.Sum(c => c.RemainingAmountLocal),
                        Notes = dto.Notes?.Trim(),
                        CreatedAt = DateTime.UtcNow,
                        CreatedByUserId = _currentUser.UserId
                    };

                    foreach (var chq in cheques)
                    {
                        deposit.Lines.Add(new ChequeDepositLine
                        {
                            ChequeId = chq.Id,
                            AmountForeign = chq.RemainingAmountForeign,
                            AmountLocal = chq.RemainingAmountLocal,
                            Notes = dto.Notes?.Trim(),
                            CreatedAt = DateTime.UtcNow
                        });
                    }

                    _context.ChequeDeposits.Add(deposit);
                    await _context.SaveChangesAsync();

                    // Generate transfer Journal Entry: Debit UnderCollection (11010302), Credit ReceivedAccount (11010301)
                    var baseCurrency = await _context.Currencies.AsNoTracking().FirstOrDefaultAsync(c => c.IsBaseCurrency);
                    bool underCollectionUsesBase = underCollectionAccount.CurrencyId.HasValue
                        && baseCurrency != null
                        && underCollectionAccount.CurrencyId.Value == baseCurrency.Id;

                    var receivedAccountIds = cheques.Select(c => c.ReceivedAccountId).Distinct().ToList();
                    var receivedAccounts = await _context.GLAccounts.AsNoTracking()
                        .Where(a => receivedAccountIds.Contains(a.Id))
                        .ToDictionaryAsync(a => a.Id);

                    var jvLines = new List<JournalEntryLine>();
                    int lineNum = 1;
                    foreach (var chq in cheques.Where(c => c.ReceivedAccountId != underCollectionAccount.Id))
                    {
                        bool useBaseForDebit = underCollectionUsesBase && chq.CurrencyId != baseCurrency!.Id;
                        int debitCurrencyId = useBaseForDebit ? baseCurrency!.Id : chq.CurrencyId;
                        decimal debitRate = useBaseForDebit ? 1.0m : chq.ExchangeRate;
                        decimal debitForeign = useBaseForDebit ? chq.RemainingAmountLocal : chq.RemainingAmountForeign;

                        jvLines.Add(new JournalEntryLine
                        {
                            LineNumber = lineNum++,
                            AccountId = underCollectionAccount.Id,
                            SubLedgerType = SubLedgerType.None,
                            CurrencyId = debitCurrencyId,
                            ExchangeRate = debitRate,
                            DebitForeign = debitForeign,
                            DebitLocal = chq.RemainingAmountLocal,
                            CreditForeign = 0,
                            CreditLocal = 0,
                            Description = $"إيداع شيك رقم {chq.ChequeNumber} برسم التحصيل - {bankAccount.LocalizedName}",
                            CreatedAt = DateTime.UtcNow
                        });

                        bool receivedUsesBase = baseCurrency != null
                            && receivedAccounts.TryGetValue(chq.ReceivedAccountId, out var recAcc)
                            && recAcc.CurrencyId.HasValue
                            && recAcc.CurrencyId.Value == baseCurrency.Id;
                        bool useBaseForCredit = receivedUsesBase && chq.CurrencyId != baseCurrency!.Id;
                        int creditCurrencyId = useBaseForCredit ? baseCurrency!.Id : chq.CurrencyId;
                        decimal creditRate = useBaseForCredit ? 1.0m : chq.ExchangeRate;
                        decimal creditForeign = useBaseForCredit ? chq.RemainingAmountLocal : chq.RemainingAmountForeign;

                        jvLines.Add(new JournalEntryLine
                        {
                            LineNumber = lineNum++,
                            AccountId = chq.ReceivedAccountId,
                            SubLedgerType = SubLedgerType.None,
                            CurrencyId = creditCurrencyId,
                            ExchangeRate = creditRate,
                            DebitForeign = 0,
                            DebitLocal = 0,
                            CreditForeign = creditForeign,
                            CreditLocal = chq.RemainingAmountLocal,
                            Description = $"تحويل شيك رقم {chq.ChequeNumber} من الحافظة للتحصيل",
                            CreatedAt = DateTime.UtcNow
                        });
                    }

                    int? jvId = null;
                    if (jvLines.Any())
                    {
                        var totalLocal = jvLines.Sum(l => l.DebitLocal);
                        var jvHeader = new JournalEntryHeader
                        {
                            BranchId = deposit.BranchId,
                            FiscalYearId = activeFy.Id,
                            EntryDate = dto.DepositDate.Date,
                            EntryNumber = $"JV-{depositNumber}",
                            Description = $"حافظة إيداع شيكات بالبنك رقم {depositNumber} - {bankAccount.LocalizedName}",
                            ReferenceNumber = depositNumber,
                            Notes = dto.Notes?.Trim(),
                            Status = JournalEntryStatus.Posted,
                            SourceDocumentType = SourceDocumentType.ChequeDeposit,
                            SourceDocumentId = deposit.Id,
                            TotalDebitLocal = totalLocal,
                            TotalCreditLocal = totalLocal,
                            PostedAt = DateTime.UtcNow,
                            PostedByUserId = _currentUser.UserId,
                            CreatedAt = DateTime.UtcNow,
                            Lines = jvLines
                        };

                        await _validationService.ValidateAsync(jvHeader, _currentUser.UserId, isManualAction: false);
                        _context.JournalEntryHeaders.Add(jvHeader);
                        await _context.SaveChangesAsync();
                        jvId = jvHeader.Id;
                        deposit.JournalEntryHeaderId = jvId;
                    }

                    var lineIds = cheques.Where(c => c.VoucherLineId.HasValue).Select(c => c.VoucherLineId!.Value).ToList();
                    var voucherLines = lineIds.Any()
                        ? await _context.VoucherLines.Where(vl => lineIds.Contains(vl.Id)).ToDictionaryAsync(vl => vl.Id)
                        : new Dictionary<int, VoucherLine>();

                    foreach (var chq in cheques)
                    {
                        var oldStatus = chq.Status;
                        chq.Status = ChequeStatus.Deposited;
                        chq.CurrentDepositId = deposit.Id;
                        chq.DepositBankId = dto.BankId;
                        chq.DepositBankAccountId = dto.BankAccountId;
                        chq.DepositedAt = dto.DepositDate.Date;
                        chq.UpdatedAt = DateTime.UtcNow;
                        chq.UpdatedByUserId = _currentUser.UserId;

                        if (chq.VoucherLineId.HasValue && voucherLines.TryGetValue(chq.VoucherLineId.Value, out var vl))
                        {
                            vl.ChequeStatus = ChequeStatus.Deposited;
                            vl.UpdatedAt = DateTime.UtcNow;
                        }

                        _context.ChequeHistories.Add(new ChequeHistory
                        {
                            ChequeId = chq.Id,
                            BranchId = chq.BranchId,
                            OperationDate = dto.DepositDate.Date,
                            OperationType = ChequeOperationType.Deposited,
                            OldStatus = oldStatus,
                            NewStatus = ChequeStatus.Deposited,
                            AmountForeign = chq.RemainingAmountForeign,
                            AmountLocal = chq.RemainingAmountLocal,
                            ReferenceType = "ChequeDeposit",
                            ReferenceId = deposit.Id,
                            ReferenceNumber = depositNumber,
                            JournalEntryHeaderId = jvId,
                            AccountId = dto.BankAccountId,
                            Notes = $"إيداع بالبنك ({bankAccount.Code} - {bankAccount.LocalizedName}) {dto.Notes}".Trim(),
                            CreatedAt = DateTime.UtcNow,
                            CreatedByUserId = _currentUser.UserId
                        });
                    }

                    await _context.SaveChangesAsync();
                    await _audit.LogCreateAsync(SC_Code, SC_Name, SC_Module, "ChequeDeposit", deposit.Id.ToString(), new
                    {
                        deposit.Id,
                        deposit.DepositNumber,
                        deposit.DepositDate,
                        deposit.BankAccountId,
                        ChequeCount = cheques.Count,
                        deposit.TotalAmountLocal
                    });

                    await transaction.CommitAsync();
                    return new ChequeOperationResultDto
                    {
                        Success = true,
                        Message = $"تم إيداع ({cheques.Count}) شيك بالبنك بنجاح برقم عملية ({depositNumber}).",
                        OperationId = deposit.Id,
                        OperationNumber = depositNumber,
                        JournalEntryHeaderId = jvId
                    };
                }
                catch (DbUpdateConcurrencyException)
                {
                    await transaction.RollbackAsync();
                    return Fail("حدث تعارض تزامن أثناء إيداع الشيكات. يرجى إعادة المحاولة.");
                }
                catch (Exception ex)
                {
                    await transaction.RollbackAsync();
                    return Fail($"فشلت عملية الإيداع: {ex.Message}");
                }
            });
        }

        public async Task<ChequeOperationResultDto> CollectChequeAsync(CreateChequeCollectionDto dto)
        {
            if (dto.AmountForeign <= 0)
                return Fail("مبلغ التحصيل يجب أن يكون أكبر من الصفر.");

            if (dto.TargetAccountId <= 0)
                return Fail("يرجى اختيار الحساب البنكي أو الخزينة المستلمة.");

            var (isPeriodAllowed, periodError) = await _fiscalPeriodService.ValidateDatePeriodAsync(dto.CollectionDate);
            if (!isPeriodAllowed)
                return Fail(periodError ?? "الفترة المالية مغلقة.");

            int currentBranchId = _currentUser.BranchId;
            var activeFy = await _context.FiscalYears.AsNoTracking()
                .FirstOrDefaultAsync(f => f.IsActive && !f.IsClosed && dto.CollectionDate >= f.StartDate && dto.CollectionDate <= f.EndDate);
            if (activeFy == null)
                return Fail("لا توجد سنة مالية نشطة ومفتوحة تغطي تاريخ التحصيل.");

            var targetAccount = await _context.GLAccounts.AsNoTracking().FirstOrDefaultAsync(a => a.Id == dto.TargetAccountId && a.IsActive && !a.IsGroup);
            if (targetAccount == null)
                return Fail("حساب البنك أو الخزينة المحدد غير موجود أو غير نشط.");

            if (targetAccount.BranchId.HasValue && currentBranchId > 0 && targetAccount.BranchId.Value != currentBranchId)
                return Fail("حساب البنك أو الخزينة المحدد مخصص لفرع آخر.");

            bool isTargetAccountBlocked = await _context.AccountPermissions.AsNoTracking()
                .AnyAsync(p => p.UserId == _currentUser.UserId && p.AccountId == dto.TargetAccountId && !p.CanPost);
            if (isTargetAccountBlocked)
                return Fail("غير مصرح لك باستخدام الحساب البنكي أو الخزينة المحددة.");

            var underCollectionAccount = await ResolveSystemChequeAccountAsync("Cheques.UnderCollectionAccountCode", "11010302");
            bool targetUsesBase = false;
            int? targetCurrencyId = targetAccount.CurrencyId;
            if (targetCurrencyId.HasValue)
            {
                var tCurr = await _context.Currencies.AsNoTracking().FirstOrDefaultAsync(c => c.Id == targetCurrencyId.Value);
                targetUsesBase = tCurr != null && tCurr.IsBaseCurrency;
            }

            var strategy = _context.Database.CreateExecutionStrategy();
            return await strategy.ExecuteAsync(async () =>
            {
                using var transaction = await _context.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
                try
                {
                    var coreResult = await CollectSingleChequeCoreAsync(
                        dto.ChequeId, dto.AmountForeign, dto.CollectionDate, dto.CollectionMethod,
                        dto.TargetAccountId, dto.BankReferenceNumber, dto.Notes,
                        currentBranchId, activeFy.Id, targetAccount, underCollectionAccount,
                        targetUsesBase && targetCurrencyId.HasValue, targetCurrencyId ?? 0, 1.0m,
                        dto.ExchangeRate);

                    if (!coreResult.Success)
                    {
                        await transaction.RollbackAsync();
                        return coreResult;
                    }

                    await transaction.CommitAsync();
                    return coreResult;
                }
                catch (DbUpdateConcurrencyException)
                {
                    await transaction.RollbackAsync();
                    return Fail("حدث تعارض تزامن أثناء التحصيل بواسطة مستخدم آخر. يرجى تحديث البيانات والمحاولة.");
                }
                catch (Exception ex)
                {
                    await transaction.RollbackAsync();
                    return Fail($"فشلت عملية التحصيل: {ex.Message}");
                }
            });
        }

        public async Task<BatchChequeCollectionResultDto> BatchCollectChequesAsync(BatchCollectChequesDto dto)
        {
            static BatchChequeCollectionResultDto BatchFail(string msg) => new() { Success = false, Message = msg };

            if (dto.Items == null || !dto.Items.Any())
                return BatchFail("يرجى اختيار شيك واحد على الأقل للتحصيل.");

            if (dto.Items.Any(i => i.AmountForeign <= 0))
                return BatchFail("مبلغ التحصيل لكل شيك محدد يجب أن يكون أكبر من الصفر.");

            var distinctItems = dto.Items
                .GroupBy(i => i.ChequeId)
                .Select(g => new BatchCollectChequeLineDto
                {
                    ChequeId = g.Key,
                    AmountForeign = g.Sum(x => x.AmountForeign),
                    ExchangeRate = g.First().ExchangeRate
                })
                .ToList();

            if (dto.TargetAccountId <= 0)
                return BatchFail("يرجى اختيار الحساب البنكي أو الخزينة المستلمة.");

            var (isPeriodAllowed, periodError) = await _fiscalPeriodService.ValidateDatePeriodAsync(dto.CollectionDate);
            if (!isPeriodAllowed)
                return BatchFail(periodError ?? "الفترة المالية مغلقة.");

            int currentBranchId = _currentUser.BranchId;
            var activeFy = await _context.FiscalYears.AsNoTracking()
                .FirstOrDefaultAsync(f => f.IsActive && !f.IsClosed && dto.CollectionDate >= f.StartDate && dto.CollectionDate <= f.EndDate);
            if (activeFy == null)
                return BatchFail("لا توجد سنة مالية نشطة ومفتوحة تغطي تاريخ التحصيل.");

            var targetAccount = await _context.GLAccounts.AsNoTracking().FirstOrDefaultAsync(a => a.Id == dto.TargetAccountId && a.IsActive && !a.IsGroup);
            if (targetAccount == null)
                return BatchFail("حساب البنك أو الخزينة المحدد غير موجود أو غير نشط.");

            if (targetAccount.BranchId.HasValue && currentBranchId > 0 && targetAccount.BranchId.Value != currentBranchId)
                return BatchFail("حساب البنك أو الخزينة المحدد مخصص لفرع آخر.");

            bool isTargetAccountBlocked = await _context.AccountPermissions.AsNoTracking()
                .AnyAsync(p => p.UserId == _currentUser.UserId && p.AccountId == dto.TargetAccountId && !p.CanPost);
            if (isTargetAccountBlocked)
                return BatchFail("غير مصرح لك باستخدام الحساب البنكي أو الخزينة المحددة.");

            var underCollectionAccount = await ResolveSystemChequeAccountAsync("Cheques.UnderCollectionAccountCode", "11010302");
            bool targetUsesBase = false;
            int? targetCurrencyId = targetAccount.CurrencyId;
            if (targetCurrencyId.HasValue)
            {
                var tCurr = await _context.Currencies.AsNoTracking().FirstOrDefaultAsync(c => c.Id == targetCurrencyId.Value);
                targetUsesBase = tCurr != null && tCurr.IsBaseCurrency;
            }

            var strategy = _context.Database.CreateExecutionStrategy();
            return await strategy.ExecuteAsync(async () =>
            {
                using var transaction = await _context.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
                try
                {
                    var collectionNumbers = new List<string>();
                    var jvIds = new List<int>();
                    decimal totalCollected = 0m;

                    foreach (var item in distinctItems)
                    {
                        var res = await CollectSingleChequeCoreAsync(
                            item.ChequeId, item.AmountForeign, dto.CollectionDate, dto.CollectionMethod,
                            dto.TargetAccountId, dto.BankReferenceNumber, dto.Notes,
                            currentBranchId, activeFy.Id, targetAccount, underCollectionAccount,
                            targetUsesBase && targetCurrencyId.HasValue,
                            targetCurrencyId ?? 0, 1.0m,
                            item.ExchangeRate);

                        if (!res.Success)
                        {
                            await transaction.RollbackAsync();
                            return BatchFail(res.Message);
                        }

                        if (!string.IsNullOrWhiteSpace(res.OperationNumber))
                            collectionNumbers.Add(res.OperationNumber);
                        if (res.JournalEntryHeaderId.HasValue)
                            jvIds.Add(res.JournalEntryHeaderId.Value);
                        totalCollected += item.AmountForeign;
                    }

                    await transaction.CommitAsync();
                    return new BatchChequeCollectionResultDto
                    {
                        Success = true,
                        Message = $"تم تحصيل ({distinctItems.Count}) شيك بنجاح بإجمالي ({totalCollected:N2}) وإنشاء ({jvIds.Count}) قيد محاسبي مستقل.",
                        CollectedCount = distinctItems.Count,
                        TotalCollectedForeign = totalCollected,
                        CollectionNumbers = collectionNumbers,
                        JournalEntryIds = jvIds
                    };
                }
                catch (DbUpdateConcurrencyException)
                {
                    await transaction.RollbackAsync();
                    return BatchFail("حدث تعارض تزامن أثناء التحصيل المجمع بواسطة مستخدم آخر. يرجى تحديث البيانات والمحاولة.");
                }
                catch (Exception ex)
                {
                    await transaction.RollbackAsync();
                    return BatchFail($"فشلت عملية التحصيل المجمع: {ex.Message}");
                }
            });
        }

        private async Task<ChequeOperationResultDto> CollectSingleChequeCoreAsync(
            int chequeId,
            decimal amountForeign,
            DateTime collectionDate,
            ChequeCollectionMethod collectionMethod,
            int targetAccountId,
            string? bankReferenceNumber,
            string? notes,
            int currentBranchId,
            int fiscalYearId,
            GLAccount targetAccount,
            GLAccount? underCollectionAccount,
            bool targetUsesBaseCurrencyIfDiff,
            int targetCurrencyIdIfDiff,
            decimal targetBaseRate,
            decimal? exchangeRateOverride = null)
        {
            var cheque = await LockChequeAsync(chequeId);
            if (cheque == null)
                return Fail($"الشيك رقم {chequeId} غير موجود.");

            if (currentBranchId > 0 && cheque.BranchId != currentBranchId)
                return Fail($"غير مصرح لك بتحصيل الشيك ({cheque.ChequeNumber}) لأنه تابع لفرع آخر.");

            if (cheque.Status != ChequeStatus.Received &&
                cheque.Status != ChequeStatus.InPortfolio &&
                cheque.Status != ChequeStatus.Deposited &&
                cheque.Status != ChequeStatus.PartiallyCollected)
            {
                return Fail($"لا يمكن تحصيل الشيك ({cheque.ChequeNumber}) في حالته الحالية ({GetStatusTextAr(cheque.Status)}).");
            }

            if (amountForeign > cheque.RemainingAmountForeign)
                return Fail($"مبلغ التحصيل ({amountForeign:N2}) للشيك ({cheque.ChequeNumber}) يتجاوز المبلغ المتبقي ({cheque.RemainingAmountForeign:N2}).");

            if (exchangeRateOverride.HasValue && exchangeRateOverride.Value <= 0)
                return Fail($"سعر الصرف للشيك ({cheque.ChequeNumber}) يجب أن يكون أكبر من الصفر.");

            var chequeCurrency = await _context.Currencies.AsNoTracking()
                .FirstOrDefaultAsync(c => c.Id == cheque.CurrencyId);
            decimal effectiveRate = exchangeRateOverride.HasValue
                ? Math.Round(exchangeRateOverride.Value, 6)
                : cheque.ExchangeRate;

            if (chequeCurrency?.IsBaseCurrency == true && effectiveRate != cheque.ExchangeRate)
                return Fail($"لا يمكن تعديل سعر الصرف لشيك بعملة الأساس ({cheque.ChequeNumber}).");

            bool isFullRemaining = amountForeign == cheque.RemainingAmountForeign;
            decimal creditLocal = isFullRemaining
                ? cheque.RemainingAmountLocal
                : Math.Round(amountForeign * cheque.ExchangeRate, 4);
            decimal debitLocal = effectiveRate == cheque.ExchangeRate
                ? creditLocal
                : Math.Round(amountForeign * effectiveRate, 4);
            decimal fxDiff = Math.Round(debitLocal - creditLocal, 4);

            int sourceAccountId = cheque.CurrentDepositId.HasValue && underCollectionAccount != null
                ? underCollectionAccount.Id
                : cheque.ReceivedAccountId;

            string collectionNumber = await _codeSequence.GetNextCodeAsync("ChequeCollection", cheque.BranchId);

            var collection = new ChequeCollection
            {
                BranchId = cheque.BranchId,
                FiscalYearId = fiscalYearId,
                CollectionNumber = collectionNumber,
                BankReferenceNumber = bankReferenceNumber?.Trim(),
                CollectionDate = collectionDate.Date,
                ChequeId = cheque.Id,
                CollectionMethod = collectionMethod,
                TargetAccountId = targetAccountId,
                SourceAccountId = sourceAccountId,
                CurrencyId = cheque.CurrencyId,
                ExchangeRate = effectiveRate,
                AmountForeign = amountForeign,
                AmountLocal = debitLocal,
                ReturnedAmountForeign = 0m,
                ReturnedAmountLocal = 0m,
                Notes = notes?.Trim(),
                CreatedAt = DateTime.UtcNow,
                CreatedByUserId = _currentUser.UserId
            };

            _context.ChequeCollections.Add(collection);
            await _context.SaveChangesAsync();

            bool useBaseForTarget = targetUsesBaseCurrencyIfDiff && targetCurrencyIdIfDiff > 0 && targetCurrencyIdIfDiff != cheque.CurrencyId;
            int debitCurrencyId = useBaseForTarget ? targetCurrencyIdIfDiff : cheque.CurrencyId;
            decimal debitRate = useBaseForTarget ? targetBaseRate : effectiveRate;
            decimal debitForeign = useBaseForTarget ? debitLocal : amountForeign;

            var jvLines = new List<JournalEntryLine>
            {
                new JournalEntryLine
                {
                    LineNumber = 1,
                    AccountId = targetAccountId,
                    SubLedgerType = SubLedgerType.None,
                    CurrencyId = debitCurrencyId,
                    ExchangeRate = debitRate,
                    DebitForeign = debitForeign,
                    DebitLocal = debitLocal,
                    CreditForeign = 0,
                    CreditLocal = 0,
                    Description = $"تحصيل شيك رقم {cheque.ChequeNumber} إلى {targetAccount.LocalizedName}",
                    CreatedAt = DateTime.UtcNow
                },
                new JournalEntryLine
                {
                    LineNumber = 2,
                    AccountId = sourceAccountId,
                    SubLedgerType = SubLedgerType.None,
                    CurrencyId = cheque.CurrencyId,
                    ExchangeRate = cheque.ExchangeRate,
                    DebitForeign = 0,
                    DebitLocal = 0,
                    CreditForeign = amountForeign,
                    CreditLocal = creditLocal,
                    Description = $"إقفال شيك رقم {cheque.ChequeNumber} عند التحصيل",
                    CreatedAt = DateTime.UtcNow
                }
            };

            if (fxDiff != 0)
            {
                bool isGain = fxDiff > 0;
                var fxAccount = await ResolveFxDifferenceAccountAsync(isGain);
                if (fxAccount == null)
                    return Fail("لم يتم العثور على حساب فروق العملة (أرباح/خسائر) لتسجيل فرق سعر الصرف.");

                var baseCurrency = await _context.Currencies.AsNoTracking()
                    .FirstOrDefaultAsync(c => c.IsBaseCurrency) ?? chequeCurrency;
                int baseCurrId = baseCurrency?.Id ?? cheque.CurrencyId;
                decimal absDiff = Math.Abs(fxDiff);

                jvLines.Add(new JournalEntryLine
                {
                    LineNumber = 3,
                    AccountId = fxAccount.Id,
                    SubLedgerType = SubLedgerType.None,
                    CurrencyId = baseCurrId,
                    ExchangeRate = 1.0m,
                    DebitForeign = isGain ? 0m : absDiff,
                    DebitLocal = isGain ? 0m : absDiff,
                    CreditForeign = isGain ? absDiff : 0m,
                    CreditLocal = isGain ? absDiff : 0m,
                    Description = isGain
                        ? $"أرباح فروق عملة تحصيل شيك رقم {cheque.ChequeNumber}"
                        : $"خسائر فروق عملة تحصيل شيك رقم {cheque.ChequeNumber}",
                    CreatedAt = DateTime.UtcNow
                });
            }

            var jvHeader = new JournalEntryHeader
            {
                BranchId = cheque.BranchId,
                FiscalYearId = fiscalYearId,
                EntryDate = collectionDate.Date,
                EntryNumber = $"JV-{collectionNumber}",
                Description = $"تحصيل شيك رقم {cheque.ChequeNumber} ({collectionNumber}) إلى {targetAccount.LocalizedName}",
                ReferenceNumber = collectionNumber,
                Notes = notes?.Trim(),
                Status = JournalEntryStatus.Posted,
                SourceDocumentType = SourceDocumentType.ChequeCollection,
                SourceDocumentId = collection.Id,
                TotalDebitLocal = jvLines.Sum(l => l.DebitLocal),
                TotalCreditLocal = jvLines.Sum(l => l.CreditLocal),
                PostedAt = DateTime.UtcNow,
                PostedByUserId = _currentUser.UserId,
                CreatedAt = DateTime.UtcNow,
                Lines = jvLines
            };

            await _validationService.ValidateAsync(jvHeader, _currentUser.UserId, isManualAction: false);
            _context.JournalEntryHeaders.Add(jvHeader);
            await _context.SaveChangesAsync();

            collection.JournalEntryHeaderId = jvHeader.Id;

            var oldStatus = cheque.Status;
            cheque.CollectedAmountForeign += amountForeign;
            cheque.CollectedAmountLocal += creditLocal;
            cheque.RemainingAmountForeign = cheque.OriginalAmountForeign - (cheque.CollectedAmountForeign - cheque.ReturnedAmountForeign);
            cheque.RemainingAmountLocal = cheque.OriginalAmountLocal - (cheque.CollectedAmountLocal - cheque.ReturnedAmountLocal);
            cheque.Status = cheque.RemainingAmountForeign <= 0 ? ChequeStatus.FullyCollected : ChequeStatus.PartiallyCollected;
            cheque.UpdatedAt = DateTime.UtcNow;
            cheque.UpdatedByUserId = _currentUser.UserId;

            var vl = cheque.VoucherLineId.HasValue
                ? await _context.VoucherLines.FirstOrDefaultAsync(l => l.Id == cheque.VoucherLineId.Value)
                : null;
            if (vl != null)
            {
                vl.ChequeStatus = cheque.Status;
                vl.UpdatedAt = DateTime.UtcNow;
            }

            _context.ChequeHistories.Add(new ChequeHistory
            {
                ChequeId = cheque.Id,
                BranchId = cheque.BranchId,
                OperationDate = collectionDate.Date,
                OperationType = cheque.Status == ChequeStatus.FullyCollected ? ChequeOperationType.FullCollection : ChequeOperationType.PartialCollection,
                OldStatus = oldStatus,
                NewStatus = cheque.Status,
                AmountForeign = amountForeign,
                AmountLocal = debitLocal,
                ReferenceType = "ChequeCollection",
                ReferenceId = collection.Id,
                ReferenceNumber = collectionNumber,
                JournalEntryHeaderId = jvHeader.Id,
                AccountId = targetAccountId,
                Notes = $"تحصيل {(cheque.Status == ChequeStatus.FullyCollected ? "كامل" : "جزئي")} إلى ({targetAccount.Code} - {targetAccount.LocalizedName}) {notes}".Trim(),
                CreatedAt = DateTime.UtcNow,
                CreatedByUserId = _currentUser.UserId
            });

            await _context.SaveChangesAsync();
            await _audit.LogCreateAsync(SC_Code, SC_Name, SC_Module, "ChequeCollection", collection.Id.ToString(), new
            {
                collection.Id,
                collection.CollectionNumber,
                collection.ChequeId,
                collection.AmountForeign,
                collection.AmountLocal,
                NewChequeStatus = cheque.Status
            });

            return new ChequeOperationResultDto
            {
                Success = true,
                Message = $"تم تسجيل عملية التحصيل ({collectionNumber}) بمبلغ {amountForeign:N2} بنجاح.",
                OperationId = collection.Id,
                OperationNumber = collectionNumber,
                JournalEntryHeaderId = jvHeader.Id
            };
        }

        public async Task<ChequeOperationResultDto> ReturnChequeAsync(CreateChequeReturnDto dto)
        {
            if (string.IsNullOrWhiteSpace(dto.ReturnReason))
                return Fail("يرجى إدخال سبب الرفض أو الرجوع.");

            var (isPeriodAllowed, periodError) = await _fiscalPeriodService.ValidateDatePeriodAsync(dto.ReturnDate);
            if (!isPeriodAllowed)
                return Fail(periodError ?? "الفترة المالية مغلقة.");

            int currentBranchId = _currentUser.BranchId;
            var activeFy = await _context.FiscalYears.AsNoTracking()
                .FirstOrDefaultAsync(f => f.IsActive && !f.IsClosed && dto.ReturnDate >= f.StartDate && dto.ReturnDate <= f.EndDate);
            if (activeFy == null)
                return Fail("لا توجد سنة مالية نشطة ومفتوحة تغطي تاريخ المرتجع.");

            var underCollectionAccount = await ResolveSystemChequeAccountAsync("Cheques.UnderCollectionAccountCode", "11010302");

            var strategy = _context.Database.CreateExecutionStrategy();
            return await strategy.ExecuteAsync(async () =>
            {
                using var transaction = await _context.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
                try
                {
                    var cheque = await LockChequeAsync(dto.ChequeId);
                    if (cheque == null)
                        return Fail("الشيك غير موجود.");

                    if (currentBranchId > 0 && cheque.BranchId != currentBranchId)
                        return Fail("غير مصرح لك بالتعامل مع شيك تابع لفرع آخر.");

                    if (cheque.Status == ChequeStatus.Cancelled)
                        return Fail("لا يمكن تسجيل مرتجع لشيك ملغي.");

                    string returnNumber = await _codeSequence.GetNextCodeAsync("ChequeReturn", cheque.BranchId);
                    decimal returnForeign = dto.AmountForeign;
                    decimal returnLocal = 0m;
                    JournalEntryHeader? jvHeader = null;

                    if (dto.ChequeCollectionId.HasValue && dto.ChequeCollectionId.Value > 0)
                    {
                        if (dto.ReturnToCustomer)
                            return Fail("يرجى أولاً رد التحصيل إلى الحافظة/تحت التحصيل، ثم تنفيذ رد الشيك على حساب العميل.");
                        var collection = await _context.ChequeCollections
                            .FirstOrDefaultAsync(c => c.Id == dto.ChequeCollectionId.Value && c.ChequeId == cheque.Id);
                        if (collection == null)
                            return Fail("عملية التحصيل المحددة غير موجودة لهذا الشيك.");

                        decimal availableToReturn = collection.AmountForeign - collection.ReturnedAmountForeign;
                        if (returnForeign <= 0 || returnForeign > availableToReturn)
                            return Fail($"قيمة المرتجع ({returnForeign:N2}) يجب أن تكون أكبر من صفر ولا تتجاوز المبلغ المحصل المتاح للرجوع ({availableToReturn:N2}).");

                        bool isFullCollectionReturn = returnForeign == availableToReturn;
                        returnLocal = isFullCollectionReturn
                            ? (collection.AmountLocal - collection.ReturnedAmountLocal)
                            : Math.Round(returnForeign * collection.ExchangeRate, 4);

                        collection.ReturnedAmountForeign += returnForeign;
                        collection.ReturnedAmountLocal += returnLocal;
                        collection.UpdatedAt = DateTime.UtcNow;

                        cheque.ReturnedAmountForeign += returnForeign;
                        cheque.ReturnedAmountLocal += returnLocal;

                        if (dto.ReopenChequeBalance)
                        {
                            cheque.RemainingAmountForeign = cheque.OriginalAmountForeign - (cheque.CollectedAmountForeign - cheque.ReturnedAmountForeign);
                            cheque.RemainingAmountLocal = cheque.OriginalAmountLocal - (cheque.CollectedAmountLocal - cheque.ReturnedAmountLocal);
                        }

                        var targetAccount = await _context.GLAccounts.AsNoTracking().FirstOrDefaultAsync(a => a.Id == collection.TargetAccountId);
                        bool targetUsesBase = false;
                        if (targetAccount != null && targetAccount.CurrencyId.HasValue && targetAccount.CurrencyId.Value != cheque.CurrencyId)
                        {
                            var tCurr = await _context.Currencies.AsNoTracking().FirstOrDefaultAsync(c => c.Id == targetAccount.CurrencyId.Value);
                            targetUsesBase = tCurr != null && tCurr.IsBaseCurrency;
                        }
                        int creditCurrencyId = targetUsesBase ? targetAccount!.CurrencyId!.Value : cheque.CurrencyId;
                        decimal creditRate = targetUsesBase ? 1.0m : cheque.ExchangeRate;
                        decimal creditForeign = targetUsesBase ? returnLocal : returnForeign;

                        jvHeader = new JournalEntryHeader
                        {
                            BranchId = cheque.BranchId,
                            FiscalYearId = activeFy.Id,
                            EntryDate = dto.ReturnDate.Date,
                            EntryNumber = $"JV-{returnNumber}",
                            Description = $"مرتجع تحصيل شيك رقم {cheque.ChequeNumber} ({returnNumber}) - {dto.ReturnReason}",
                            ReferenceNumber = returnNumber,
                            Notes = dto.Notes?.Trim(),
                            Status = JournalEntryStatus.Posted,
                            SourceDocumentType = SourceDocumentType.ChequeReturn,
                            TotalDebitLocal = returnLocal,
                            TotalCreditLocal = returnLocal,
                            PostedAt = DateTime.UtcNow,
                            PostedByUserId = _currentUser.UserId,
                            CreatedAt = DateTime.UtcNow,
                            Lines = new List<JournalEntryLine>
                            {
                                new JournalEntryLine
                                {
                                    LineNumber = 1,
                                    AccountId = collection.SourceAccountId,
                                    SubLedgerType = SubLedgerType.None,
                                    CurrencyId = cheque.CurrencyId,
                                    ExchangeRate = cheque.ExchangeRate,
                                    DebitForeign = returnForeign,
                                    DebitLocal = returnLocal,
                                    CreditForeign = 0,
                                    CreditLocal = 0,
                                    Description = $"إعادة شيك رقم {cheque.ChequeNumber} بسبب: {dto.ReturnReason}",
                                    CreatedAt = DateTime.UtcNow
                                },
                                new JournalEntryLine
                                {
                                    LineNumber = 2,
                                    AccountId = collection.TargetAccountId,
                                    SubLedgerType = SubLedgerType.None,
                                    CurrencyId = creditCurrencyId,
                                    ExchangeRate = creditRate,
                                    DebitForeign = 0,
                                    DebitLocal = 0,
                                    CreditForeign = creditForeign,
                                    CreditLocal = returnLocal,
                                    Description = $"خصم مرتجع شيك رقم {cheque.ChequeNumber}",
                                    CreatedAt = DateTime.UtcNow
                                }
                            }
                        };
                    }
                    else
                    {
                        if (cheque.Status != ChequeStatus.Deposited && cheque.Status != ChequeStatus.InPortfolio && cheque.Status != ChequeStatus.Received)
                            return Fail("يرجى تحديد عملية التحصيل المراد إرجاعها، أو أن يكون الشيك غير محصل.");

                        returnForeign = returnForeign > 0 ? returnForeign : cheque.RemainingAmountForeign;
                        if (returnForeign <= 0 || returnForeign > cheque.RemainingAmountForeign)
                            return Fail($"قيمة المرتجع ({returnForeign:N2}) يجب أن تكون أكبر من صفر ولا تتجاوز المبلغ المتبقي ({cheque.RemainingAmountForeign:N2}).");

                        returnLocal = returnForeign == cheque.RemainingAmountForeign
                            ? cheque.RemainingAmountLocal
                            : Math.Round(returnForeign * cheque.ExchangeRate, 4);

                        if (dto.ReturnToCustomer)
                        {
                            dto.ReopenChequeBalance = false;
                        }

                        cheque.ReturnedAmountForeign += returnForeign;
                        cheque.ReturnedAmountLocal += returnLocal;
                        if (!dto.ReopenChequeBalance)
                        {
                            cheque.RemainingAmountForeign = 0m;
                            cheque.RemainingAmountLocal = 0m;
                        }

                        if (dto.ReturnToCustomer)
                        {
                            var customer = await _context.Customers
                                .Include(c => c.CustomerCategory)
                                .AsNoTracking()
                                .FirstOrDefaultAsync(c => c.Id == cheque.CustomerId);
                            int? customerAccId = customer?.FinancialAccountId ?? customer?.CustomerCategory?.ControlAccountId;
                            if (!customerAccId.HasValue || customerAccId.Value <= 0)
                            {
                                var defaultCustAcc = await _context.GLAccounts.IgnoreQueryFilters().AsNoTracking()
                                    .FirstOrDefaultAsync(a => a.Code == "110201" && a.IsActive && !a.IsGroup);
                                customerAccId = defaultCustAcc?.Id;
                            }
                            if (!customerAccId.HasValue || customerAccId.Value <= 0)
                                return Fail("تعذر تحديد حساب العميل المحاسبي لرد الشيك عليه.");

                            int creditSourceAccId = (cheque.CurrentDepositId.HasValue && underCollectionAccount != null)
                                ? underCollectionAccount.Id
                                : cheque.ReceivedAccountId;

                            jvHeader = new JournalEntryHeader
                            {
                                BranchId = cheque.BranchId,
                                FiscalYearId = activeFy.Id,
                                EntryDate = dto.ReturnDate.Date,
                                EntryNumber = $"JV-{returnNumber}",
                                Description = $"رد شيك مرتجع رقم {cheque.ChequeNumber} على حساب العميل ({returnNumber}) - {dto.ReturnReason}",
                                ReferenceNumber = returnNumber,
                                Notes = dto.Notes?.Trim(),
                                Status = JournalEntryStatus.Posted,
                                SourceDocumentType = SourceDocumentType.ChequeReturn,
                                TotalDebitLocal = returnLocal,
                                TotalCreditLocal = returnLocal,
                                PostedAt = DateTime.UtcNow,
                                PostedByUserId = _currentUser.UserId,
                                CreatedAt = DateTime.UtcNow,
                                Lines = new List<JournalEntryLine>
                                {
                                    new JournalEntryLine
                                    {
                                        LineNumber = 1,
                                        AccountId = customerAccId.Value,
                                        SubLedgerType = SubLedgerType.Customer,
                                        SubLedgerId = cheque.CustomerId,
                                        CurrencyId = cheque.CurrencyId,
                                        ExchangeRate = cheque.ExchangeRate,
                                        DebitForeign = returnForeign,
                                        DebitLocal = returnLocal,
                                        CreditForeign = 0,
                                        CreditLocal = 0,
                                        Description = $"رد شيك مرتجع رقم {cheque.ChequeNumber} على حساب العميل - {dto.ReturnReason}",
                                        CreatedAt = DateTime.UtcNow
                                    },
                                    new JournalEntryLine
                                    {
                                        LineNumber = 2,
                                        AccountId = creditSourceAccId,
                                        SubLedgerType = SubLedgerType.None,
                                        CurrencyId = cheque.CurrencyId,
                                        ExchangeRate = cheque.ExchangeRate,
                                        DebitForeign = 0,
                                        DebitLocal = 0,
                                        CreditForeign = returnForeign,
                                        CreditLocal = returnLocal,
                                        Description = $"إقفال شيك مرتجع رقم {cheque.ChequeNumber} بالرد على العميل",
                                        CreatedAt = DateTime.UtcNow
                                    }
                                }
                            };
                        }
                        else if (cheque.CurrentDepositId.HasValue && underCollectionAccount != null && cheque.ReceivedAccountId != underCollectionAccount.Id)
                        {
                            jvHeader = new JournalEntryHeader
                            {
                                BranchId = cheque.BranchId,
                                FiscalYearId = activeFy.Id,
                                EntryDate = dto.ReturnDate.Date,
                                EntryNumber = $"JV-{returnNumber}",
                                Description = $"ارتجاع شيك مودع رقم {cheque.ChequeNumber} ({returnNumber}) - {dto.ReturnReason}",
                                ReferenceNumber = returnNumber,
                                Notes = dto.Notes?.Trim(),
                                Status = JournalEntryStatus.Posted,
                                SourceDocumentType = SourceDocumentType.ChequeReturn,
                                TotalDebitLocal = returnLocal,
                                TotalCreditLocal = returnLocal,
                                PostedAt = DateTime.UtcNow,
                                PostedByUserId = _currentUser.UserId,
                                CreatedAt = DateTime.UtcNow,
                                Lines = new List<JournalEntryLine>
                                {
                                    new JournalEntryLine
                                    {
                                        LineNumber = 1,
                                        AccountId = cheque.ReceivedAccountId,
                                        SubLedgerType = SubLedgerType.None,
                                        CurrencyId = cheque.CurrencyId,
                                        ExchangeRate = cheque.ExchangeRate,
                                        DebitForeign = returnForeign,
                                        DebitLocal = returnLocal,
                                        CreditForeign = 0,
                                        CreditLocal = 0,
                                        Description = $"إعادة شيك مرتجع رقم {cheque.ChequeNumber} من التحصيل",
                                        CreatedAt = DateTime.UtcNow
                                    },
                                    new JournalEntryLine
                                    {
                                        LineNumber = 2,
                                        AccountId = underCollectionAccount.Id,
                                        SubLedgerType = SubLedgerType.None,
                                        CurrencyId = cheque.CurrencyId,
                                        ExchangeRate = cheque.ExchangeRate,
                                        DebitForeign = 0,
                                        DebitLocal = 0,
                                        CreditForeign = returnForeign,
                                        CreditLocal = returnLocal,
                                        Description = $"إقفال شيك تحت التحصيل رقم {cheque.ChequeNumber} (مرتجع)",
                                        CreatedAt = DateTime.UtcNow
                                    }
                                }
                            };
                        }
                        cheque.CurrentDepositId = null;
                    }

                    decimal bankFeeForeign = dto.BankFeeAmountForeign > 0 ? dto.BankFeeAmountForeign : 0m;
                    decimal bankFeeLocal = bankFeeForeign > 0 ? Math.Round(bankFeeForeign * cheque.ExchangeRate, 4) : 0m;

                    var chequeReturn = new ChequeReturn
                    {
                        BranchId = cheque.BranchId,
                        FiscalYearId = activeFy.Id,
                        ReturnNumber = returnNumber,
                        ReturnDate = dto.ReturnDate.Date,
                        ChequeId = cheque.Id,
                        ChequeCollectionId = dto.ChequeCollectionId,
                        BankId = dto.BankId ?? cheque.DepositBankId ?? cheque.BankId,
                        ReturnReason = dto.ReturnReason.Trim(),
                        CurrencyId = cheque.CurrencyId,
                        ExchangeRate = cheque.ExchangeRate,
                        AmountForeign = returnForeign,
                        AmountLocal = returnLocal,
                        BankFeeAmountForeign = bankFeeForeign,
                        BankFeeAmountLocal = bankFeeLocal,
                        BankFeeAccountId = dto.BankFeeAccountId,
                        ReopenChequeBalance = dto.ReopenChequeBalance,
                        Notes = dto.Notes?.Trim(),
                        AttachmentPath = dto.AttachmentPath?.Trim(),
                        CreatedAt = DateTime.UtcNow,
                        CreatedByUserId = _currentUser.UserId
                    };

                    _context.ChequeReturns.Add(chequeReturn);
                    await _context.SaveChangesAsync();

                    if (bankFeeForeign > 0)
                    {
                        var feeExpenseAcc = dto.BankFeeAccountId.HasValue && dto.BankFeeAccountId.Value > 0
                            ? await _context.GLAccounts.AsNoTracking().FirstOrDefaultAsync(a => a.Id == dto.BankFeeAccountId.Value && a.IsActive && !a.IsGroup)
                            : await _context.GLAccounts.IgnoreQueryFilters().AsNoTracking()
                                .FirstOrDefaultAsync(a => a.IsActive && !a.IsGroup && (a.Code == "520301" || a.Code == "5203" || a.NameAr.Contains("مصاريف بنكية") || a.NameAr.Contains("عمولات بنكية")));

                        int? feeBankAccId = dto.FeeBankAccountId ?? cheque.DepositBankAccountId;
                        if (!feeBankAccId.HasValue && dto.ChequeCollectionId.HasValue)
                        {
                            var colForFee = await _context.ChequeCollections.AsNoTracking().FirstOrDefaultAsync(c => c.Id == dto.ChequeCollectionId.Value);
                            feeBankAccId = colForFee?.TargetAccountId;
                        }

                        if (feeExpenseAcc == null || !feeBankAccId.HasValue || feeBankAccId.Value <= 0)
                            return Fail("لتسجيل رسوم الارتداد البنكية يرجى تحديد حساب مصاريف البنوك والحساب البنكي المخصوم منه الرسوم.");

                        if (jvHeader == null)
                        {
                            jvHeader = new JournalEntryHeader
                            {
                                BranchId = cheque.BranchId,
                                FiscalYearId = activeFy.Id,
                                EntryDate = dto.ReturnDate.Date,
                                EntryNumber = $"JV-{returnNumber}",
                                Description = $"رسوم ارتداد شيك رقم {cheque.ChequeNumber} ({returnNumber})",
                                ReferenceNumber = returnNumber,
                                Notes = dto.Notes?.Trim(),
                                Status = JournalEntryStatus.Posted,
                                SourceDocumentType = SourceDocumentType.ChequeReturn,
                                TotalDebitLocal = 0m,
                                TotalCreditLocal = 0m,
                                PostedAt = DateTime.UtcNow,
                                PostedByUserId = _currentUser.UserId,
                                CreatedAt = DateTime.UtcNow,
                                Lines = new List<JournalEntryLine>()
                            };
                        }

                        int nextLineNum = jvHeader.Lines.Count + 1;
                        jvHeader.Lines.Add(new JournalEntryLine
                        {
                            LineNumber = nextLineNum++,
                            AccountId = feeExpenseAcc.Id,
                            SubLedgerType = SubLedgerType.None,
                            CurrencyId = cheque.CurrencyId,
                            ExchangeRate = cheque.ExchangeRate,
                            DebitForeign = bankFeeForeign,
                            DebitLocal = bankFeeLocal,
                            CreditForeign = 0,
                            CreditLocal = 0,
                            Description = $"رسوم ارتداد بنكية - شيك رقم {cheque.ChequeNumber}",
                            CreatedAt = DateTime.UtcNow
                        });
                        jvHeader.Lines.Add(new JournalEntryLine
                        {
                            LineNumber = nextLineNum++,
                            AccountId = feeBankAccId.Value,
                            SubLedgerType = SubLedgerType.None,
                            CurrencyId = cheque.CurrencyId,
                            ExchangeRate = cheque.ExchangeRate,
                            DebitForeign = 0,
                            DebitLocal = 0,
                            CreditForeign = bankFeeForeign,
                            CreditLocal = bankFeeLocal,
                            Description = $"خصم رسوم ارتداد شيك رقم {cheque.ChequeNumber}",
                            CreatedAt = DateTime.UtcNow
                        });
                        jvHeader.TotalDebitLocal += bankFeeLocal;
                        jvHeader.TotalCreditLocal += bankFeeLocal;
                    }

                    if (jvHeader != null)
                    {
                        jvHeader.SourceDocumentId = chequeReturn.Id;
                        await _validationService.ValidateAsync(jvHeader, _currentUser.UserId, isManualAction: false);
                        _context.JournalEntryHeaders.Add(jvHeader);
                        await _context.SaveChangesAsync();
                        chequeReturn.JournalEntryHeaderId = jvHeader.Id;
                    }

                    var oldStatus = cheque.Status;
                    decimal netCollected = cheque.CollectedAmountForeign - cheque.ReturnedAmountForeign;
                    if (dto.ChequeCollectionId.HasValue && dto.ChequeCollectionId.Value > 0 && dto.ReopenChequeBalance)
                    {
                        cheque.Status = netCollected > 0
                            ? ChequeStatus.PartiallyCollected
                            : (cheque.CurrentDepositId.HasValue ? ChequeStatus.Deposited : ChequeStatus.InPortfolio);
                    }
                    else
                    {
                        cheque.Status = ChequeStatus.Returned;
                    }
                    cheque.UpdatedAt = DateTime.UtcNow;
                    cheque.UpdatedByUserId = _currentUser.UserId;

                    var vl = cheque.VoucherLineId.HasValue
                        ? await _context.VoucherLines.FirstOrDefaultAsync(l => l.Id == cheque.VoucherLineId.Value)
                        : null;
                    if (vl != null)
                    {
                        vl.ChequeStatus = cheque.Status;
                        vl.UpdatedAt = DateTime.UtcNow;
                    }

                    _context.ChequeHistories.Add(new ChequeHistory
                    {
                        ChequeId = cheque.Id,
                        BranchId = cheque.BranchId,
                        OperationDate = dto.ReturnDate.Date,
                        OperationType = ChequeOperationType.Returned,
                        OldStatus = oldStatus,
                        NewStatus = cheque.Status,
                        AmountForeign = returnForeign,
                        AmountLocal = returnLocal,
                        ReferenceType = "ChequeReturn",
                        ReferenceId = chequeReturn.Id,
                        ReferenceNumber = returnNumber,
                        JournalEntryHeaderId = jvHeader?.Id,
                        Notes = $"مرتجع شيك: {dto.ReturnReason.Trim()}",
                        CreatedAt = DateTime.UtcNow,
                        CreatedByUserId = _currentUser.UserId
                    });

                    await _context.SaveChangesAsync();
                    await _audit.LogCreateAsync(SC_Code, SC_Name, SC_Module, "ChequeReturn", chequeReturn.Id.ToString(), new
                    {
                        chequeReturn.Id,
                        chequeReturn.ReturnNumber,
                        chequeReturn.ChequeId,
                        chequeReturn.AmountForeign,
                        chequeReturn.ReturnReason,
                        NewChequeStatus = cheque.Status
                    });

                    await transaction.CommitAsync();
                    return new ChequeOperationResultDto
                    {
                        Success = true,
                        Message = $"تم تسجيل مرتجع الشيك ({returnNumber}) بنجاح.",
                        OperationId = chequeReturn.Id,
                        OperationNumber = returnNumber,
                        JournalEntryHeaderId = jvHeader?.Id
                    };
                }
                catch (DbUpdateConcurrencyException)
                {
                    await transaction.RollbackAsync();
                    return Fail("حدث تعارض تزامن أثناء تسجيل المرتجع.");
                }
                catch (Exception ex)
                {
                    await transaction.RollbackAsync();
                    return Fail($"فشل تسجيل المرتجع: {ex.Message}");
                }
            });
        }

        public async Task<ChequeOperationResultDto> CancelChequeAsync(int chequeId, string reason)
        {
            if (string.IsNullOrWhiteSpace(reason))
                return Fail("يرجى إدخال سبب الإلغاء.");

            var cheque = await LockChequeAsync(chequeId);
            if (cheque == null)
                return Fail("الشيك غير موجود.");

            if (_currentUser.BranchId > 0 && cheque.BranchId != _currentUser.BranchId)
                return Fail("غير مصرح لك بإلغاء شيك تابع لفرع آخر.");

            if (cheque.Status != ChequeStatus.Received && cheque.Status != ChequeStatus.InPortfolio)
                return Fail($"لا يمكن إلغاء الشيك في حالته الحالية ({GetStatusTextAr(cheque.Status)}).");

            if (cheque.CollectedAmountForeign > 0 || cheque.CurrentDepositId.HasValue)
                return Fail("لا يمكن إلغاء شيك تمت عليه عمليات إيداع أو تحصيل.");

            var (isPeriodAllowed, periodError) = await _fiscalPeriodService.ValidateDatePeriodAsync(DateTime.UtcNow.Date);
            if (!isPeriodAllowed)
                return Fail(periodError ?? "الفترة المالية مغلقة.");

            var oldStatus = cheque.Status;
            cheque.Status = ChequeStatus.Cancelled;
            cheque.CancelledAt = DateTime.UtcNow;
            cheque.CancelledByUserId = _currentUser.UserId;
            cheque.CancellationReason = reason.Trim();
            cheque.UpdatedAt = DateTime.UtcNow;
            cheque.UpdatedByUserId = _currentUser.UserId;

            var vl = await _context.VoucherLines.FirstOrDefaultAsync(l => l.Id == cheque.VoucherLineId);
            if (vl != null)
            {
                vl.ChequeStatus = ChequeStatus.Cancelled;
                vl.UpdatedAt = DateTime.UtcNow;
            }

            _context.ChequeHistories.Add(new ChequeHistory
            {
                ChequeId = cheque.Id,
                BranchId = cheque.BranchId,
                OperationDate = DateTime.UtcNow,
                OperationType = ChequeOperationType.Cancelled,
                OldStatus = oldStatus,
                NewStatus = ChequeStatus.Cancelled,
                AmountForeign = cheque.RemainingAmountForeign,
                AmountLocal = cheque.RemainingAmountLocal,
                ReferenceType = "Cancellation",
                ReferenceId = cheque.Id,
                ReferenceNumber = cheque.ChequeNumber,
                Notes = $"إلغاء الشيك: {reason.Trim()}",
                CreatedAt = DateTime.UtcNow,
                CreatedByUserId = _currentUser.UserId
            });

            await _context.SaveChangesAsync();
            await _audit.LogUpdateAsync(SC_Code, SC_Name, SC_Module, "Cheque", cheque.Id.ToString(),
                new { Status = oldStatus },
                new { Status = ChequeStatus.Cancelled, cheque.CancellationReason });

            return new ChequeOperationResultDto { Success = true, Message = "تم إلغاء الشيك بنجاح." };
        }

        public async Task<ChequeOperationResultDto> ReceiveIncomingChequesAsync(CreateIncomingChequeReceiptDto dto)
        {
            if (dto.CustomerId <= 0)
                return Fail("يرجى اختيار العميل.");

            if (dto.Cheques == null || dto.Cheques.Count == 0)
                return Fail("يرجى إضافة شيك واحد على الأقل.");

            var (isPeriodAllowed, periodError) = await _fiscalPeriodService.ValidateDatePeriodAsync(dto.ReceiptDate);
            if (!isPeriodAllowed)
                return Fail(periodError ?? "الفترة المالية مغلقة.");

            int currentBranchId = _currentUser.BranchId;
            if (currentBranchId <= 0)
                return Fail("يرجى تحديد الفرع النشط أولاً.");

            var activeFy = await _context.FiscalYears.AsNoTracking()
                .FirstOrDefaultAsync(f => f.IsActive && !f.IsClosed && dto.ReceiptDate >= f.StartDate && dto.ReceiptDate <= f.EndDate);
            if (activeFy == null)
                return Fail("لا توجد سنة مالية نشطة ومفتوحة تغطي تاريخ الاستلام.");

            var customer = await _context.Customers
                .Include(c => c.CustomerCategory)
                .AsNoTracking()
                .FirstOrDefaultAsync(c => c.Id == dto.CustomerId && c.IsActive);
            if (customer == null)
                return Fail("العميل المحدد غير موجود أو غير نشط.");

            if (customer.BranchId != currentBranchId)
                return Fail("غير مصرح لك باستلام شيكات لعميل تابع لفرع آخر.");

            int? customerAccountId = customer.FinancialAccountId ?? customer.CustomerCategory?.ControlAccountId;
            if (!customerAccountId.HasValue || customerAccountId.Value <= 0)
            {
                var defaultCustAcc = await _context.GLAccounts.IgnoreQueryFilters().AsNoTracking()
                    .FirstOrDefaultAsync(a => a.Code == "110201" && a.IsActive && !a.IsGroup);
                customerAccountId = defaultCustAcc?.Id;
            }
            if (!customerAccountId.HasValue || customerAccountId.Value <= 0)
                return Fail("لا يوجد حساب مالي مرتبط بالعميل أو بتصنيف العميل.");

            GLAccount? receivedAccount = null;
            if (dto.ReceivedAccountId.HasValue && dto.ReceivedAccountId.Value > 0)
            {
                receivedAccount = await _context.GLAccounts.AsNoTracking()
                    .FirstOrDefaultAsync(a => a.Id == dto.ReceivedAccountId.Value && a.IsActive && !a.IsGroup);
                if (receivedAccount == null)
                    return Fail("حساب استلام الشيكات المحدد غير موجود أو غير نشط.");
                if (receivedAccount.BranchId.HasValue && currentBranchId > 0 && receivedAccount.BranchId.Value != currentBranchId)
                    return Fail("حساب استلام الشيكات المحدد مخصص لفرع آخر.");
                bool isBlocked = await _context.AccountPermissions.AsNoTracking()
                    .AnyAsync(p => p.UserId == _currentUser.UserId && p.AccountId == receivedAccount.Id && !p.CanPost);
                if (isBlocked)
                    return Fail("غير مصرح لك بالترحيل على حساب استلام الشيكات المحدد.");
            }
            else
            {
                receivedAccount = await ResolveSystemChequeAccountAsync("Cheques.ReceivedAccountCode", "11010301");
            }

            if (receivedAccount == null)
                return Fail("حساب حافظة الشيكات المستلمة غير موجود في شجرة الحسابات.");

            int currencyId = dto.CurrencyId ?? customer.CurrencyId ?? 0;
            Currency? currency = null;
            if (currencyId > 0)
                currency = await _context.Currencies.AsNoTracking().FirstOrDefaultAsync(c => c.Id == currencyId && c.IsActive);
            if (currency == null)
                currency = await _context.Currencies.AsNoTracking().FirstOrDefaultAsync(c => c.IsBaseCurrency && c.IsActive);
            if (currency == null)
                return Fail("يرجى تحديد عملة صالحة.");

            if (customer.CurrencyId.HasValue && customer.CurrencyId.Value != currency.Id)
                return Fail("عملة الحركة لا تطابق عملة العميل المعتمدة.");

            decimal exchangeRate;
            if (currency.IsBaseCurrency)
            {
                exchangeRate = 1.000000m;
            }
            else if (_currencyRateService != null && !(_currentUser.HasPermission("MasterData.CurrencyRates.Override") && dto.ExchangeRate.HasValue && dto.ExchangeRate.Value > 0))
            {
                var rateRes = await _currencyRateService.ResolveExchangeRateAsync(currency.Id, dto.ReceiptDate);
                if (!rateRes.Success || rateRes.Rate <= 0)
                    return Fail(rateRes.Message ?? "تعذر تحديد سعر صرف العملة الأجنبية في تاريخ السند.");
                exchangeRate = rateRes.Rate;
            }
            else
            {
                exchangeRate = dto.ExchangeRate ?? 1.000000m;
            }
            if (exchangeRate <= 0)
                return Fail("سعر الصرف يجب أن يكون أكبر من صفر.");

            var seenBatchKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < dto.Cheques.Count; i++)
            {
                var line = dto.Cheques[i];
                int rowNum = i + 1;
                if (string.IsNullOrWhiteSpace(line.ChequeNumber))
                    return Fail($"الشيك رقم {rowNum}: يرجى إدخال رقم الشيك.");
                if (line.AmountForeign <= 0)
                    return Fail($"الشيك رقم {rowNum}: مبلغ الشيك يجب أن يكون أكبر من الصفر.");
                if (line.DueDate == default)
                    return Fail($"الشيك رقم {rowNum}: يرجى تحديد تاريخ الاستحقاق.");
                if (!line.BankId.HasValue && string.IsNullOrWhiteSpace(line.BankName))
                    return Fail($"الشيك رقم {rowNum}: يرجى تحديد البنك المسحوب عليه.");

                string chqNum = line.ChequeNumber.Trim();
                string bankKey = line.BankId.HasValue ? $"B:{line.BankId.Value}" : $"N:{line.BankName!.Trim().ToLowerInvariant()}";
                string batchKey = $"{chqNum.ToLowerInvariant()}|{bankKey}";
                if (!seenBatchKeys.Add(batchKey))
                    return Fail($"رقم الشيك ({chqNum}) مكرر في نفس الحركة لنفس البنك.");
            }

            var strategy = _context.Database.CreateExecutionStrategy();
            return await strategy.ExecuteAsync(async () =>
            {
                using var transaction = await _context.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
                try
                {
                    var bankIds = dto.Cheques.Where(c => c.BankId.HasValue).Select(c => c.BankId!.Value).Distinct().ToList();
                    var banksMap = bankIds.Any()
                        ? await _context.Banks.AsNoTracking().Where(b => bankIds.Contains(b.Id)).ToDictionaryAsync(b => b.Id)
                        : new Dictionary<int, Bank>();

                    foreach (var line in dto.Cheques)
                    {
                        string chqNum = line.ChequeNumber.Trim();
                        string? resolvedBankName = line.BankId.HasValue && banksMap.TryGetValue(line.BankId.Value, out var bk)
                            ? bk.NameAr
                            : line.BankName?.Trim();

                        bool duplicateExists = await _context.Cheques.AsNoTracking()
                            .AnyAsync(c => c.BranchId == currentBranchId
                                && c.Status != ChequeStatus.Cancelled
                                && c.ChequeNumber == chqNum
                                && ((line.BankId.HasValue && c.BankId == line.BankId.Value)
                                    || (!line.BankId.HasValue && c.BankName == resolvedBankName)));

                        if (duplicateExists)
                            return Fail($"الشيك رقم ({chqNum}) مسجل مسبقاً لنفس البنك في هذا الفرع.");
                    }

                    string receiptNumber = await _codeSequence.GetNextCodeAsync("IncomingChequeReceipt", currentBranchId);

                    decimal totalForeign = dto.Cheques.Sum(c => Math.Round(c.AmountForeign, 4));
                    decimal totalLocal = Math.Round(totalForeign * exchangeRate, 4);

                    var receipt = new IncomingChequeReceipt
                    {
                        BranchId = currentBranchId,
                        FiscalYearId = activeFy.Id,
                        ReceiptNumber = receiptNumber,
                        ReceiptDate = dto.ReceiptDate.Date,
                        CustomerId = customer.Id,
                        CustomerAccountId = customerAccountId.Value,
                        ReceivedAccountId = receivedAccount.Id,
                        CurrencyId = currency.Id,
                        ExchangeRate = exchangeRate,
                        TotalAmountForeign = totalForeign,
                        TotalAmountLocal = totalLocal,
                        Notes = dto.Notes?.Trim(),
                        AttachmentPath = dto.AttachmentPath?.Trim(),
                        CreatedAt = DateTime.UtcNow,
                        CreatedByUserId = _currentUser.UserId
                    };

                    _context.IncomingChequeReceipts.Add(receipt);
                    await _context.SaveChangesAsync();

                    var createdCheques = new List<Cheque>();
                    foreach (var line in dto.Cheques)
                    {
                        string? resolvedBankName = line.BankId.HasValue && banksMap.TryGetValue(line.BankId.Value, out var bk)
                            ? bk.NameAr
                            : line.BankName?.Trim();

                        decimal amtForeign = Math.Round(line.AmountForeign, 4);
                        decimal amtLocal = Math.Round(amtForeign * exchangeRate, 4);

                        var cheque = new Cheque
                        {
                            BranchId = currentBranchId,
                            FiscalYearId = activeFy.Id,
                            VoucherHeaderId = null,
                            VoucherLineId = null,
                            IncomingChequeReceiptId = receipt.Id,
                            CustomerId = customer.Id,
                            CustomerAccountId = customerAccountId.Value,
                            ReceivedAccountId = receivedAccount.Id,
                            ChequeNumber = line.ChequeNumber.Trim(),
                            ChequeDate = line.ChequeDate?.Date ?? dto.ReceiptDate.Date,
                            DueDate = line.DueDate.Date,
                            BankId = line.BankId,
                            BankName = resolvedBankName,
                            BankBranchName = line.BankBranchName?.Trim(),
                            DrawerName = string.IsNullOrWhiteSpace(line.DrawerName) ? customer.LocalizedName : line.DrawerName.Trim(),
                            CurrencyId = currency.Id,
                            ExchangeRate = exchangeRate,
                            OriginalAmountForeign = amtForeign,
                            OriginalAmountLocal = amtLocal,
                            CollectedAmountForeign = 0m,
                            CollectedAmountLocal = 0m,
                            ReturnedAmountForeign = 0m,
                            ReturnedAmountLocal = 0m,
                            RemainingAmountForeign = amtForeign,
                            RemainingAmountLocal = amtLocal,
                            Status = ChequeStatus.Received,
                            Notes = line.Notes?.Trim() ?? dto.Notes?.Trim(),
                            AttachmentPath = line.AttachmentPath?.Trim() ?? dto.AttachmentPath?.Trim(),
                            CreatedAt = DateTime.UtcNow,
                            CreatedByUserId = _currentUser.UserId
                        };

                        cheque.Histories.Add(new ChequeHistory
                        {
                            BranchId = currentBranchId,
                            OperationDate = dto.ReceiptDate.Date,
                            OperationType = ChequeOperationType.Received,
                            OldStatus = ChequeStatus.None,
                            NewStatus = ChequeStatus.Received,
                            AmountForeign = amtForeign,
                            AmountLocal = amtLocal,
                            ReferenceType = "IncomingChequeReceipt",
                            ReferenceId = receipt.Id,
                            ReferenceNumber = receiptNumber,
                            AccountId = receivedAccount.Id,
                            Notes = $"استلام شيك وارد رقم {cheque.ChequeNumber} بموجب حركة {receiptNumber}",
                            CreatedAt = DateTime.UtcNow,
                            CreatedByUserId = _currentUser.UserId
                        });

                        _context.Cheques.Add(cheque);
                        createdCheques.Add(cheque);
                    }

                    await _context.SaveChangesAsync();

                    bool recUsesBase = false;
                    if (receivedAccount.CurrencyId.HasValue && receivedAccount.CurrencyId.Value != currency.Id)
                    {
                        var rCurr = await _context.Currencies.AsNoTracking().FirstOrDefaultAsync(c => c.Id == receivedAccount.CurrencyId.Value);
                        recUsesBase = rCurr != null && rCurr.IsBaseCurrency;
                    }
                    int debitCurrencyId = recUsesBase ? receivedAccount.CurrencyId!.Value : currency.Id;
                    decimal debitRate = recUsesBase ? 1.000000m : exchangeRate;
                    decimal debitForeign = recUsesBase ? totalLocal : totalForeign;

                    var jvLines = new List<JournalEntryLine>
                    {
                        new JournalEntryLine
                        {
                            LineNumber = 1,
                            AccountId = receivedAccount.Id,
                            SubLedgerType = SubLedgerType.None,
                            CurrencyId = debitCurrencyId,
                            ExchangeRate = debitRate,
                            DebitForeign = debitForeign,
                            DebitLocal = totalLocal,
                            CreditForeign = 0,
                            CreditLocal = 0,
                            Description = $"استلام ({createdCheques.Count}) شيك وارد بموجب حركة {receiptNumber}",
                            CreatedAt = DateTime.UtcNow
                        },
                        new JournalEntryLine
                        {
                            LineNumber = 2,
                            AccountId = customerAccountId.Value,
                            SubLedgerType = SubLedgerType.Customer,
                            SubLedgerId = customer.Id,
                            CurrencyId = currency.Id,
                            ExchangeRate = exchangeRate,
                            DebitForeign = 0,
                            DebitLocal = 0,
                            CreditForeign = totalForeign,
                            CreditLocal = totalLocal,
                            Description = $"سداد عميل ({customer.Code} - {customer.LocalizedName}) بشيكات واردة حركة {receiptNumber}",
                            CreatedAt = DateTime.UtcNow
                        }
                    };

                    var jvHeader = new JournalEntryHeader
                    {
                        BranchId = currentBranchId,
                        FiscalYearId = activeFy.Id,
                        EntryDate = dto.ReceiptDate.Date,
                        EntryNumber = $"JV-{receiptNumber}",
                        Description = $"حركة استلام شيكات واردة رقم {receiptNumber} - {customer.LocalizedName}",
                        ReferenceNumber = receiptNumber,
                        Notes = dto.Notes?.Trim(),
                        Status = JournalEntryStatus.Posted,
                        SourceDocumentType = SourceDocumentType.IncomingChequeReceipt,
                        SourceDocumentId = receipt.Id,
                        TotalDebitLocal = totalLocal,
                        TotalCreditLocal = totalLocal,
                        PostedAt = DateTime.UtcNow,
                        PostedByUserId = _currentUser.UserId,
                        CreatedAt = DateTime.UtcNow,
                        Lines = jvLines
                    };

                    await _validationService.ValidateAsync(jvHeader, _currentUser.UserId, isManualAction: false);
                    _context.JournalEntryHeaders.Add(jvHeader);
                    await _context.SaveChangesAsync();

                    receipt.JournalEntryHeaderId = jvHeader.Id;
                    foreach (var chq in createdCheques)
                    {
                        foreach (var hist in chq.Histories)
                        {
                            hist.JournalEntryHeaderId = jvHeader.Id;
                        }
                    }

                    await _context.SaveChangesAsync();
                    await _audit.LogCreateAsync(SC_Code, "IncomingChequeReceipts", SC_Module, "IncomingChequeReceipt", receipt.Id.ToString(), new
                    {
                        receipt.Id,
                        receipt.ReceiptNumber,
                        receipt.ReceiptDate,
                        receipt.CustomerId,
                        ChequeCount = createdCheques.Count,
                        receipt.TotalAmountLocal,
                        JournalEntryHeaderId = jvHeader.Id
                    });

                    await transaction.CommitAsync();
                    return new ChequeOperationResultDto
                    {
                        Success = true,
                        Message = $"تم استلام ({createdCheques.Count}) شيك بنجاح برقم حركة ({receiptNumber}).",
                        OperationId = receipt.Id,
                        OperationNumber = receiptNumber,
                        JournalEntryHeaderId = jvHeader.Id
                    };
                }
                catch (Exception ex)
                {
                    await transaction.RollbackAsync();
                    return Fail($"حدث خطأ أثناء حفظ حركة استلام الشيكات: {ex.Message}");
                }
            });
        }

        public async Task<IncomingChequeReceiptDetailsDto?> GetIncomingReceiptDetailsAsync(int receiptId)
        {
            var receipt = await _context.IncomingChequeReceipts
                .Include(r => r.Branch)
                .Include(r => r.Customer)
                .Include(r => r.CustomerAccount)
                .Include(r => r.ReceivedAccount)
                .Include(r => r.Currency)
                .Include(r => r.JournalEntryHeader)
                .Include(r => r.Cheques)
                    .ThenInclude(c => c.Bank)
                .AsNoTracking()
                .FirstOrDefaultAsync(r => r.Id == receiptId);

            if (receipt == null) return null;
            if (_currentUser.BranchId > 0 && receipt.BranchId != _currentUser.BranchId) return null;

            return new IncomingChequeReceiptDetailsDto
            {
                Id = receipt.Id,
                ReceiptNumber = receipt.ReceiptNumber,
                ReceiptDate = receipt.ReceiptDate,
                BranchId = receipt.BranchId,
                BranchName = receipt.Branch?.LocalizedName ?? "",
                CustomerId = receipt.CustomerId,
                CustomerCode = receipt.Customer?.Code ?? "",
                CustomerName = receipt.Customer?.LocalizedName ?? "",
                CustomerAccountName = receipt.CustomerAccount != null ? $"{receipt.CustomerAccount.Code} - {receipt.CustomerAccount.LocalizedName}" : "",
                ReceivedAccountName = receipt.ReceivedAccount != null ? $"{receipt.ReceivedAccount.Code} - {receipt.ReceivedAccount.LocalizedName}" : "",
                CurrencyCode = receipt.Currency?.Code ?? "EGP",
                ExchangeRate = receipt.ExchangeRate,
                TotalAmountForeign = receipt.TotalAmountForeign,
                TotalAmountLocal = receipt.TotalAmountLocal,
                Notes = receipt.Notes,
                AttachmentPath = receipt.AttachmentPath,
                JournalEntryHeaderId = receipt.JournalEntryHeaderId,
                JournalEntryNumber = receipt.JournalEntryHeader?.EntryNumber,
                CreatedAt = receipt.CreatedAt,
                CreatedByUserId = receipt.CreatedByUserId,
                Cheques = receipt.Cheques.OrderBy(c => c.Id).Select(c => new ChequeListItemDto
                {
                    Id = c.Id,
                    ChequeNumber = c.ChequeNumber,
                    CustomerId = c.CustomerId,
                    CustomerCode = receipt.Customer?.Code,
                    CustomerName = receipt.Customer?.LocalizedName,
                    BankName = c.Bank?.LocalizedName ?? c.BankName,
                    BankBranchName = c.BankBranchName,
                    DrawerName = c.DrawerName,
                    ChequeDate = c.ChequeDate,
                    DueDate = c.DueDate,
                    CurrencyCode = receipt.Currency?.Code ?? "EGP",
                    ExchangeRate = c.ExchangeRate,
                    OriginalAmountForeign = c.OriginalAmountForeign,
                    OriginalAmountLocal = c.OriginalAmountLocal,
                    CollectedAmountForeign = c.CollectedAmountForeign,
                    ReturnedAmountForeign = c.ReturnedAmountForeign,
                    RemainingAmountForeign = c.RemainingAmountForeign,
                    Status = c.Status,
                    StatusText = GetStatusTextAr(c.Status),
                    BranchId = c.BranchId,
                    BranchName = receipt.Branch?.LocalizedName ?? "",
                    IncomingChequeReceiptId = receipt.Id,
                    ReceiptNumber = receipt.ReceiptNumber
                }).ToList()
            };
        }

        public async Task<ChequeOperationResultDto> EditChequeAsync(EditChequeDto dto)
        {
            if (dto == null || dto.ChequeId <= 0)
                return Fail("بيانات الشيك غير صالحة.");
            if (string.IsNullOrWhiteSpace(dto.ChequeNumber))
                return Fail("يرجى إدخال رقم الشيك.");
            if (dto.DueDate == default)
                return Fail("يرجى تحديد تاريخ الاستحقاق.");
            if ((!dto.BankId.HasValue || dto.BankId.Value <= 0) && string.IsNullOrWhiteSpace(dto.BankName))
                return Fail("يرجى تحديد البنك المسحوب عليه.");

            var strategy = _context.Database.CreateExecutionStrategy();
            return await strategy.ExecuteAsync(async () =>
            {
                using var transaction = await _context.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
                try
                {
                    var cheque = await LockChequeAsync(dto.ChequeId);
                    if (cheque == null)
                        return Fail("الشيك غير موجود.");

                    if (_currentUser.BranchId > 0 && cheque.BranchId != _currentUser.BranchId)
                        return Fail("غير مصرح لك بتعديل شيك تابع لفرع آخر.");

                    if (cheque.Status != ChequeStatus.Received && cheque.Status != ChequeStatus.InPortfolio)
                        return Fail($"لا يمكن تعديل الشيك في حالته الحالية ({GetStatusTextAr(cheque.Status)}).");

                    if (cheque.CollectedAmountForeign > 0 || cheque.ReturnedAmountForeign > 0 || cheque.CurrentDepositId.HasValue)
                        return Fail("لا يمكن تعديل شيك تمت عليه عمليات إيداع أو تحصيل أو ارتجاع.");

                    bool hasOps = await _context.ChequeDepositLines.AnyAsync(d => d.ChequeId == cheque.Id)
                        || await _context.ChequeCollections.AnyAsync(c => c.ChequeId == cheque.Id)
                        || await _context.ChequeReturns.AnyAsync(r => r.ChequeId == cheque.Id);
                    if (hasOps)
                        return Fail("لا يمكن تعديل شيك مسجل عليه عمليات إيداع أو تحصيل أو ارتجاع.");

                    var fy = await _context.FiscalYears.AsNoTracking().FirstOrDefaultAsync(f => f.Id == cheque.FiscalYearId);
                    if (fy == null || fy.IsClosed)
                        return Fail("لا يمكن تعديل شيك في سنة مالية مغلقة.");

                    string chqNum = dto.ChequeNumber.Trim();
                    int? newBankId = dto.BankId.HasValue && dto.BankId.Value > 0 ? dto.BankId.Value : null;
                    string? resolvedBankName = dto.BankName?.Trim();
                    if (newBankId.HasValue)
                    {
                        var bank = await _context.Banks.AsNoTracking().FirstOrDefaultAsync(b => b.Id == newBankId.Value);
                        if (bank == null)
                            return Fail("البنك المحدد غير موجود.");
                        resolvedBankName = bank.NameAr;
                    }

                    bool duplicateExists = await _context.Cheques.AsNoTracking()
                        .AnyAsync(c => c.Id != cheque.Id
                            && c.BranchId == cheque.BranchId
                            && c.Status != ChequeStatus.Cancelled
                            && c.ChequeNumber == chqNum
                            && ((newBankId.HasValue && c.BankId == newBankId.Value)
                                || (!newBankId.HasValue && c.BankName == resolvedBankName)));
                    if (duplicateExists)
                        return Fail($"الشيك رقم ({chqNum}) مسجل مسبقاً لنفس البنك في هذا الفرع.");

                    var oldValues = new
                    {
                        cheque.ChequeNumber,
                        cheque.ChequeDate,
                        cheque.DueDate,
                        cheque.BankId,
                        cheque.BankName,
                        cheque.BankBranchName,
                        cheque.DrawerName,
                        cheque.ReceivedAccountId,
                        cheque.OriginalAmountForeign,
                        cheque.Notes
                    };

                    bool changeAmount = dto.OriginalAmountForeign.HasValue
                        && Math.Round(dto.OriginalAmountForeign.Value, 4) != cheque.OriginalAmountForeign;
                    bool changeReceivedAccount = dto.ReceivedAccountId.HasValue
                        && dto.ReceivedAccountId.Value > 0
                        && dto.ReceivedAccountId.Value != cheque.ReceivedAccountId;

                    if (dto.OriginalAmountForeign.HasValue && Math.Round(dto.OriginalAmountForeign.Value, 4) <= 0)
                        return Fail("قيمة الشيك يجب أن تكون أكبر من الصفر.");

                    if (changeAmount && cheque.VoucherHeaderId.HasValue)
                        return Fail("لتعديل قيمة الشيك المرتبط بسند قبض يرجى تعديل سند القبض الأصلي.");
                    if (changeReceivedAccount && !cheque.IncomingChequeReceiptId.HasValue)
                        return Fail("لا يمكن تعديل حساب الاستلام لهذا الشيك.");

                    IncomingChequeReceipt? receipt = null;
                    if ((changeAmount || changeReceivedAccount) && cheque.IncomingChequeReceiptId.HasValue)
                    {
                        receipt = await _context.IncomingChequeReceipts
                            .FirstOrDefaultAsync(r => r.Id == cheque.IncomingChequeReceiptId.Value);
                        if (receipt == null)
                            return Fail("حركة استلام الشيكات المرتبطة غير موجودة.");

                        var (isPeriodAllowed, periodError) = await _fiscalPeriodService.ValidateDatePeriodAsync(receipt.ReceiptDate);
                        if (!isPeriodAllowed)
                            return Fail(periodError ?? "الفترة المالية لحركة الاستلام مغلقة.");
                    }

                    GLAccount? newReceivedAccount = null;
                    if (changeReceivedAccount && receipt != null)
                    {
                        newReceivedAccount = await _context.GLAccounts.AsNoTracking()
                            .FirstOrDefaultAsync(a => a.Id == dto.ReceivedAccountId!.Value && a.IsActive && !a.IsGroup);
                        if (newReceivedAccount == null)
                            return Fail("حساب استلام الشيكات المحدد غير موجود أو غير نشط.");
                        if (newReceivedAccount.BranchId.HasValue && cheque.BranchId > 0 && newReceivedAccount.BranchId.Value != cheque.BranchId)
                            return Fail("حساب استلام الشيكات المحدد مخصص لفرع آخر.");
                        bool isBlocked = await _context.AccountPermissions.AsNoTracking()
                            .AnyAsync(p => p.UserId == _currentUser.UserId && p.AccountId == newReceivedAccount.Id && !p.CanPost);
                        if (isBlocked)
                            return Fail("غير مصرح لك بالترحيل على حساب استلام الشيكات المحدد.");

                        bool anySiblingOperated = await _context.Cheques.AsNoTracking()
                            .AnyAsync(c => c.IncomingChequeReceiptId == receipt.Id
                                && c.Id != cheque.Id
                                && c.Status != ChequeStatus.Cancelled
                                && (c.Status != ChequeStatus.Received && c.Status != ChequeStatus.InPortfolio
                                    || c.CollectedAmountForeign > 0
                                    || c.ReturnedAmountForeign > 0
                                    || c.CurrentDepositId.HasValue));
                        if (anySiblingOperated)
                            return Fail("لا يمكن تغيير حساب أوراق القبض لأن حركة الاستلام تحتوي على شيكات تم إيداعها أو تحصيلها بالفعل.");

                        receipt.ReceivedAccountId = newReceivedAccount.Id;
                        receipt.UpdatedAt = DateTime.UtcNow;
                        receipt.UpdatedByUserId = _currentUser.UserId;

                        var siblings = await _context.Cheques
                            .Where(c => c.IncomingChequeReceiptId == receipt.Id && c.Id != cheque.Id && c.Status != ChequeStatus.Cancelled)
                            .ToListAsync();
                        foreach (var sib in siblings)
                        {
                            sib.ReceivedAccountId = newReceivedAccount.Id;
                            sib.UpdatedAt = DateTime.UtcNow;
                            sib.UpdatedByUserId = _currentUser.UserId;
                        }
                        cheque.ReceivedAccountId = newReceivedAccount.Id;
                    }

                    if (changeAmount && receipt != null)
                    {
                        decimal newAmountForeign = Math.Round(dto.OriginalAmountForeign!.Value, 4);
                        decimal newAmountLocal = Math.Round(newAmountForeign * cheque.ExchangeRate, 4);
                        cheque.OriginalAmountForeign = newAmountForeign;
                        cheque.OriginalAmountLocal = newAmountLocal;
                        cheque.RemainingAmountForeign = newAmountForeign;
                        cheque.RemainingAmountLocal = newAmountLocal;

                        var otherChequesSumForeign = await _context.Cheques
                            .Where(c => c.IncomingChequeReceiptId == receipt.Id && c.Id != cheque.Id && c.Status != ChequeStatus.Cancelled)
                            .SumAsync(c => c.OriginalAmountForeign);
                        var otherChequesSumLocal = await _context.Cheques
                            .Where(c => c.IncomingChequeReceiptId == receipt.Id && c.Id != cheque.Id && c.Status != ChequeStatus.Cancelled)
                            .SumAsync(c => c.OriginalAmountLocal);

                        receipt.TotalAmountForeign = Math.Round(otherChequesSumForeign + newAmountForeign, 4);
                        receipt.TotalAmountLocal = Math.Round(otherChequesSumLocal + newAmountLocal, 4);
                        receipt.UpdatedAt = DateTime.UtcNow;
                        receipt.UpdatedByUserId = _currentUser.UserId;
                    }

                    if ((changeAmount || changeReceivedAccount) && receipt != null && receipt.JournalEntryHeaderId.HasValue)
                    {
                        var jv = await _context.JournalEntryHeaders
                            .Include(j => j.Lines)
                            .FirstOrDefaultAsync(j => j.Id == receipt.JournalEntryHeaderId.Value);
                        if (jv != null)
                        {
                            jv.TotalDebitLocal = receipt.TotalAmountLocal;
                            jv.TotalCreditLocal = receipt.TotalAmountLocal;

                            int effectiveRecAccountId = newReceivedAccount?.Id ?? receipt.ReceivedAccountId;
                            bool recUsesBase = false;
                            int? recCurrencyId = null;
                            if (newReceivedAccount != null)
                            {
                                recCurrencyId = newReceivedAccount.CurrencyId;
                            }
                            else
                            {
                                var recAcc = await _context.GLAccounts.AsNoTracking().FirstOrDefaultAsync(a => a.Id == effectiveRecAccountId);
                                recCurrencyId = recAcc?.CurrencyId;
                            }
                            if (recCurrencyId.HasValue && recCurrencyId.Value != receipt.CurrencyId)
                            {
                                var rCurr = await _context.Currencies.AsNoTracking().FirstOrDefaultAsync(c => c.Id == recCurrencyId.Value);
                                recUsesBase = rCurr != null && rCurr.IsBaseCurrency;
                            }

                            foreach (var line in jv.Lines)
                            {
                                if (line.DebitLocal > 0)
                                {
                                    line.AccountId = effectiveRecAccountId;
                                    line.CurrencyId = recUsesBase ? recCurrencyId!.Value : receipt.CurrencyId;
                                    line.ExchangeRate = recUsesBase ? 1.000000m : receipt.ExchangeRate;
                                    line.DebitForeign = recUsesBase ? receipt.TotalAmountLocal : receipt.TotalAmountForeign;
                                    line.DebitLocal = receipt.TotalAmountLocal;
                                }
                                else if (line.CreditLocal > 0)
                                {
                                    line.CreditForeign = receipt.TotalAmountForeign;
                                    line.CreditLocal = receipt.TotalAmountLocal;
                                }
                            }
                            await _validationService.ValidateAsync(jv, _currentUser.UserId, isManualAction: false);
                        }
                    }

                    cheque.ChequeNumber = chqNum;
                    cheque.ChequeDate = dto.ChequeDate?.Date;
                    cheque.DueDate = dto.DueDate.Date;
                    cheque.BankId = newBankId;
                    cheque.BankName = resolvedBankName;
                    cheque.BankBranchName = dto.BankBranchName?.Trim();
                    cheque.DrawerName = dto.DrawerName?.Trim();
                    cheque.Notes = dto.Notes?.Trim();
                    cheque.UpdatedAt = DateTime.UtcNow;
                    cheque.UpdatedByUserId = _currentUser.UserId;

                    if (cheque.VoucherLineId.HasValue)
                    {
                        var vl = await _context.VoucherLines.FirstOrDefaultAsync(l => l.Id == cheque.VoucherLineId.Value);
                        if (vl != null)
                        {
                            vl.ChequeNumber = cheque.ChequeNumber;
                            vl.ChequeDate = cheque.ChequeDate;
                            vl.DueDate = cheque.DueDate;
                            vl.BankId = cheque.BankId;
                            vl.BankName = cheque.BankName;
                            vl.UpdatedAt = DateTime.UtcNow;
                        }
                    }

                    _context.ChequeHistories.Add(new ChequeHistory
                    {
                        ChequeId = cheque.Id,
                        BranchId = cheque.BranchId,
                        OperationDate = DateTime.UtcNow,
                        OperationType = ChequeOperationType.Received,
                        OldStatus = cheque.Status,
                        NewStatus = cheque.Status,
                        AmountForeign = cheque.OriginalAmountForeign,
                        AmountLocal = cheque.OriginalAmountLocal,
                        ReferenceType = "ChequeEdit",
                        ReferenceId = cheque.Id,
                        ReferenceNumber = cheque.ChequeNumber,
                        Notes = $"تعديل بيانات الشيك الوارد (رقم الشيك: {oldValues.ChequeNumber} -> {cheque.ChequeNumber}، الاستحقاق: {oldValues.DueDate:yyyy-MM-dd} -> {cheque.DueDate:yyyy-MM-dd}، القيمة: {oldValues.OriginalAmountForeign:N2} -> {cheque.OriginalAmountForeign:N2})",
                        CreatedAt = DateTime.UtcNow,
                        CreatedByUserId = _currentUser.UserId
                    });

                    await _context.SaveChangesAsync();

                    await _audit.LogUpdateAsync(SC_Code, SC_Name, SC_Module, "Cheque", cheque.Id.ToString(), oldValues, new
                    {
                        cheque.ChequeNumber,
                        cheque.ChequeDate,
                        cheque.DueDate,
                        cheque.BankId,
                        cheque.BankName,
                        cheque.BankBranchName,
                        cheque.DrawerName,
                        cheque.ReceivedAccountId,
                        cheque.OriginalAmountForeign,
                        cheque.Notes
                    });

                    await transaction.CommitAsync();
                    return new ChequeOperationResultDto
                    {
                        Success = true,
                        Message = $"تم تعديل بيانات الشيك رقم ({cheque.ChequeNumber}) بنجاح.",
                        OperationId = cheque.Id,
                        OperationNumber = cheque.ChequeNumber
                    };
                }
                catch (Exception ex)
                {
                    await transaction.RollbackAsync();
                    return Fail($"حدث خطأ أثناء تعديل الشيك: {ex.Message}");
                }
            });
        }

        private async Task<Cheque?> LockChequeAsync(int chequeId)
        {
            if (_context.Database.IsSqlServer())
            {
                return await _context.Cheques
                    .FromSqlRaw("SELECT * FROM Cheques WITH (UPDLOCK, ROWLOCK) WHERE Id = {0}", chequeId)
                    .FirstOrDefaultAsync();
            }
            return await _context.Cheques.FirstOrDefaultAsync(c => c.Id == chequeId);
        }

        private async Task<GLAccount?> ResolveSystemChequeAccountAsync(string settingKey, string defaultCode)
        {
            var setting = await _context.SystemSettings.AsNoTracking().FirstOrDefaultAsync(s => s.SettingKey == settingKey);
            string code = !string.IsNullOrWhiteSpace(setting?.SettingValue) ? setting.SettingValue : defaultCode;
            var acc = await _context.GLAccounts.IgnoreQueryFilters().AsNoTracking()
                .FirstOrDefaultAsync(a => a.Code == code && a.IsActive && !a.IsGroup);
            if (acc != null) return acc;

            // Fallback for COAs where 1205 is Notes Receivable
            return await _context.GLAccounts.IgnoreQueryFilters().AsNoTracking()
                .Where(a => a.IsActive && !a.IsGroup && (a.Code == "12050301" || a.Code == "12050101001"))
                .OrderByDescending(a => a.Code == "12050301")
                .FirstOrDefaultAsync();
        }

        private async Task<GLAccount?> ResolveFxDifferenceAccountAsync(bool isGain)
        {
            if (isGain)
            {
                var gainAcc = await _context.GLAccounts
                    .IgnoreQueryFilters()
                    .AsNoTracking()
                    .Where(a => a.IsActive && !a.IsGroup &&
                                (a.AccountCategory == AccountCategory.Revenues || a.AccountNature == AccountNature.Credit) &&
                                (a.Code.Contains("420") || a.NameAr.Contains("أرباح فروق") || a.NameAr.Contains("فروق عملة") || a.NameEn.Contains("Exchange Gain")))
                    .FirstOrDefaultAsync();
                if (gainAcc != null) return gainAcc;

                return await _context.GLAccounts
                    .IgnoreQueryFilters()
                    .AsNoTracking()
                    .Where(a => a.IsActive && !a.IsGroup && a.AccountCategory == AccountCategory.Revenues)
                    .OrderBy(a => a.Code)
                    .FirstOrDefaultAsync();
            }

            var lossAcc = await _context.GLAccounts
                .IgnoreQueryFilters()
                .AsNoTracking()
                .Where(a => a.IsActive && !a.IsGroup &&
                            (a.AccountCategory == AccountCategory.Expenses || a.AccountNature == AccountNature.Debit) &&
                            (a.Code.Contains("520") || a.NameAr.Contains("خسائر فروق") || a.NameAr.Contains("فروق عملة") || a.NameEn.Contains("Exchange Loss")))
                .FirstOrDefaultAsync();
            if (lossAcc != null) return lossAcc;

            return await _context.GLAccounts
                .IgnoreQueryFilters()
                .AsNoTracking()
                .Where(a => a.IsActive && !a.IsGroup && a.AccountCategory == AccountCategory.Expenses)
                .OrderBy(a => a.Code)
                .FirstOrDefaultAsync();
        }

        private static ChequeOperationResultDto Fail(string message) =>
            new() { Success = false, Message = message };

        public async Task<ChequeOperationResultDto> CancelIncomingReceiptAsync(int receiptId, string reason)
        {
            if (receiptId <= 0)
                return Fail("معرّف حركة الاستلام غير صالح.");
            if (string.IsNullOrWhiteSpace(reason))
                return Fail("يرجى إدخال سبب إلغاء حركة الاستلام.");

            var strategy = _context.Database.CreateExecutionStrategy();
            return await strategy.ExecuteAsync(async () =>
            {
                using var transaction = await _context.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
                try
                {
                    var receipt = await _context.IncomingChequeReceipts
                        .Include(r => r.Cheques)
                        .FirstOrDefaultAsync(r => r.Id == receiptId);

                    if (receipt == null)
                        return Fail("حركة استلام الشيكات غير موجودة.");

                    if (_currentUser.BranchId > 0 && receipt.BranchId != _currentUser.BranchId)
                        return Fail("غير مصرح لك بإلغاء حركة استلام تابعة لفرع آخر.");

                    var fy = await _context.FiscalYears.AsNoTracking().FirstOrDefaultAsync(f => f.Id == receipt.FiscalYearId);
                    if (fy == null || fy.IsClosed)
                        return Fail("لا يمكن إلغاء حركة استلام في سنة مالية مغلقة.");

                    var (isReceiptPeriodAllowed, receiptPeriodErr) = await _fiscalPeriodService.ValidateDatePeriodAsync(receipt.ReceiptDate);
                    if (!isReceiptPeriodAllowed)
                        return Fail(receiptPeriodErr ?? "الفترة المالية لتاريخ الاستلام مغلقة.");

                    var activeCheques = receipt.Cheques.Where(c => c.Status != ChequeStatus.Cancelled).ToList();
                    if (!activeCheques.Any())
                        return Fail("حركة استلام الشيكات ملغاة بالفعل.");

                    foreach (var chq in activeCheques)
                    {
                        if (chq.Status != ChequeStatus.Received && chq.Status != ChequeStatus.InPortfolio)
                            return Fail($"لا يمكن إلغاء الحركة لأن الشيك رقم ({chq.ChequeNumber}) في حالة ({GetStatusTextAr(chq.Status)}).");
                        if (chq.CollectedAmountForeign > 0 || chq.ReturnedAmountForeign > 0 || chq.CurrentDepositId.HasValue)
                            return Fail($"لا يمكن إلغاء الحركة لأن الشيك رقم ({chq.ChequeNumber}) تمت عليه عمليات إيداع أو تحصيل أو ارتجاع.");
                    }

                    var chequeIds = activeCheques.Select(c => c.Id).ToList();
                    bool hasAnyChildOps = await _context.ChequeDepositLines.AnyAsync(d => chequeIds.Contains(d.ChequeId))
                        || await _context.ChequeCollections.AnyAsync(c => chequeIds.Contains(c.ChequeId))
                        || await _context.ChequeReturns.AnyAsync(r => chequeIds.Contains(r.ChequeId));
                    if (hasAnyChildOps)
                        return Fail("لا يمكن إلغاء حركة الاستلام لوجود عمليات إيداع أو تحصيل أو ارتجاع مسجلة على أحد شيكاتها.");

                    string trimmedReason = reason.Trim();
                    foreach (var chq in activeCheques)
                    {
                        var locked = await LockChequeAsync(chq.Id);
                        if (locked == null)
                            return Fail($"تعذر قفل الشيك رقم ({chq.ChequeNumber}).");

                        var oldStatus = locked.Status;
                        locked.Status = ChequeStatus.Cancelled;
                        locked.RemainingAmountForeign = 0m;
                        locked.RemainingAmountLocal = 0m;
                        locked.CancelledAt = DateTime.UtcNow;
                        locked.CancelledByUserId = _currentUser.UserId;
                        locked.CancellationReason = trimmedReason;
                        locked.UpdatedAt = DateTime.UtcNow;
                        locked.UpdatedByUserId = _currentUser.UserId;

                        _context.ChequeHistories.Add(new ChequeHistory
                        {
                            ChequeId = locked.Id,
                            BranchId = locked.BranchId,
                            OperationDate = DateTime.UtcNow,
                            OperationType = ChequeOperationType.Cancelled,
                            OldStatus = oldStatus,
                            NewStatus = ChequeStatus.Cancelled,
                            AmountForeign = locked.OriginalAmountForeign,
                            AmountLocal = locked.OriginalAmountLocal,
                            ReferenceType = "ReceiptCancellation",
                            ReferenceId = receipt.Id,
                            ReferenceNumber = receipt.ReceiptNumber,
                            Notes = $"إلغاء حركة استلام الشيكات ({receipt.ReceiptNumber}): {trimmedReason}",
                            CreatedAt = DateTime.UtcNow,
                            CreatedByUserId = _currentUser.UserId
                        });
                    }

                    JournalEntryHeader? revJe = null;
                    if (receipt.JournalEntryHeaderId.HasValue)
                    {
                        var origJe = await _context.JournalEntryHeaders
                            .Include(j => j.Lines)
                            .FirstOrDefaultAsync(j => j.Id == receipt.JournalEntryHeaderId.Value);
                        if (origJe != null && origJe.Lines.Any())
                        {
                            revJe = new JournalEntryHeader
                            {
                                BranchId = receipt.BranchId,
                                FiscalYearId = receipt.FiscalYearId,
                                EntryNumber = $"JV-REV-{receipt.ReceiptNumber}",
                                EntryDate = receipt.ReceiptDate.Date,
                                SourceDocumentType = SourceDocumentType.ChequeReturn,
                                Status = JournalEntryStatus.Posted,
                                PostedAt = DateTime.UtcNow,
                                PostedByUserId = _currentUser.UserId,
                                Description = $"عكس قيد استلام شيكات واردة ({receipt.ReceiptNumber}) بسبب الإلغاء: {trimmedReason}",
                                ReferenceNumber = receipt.ReceiptNumber,
                                Notes = trimmedReason,
                                TotalDebitLocal = origJe.TotalCreditLocal,
                                TotalCreditLocal = origJe.TotalDebitLocal,
                                CreatedAt = DateTime.UtcNow,
                                Lines = new List<JournalEntryLine>()
                            };

                            int lineNum = 1;
                            foreach (var l in origJe.Lines.OrderBy(x => x.LineNumber))
                            {
                                revJe.Lines.Add(new JournalEntryLine
                                {
                                    LineNumber = lineNum++,
                                    AccountId = l.AccountId,
                                    SubLedgerType = l.SubLedgerType,
                                    SubLedgerId = l.SubLedgerId,
                                    CurrencyId = l.CurrencyId,
                                    ExchangeRate = l.ExchangeRate,
                                    DebitForeign = l.CreditForeign,
                                    DebitLocal = l.CreditLocal,
                                    CreditForeign = l.DebitForeign,
                                    CreditLocal = l.DebitLocal,
                                    Description = $"عكس: {l.Description}",
                                    CreatedAt = DateTime.UtcNow
                                });
                            }

                            await _validationService.ValidateAsync(revJe, _currentUser.UserId, isManualAction: false);
                            _context.JournalEntryHeaders.Add(revJe);
                        }
                    }

                    receipt.UpdatedAt = DateTime.UtcNow;
                    receipt.UpdatedByUserId = _currentUser.UserId;
                    receipt.Notes = string.IsNullOrWhiteSpace(receipt.Notes)
                        ? $"[ملغاة: {trimmedReason}]"
                        : $"{receipt.Notes} | [ملغاة: {trimmedReason}]";

                    await _context.SaveChangesAsync();

                    await _audit.LogUpdateAsync(SC_Code, SC_Name, SC_Module, "IncomingChequeReceipt", receipt.Id.ToString(),
                        new { ActiveCheques = activeCheques.Count, receipt.TotalAmountLocal },
                        new { Status = "Cancelled", Reason = trimmedReason, ReversalJournalEntryId = revJe?.Id });

                    await transaction.CommitAsync();
                    return new ChequeOperationResultDto
                    {
                        Success = true,
                        Message = $"تم إلغاء حركة استلام الشيكات ({receipt.ReceiptNumber}) وعكس قيدها المحاسبي بنجاح.",
                        OperationId = receipt.Id,
                        OperationNumber = receipt.ReceiptNumber,
                        JournalEntryHeaderId = revJe?.Id
                    };
                }
                catch (Exception ex)
                {
                    await transaction.RollbackAsync();
                    return Fail($"حدث خطأ أثناء إلغاء حركة الاستلام: {ex.Message}");
                }
            });
        }

        public async Task<ChequeOperationResultDto> DeleteIncomingReceiptAsync(int receiptId)
        {
            if (receiptId <= 0)
                return Fail("معرّف حركة الاستلام غير صالح.");

            var strategy = _context.Database.CreateExecutionStrategy();
            return await strategy.ExecuteAsync(async () =>
            {
                using var transaction = await _context.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
                try
                {
                    var receipt = await _context.IncomingChequeReceipts
                        .Include(r => r.Cheques)
                        .FirstOrDefaultAsync(r => r.Id == receiptId);

                    if (receipt == null)
                        return Fail("حركة استلام الشيكات غير موجودة.");

                    if (_currentUser.BranchId > 0 && receipt.BranchId != _currentUser.BranchId)
                        return Fail("غير مصرح لك بحذف حركة استلام تابعة لفرع آخر.");

                    var fy = await _context.FiscalYears.AsNoTracking().FirstOrDefaultAsync(f => f.Id == receipt.FiscalYearId);
                    if (fy == null || fy.IsClosed)
                        return Fail("لا يمكن حذف حركة استلام في سنة مالية مغلقة.");

                    var (isReceiptPeriodAllowed, receiptPeriodErr) = await _fiscalPeriodService.ValidateDatePeriodAsync(receipt.ReceiptDate);
                    if (!isReceiptPeriodAllowed)
                        return Fail(receiptPeriodErr ?? "الفترة المالية لتاريخ الاستلام مغلقة.");

                    var cheques = receipt.Cheques.ToList();
                    foreach (var chq in cheques)
                    {
                        if (chq.Status != ChequeStatus.Received && chq.Status != ChequeStatus.InPortfolio)
                            return Fail($"لا يمكن حذف الحركة لأن الشيك رقم ({chq.ChequeNumber}) في حالة ({GetStatusTextAr(chq.Status)}).");
                        if (chq.CollectedAmountForeign > 0 || chq.ReturnedAmountForeign > 0 || chq.CurrentDepositId.HasValue)
                            return Fail($"لا يمكن حذف الحركة لأن الشيك رقم ({chq.ChequeNumber}) تمت عليه عمليات إيداع أو تحصيل أو ارتجاع.");
                    }

                    var chequeIds = cheques.Select(c => c.Id).ToList();
                    if (chequeIds.Any())
                    {
                        bool hasAnyChildOps = await _context.ChequeDepositLines.AnyAsync(d => chequeIds.Contains(d.ChequeId))
                            || await _context.ChequeCollections.AnyAsync(c => chequeIds.Contains(c.ChequeId))
                            || await _context.ChequeReturns.AnyAsync(r => chequeIds.Contains(r.ChequeId));
                        if (hasAnyChildOps)
                            return Fail("لا يمكن حذف حركة الاستلام لوجود عمليات إيداع أو تحصيل أو ارتجاع مسجلة على أحد شيكاتها.");

                        var histories = await _context.ChequeHistories
                            .Where(h => chequeIds.Contains(h.ChequeId))
                            .ToListAsync();
                        if (histories.Any())
                            _context.ChequeHistories.RemoveRange(histories);
                    }

                    int? jvId = receipt.JournalEntryHeaderId;
                    string receiptNumber = receipt.ReceiptNumber;
                    var oldValues = new
                    {
                        receipt.Id,
                        receipt.ReceiptNumber,
                        receipt.ReceiptDate,
                        receipt.CustomerId,
                        receipt.TotalAmountForeign,
                        receipt.TotalAmountLocal,
                        ChequeNumbers = cheques.Select(c => c.ChequeNumber).ToList(),
                        receipt.JournalEntryHeaderId
                    };

                    if (cheques.Any())
                        _context.Cheques.RemoveRange(cheques);
                    _context.IncomingChequeReceipts.Remove(receipt);
                    await _context.SaveChangesAsync();

                    if (jvId.HasValue)
                    {
                        var jv = await _context.JournalEntryHeaders
                            .Include(j => j.Lines)
                            .FirstOrDefaultAsync(j => j.Id == jvId.Value);
                        if (jv != null)
                        {
                            if (jv.Lines.Any())
                                _context.JournalEntryLines.RemoveRange(jv.Lines);
                            _context.JournalEntryHeaders.Remove(jv);
                            await _context.SaveChangesAsync();
                        }
                    }

                    await _audit.LogDeleteAsync(SC_Code, SC_Name, SC_Module, "IncomingChequeReceipt", receiptId.ToString(), oldValues,
                        $"حذف حركة استلام الشيكات ({receiptNumber}) وشيكاتها والقيد المحاسبي المرتبط نهائياً");

                    await transaction.CommitAsync();
                    return new ChequeOperationResultDto
                    {
                        Success = true,
                        Message = $"تم حذف حركة استلام الشيكات ({receiptNumber}) وشيكاتها والقيد المحاسبي المرتبط بنجاح.",
                        OperationId = receiptId,
                        OperationNumber = receiptNumber
                    };
                }
                catch (Exception ex)
                {
                    await transaction.RollbackAsync();
                    return Fail($"حدث خطأ أثناء حذف حركة الاستلام: {ex.Message}");
                }
            });
        }

        public async Task<ChequeOperationResultDto> DeleteChequeAsync(int chequeId)
        {
            if (chequeId <= 0)
                return Fail("معرّف الشيك غير صالح.");

            var strategy = _context.Database.CreateExecutionStrategy();
            return await strategy.ExecuteAsync(async () =>
            {
                using var transaction = await _context.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
                try
                {
                    var cheque = await LockChequeAsync(chequeId);
                    if (cheque == null)
                        return Fail("الشيك غير موجود.");

                    if (_currentUser.BranchId > 0 && cheque.BranchId != _currentUser.BranchId)
                        return Fail("غير مصرح لك بحذف شيك تابع لفرع آخر.");

                    if (cheque.VoucherHeaderId.HasValue)
                        return Fail("لا يمكن حذف شيك مرتبط بسند قبض؛ يرجى تعديل أو حذف سند القبض الأصلي.");

                    if (cheque.Status != ChequeStatus.Received && cheque.Status != ChequeStatus.InPortfolio)
                        return Fail($"لا يمكن حذف الشيك في حالته الحالية ({GetStatusTextAr(cheque.Status)}).");

                    if (cheque.CollectedAmountForeign > 0 || cheque.ReturnedAmountForeign > 0 || cheque.CurrentDepositId.HasValue)
                        return Fail("لا يمكن حذف شيك تمت عليه عمليات إيداع أو تحصيل أو ارتجاع.");

                    bool hasOps = await _context.ChequeDepositLines.AnyAsync(d => d.ChequeId == cheque.Id)
                        || await _context.ChequeCollections.AnyAsync(c => c.ChequeId == cheque.Id)
                        || await _context.ChequeReturns.AnyAsync(r => r.ChequeId == cheque.Id);
                    if (hasOps)
                        return Fail("لا يمكن حذف شيك مسجل عليه عمليات إيداع أو تحصيل أو ارتجاع.");

                    var fy = await _context.FiscalYears.AsNoTracking().FirstOrDefaultAsync(f => f.Id == cheque.FiscalYearId);
                    if (fy == null || fy.IsClosed)
                        return Fail("لا يمكن حذف شيك في سنة مالية مغلقة.");

                    IncomingChequeReceipt? receipt = null;
                    int siblingCount = 0;
                    if (cheque.IncomingChequeReceiptId.HasValue)
                    {
                        receipt = await _context.IncomingChequeReceipts
                            .FirstOrDefaultAsync(r => r.Id == cheque.IncomingChequeReceiptId.Value);
                        if (receipt != null)
                        {
                            var (isPeriodAllowed, periodErr) = await _fiscalPeriodService.ValidateDatePeriodAsync(receipt.ReceiptDate);
                            if (!isPeriodAllowed)
                                return Fail(periodErr ?? "الفترة المالية لحركة الاستلام مغلقة.");

                            siblingCount = await _context.Cheques
                                .CountAsync(c => c.IncomingChequeReceiptId == receipt.Id && c.Id != cheque.Id);
                        }
                    }

                    string chequeNumber = cheque.ChequeNumber;
                    var oldValues = new
                    {
                        cheque.Id,
                        cheque.ChequeNumber,
                        cheque.CustomerId,
                        cheque.OriginalAmountForeign,
                        cheque.OriginalAmountLocal,
                        cheque.IncomingChequeReceiptId
                    };

                    var histories = await _context.ChequeHistories.Where(h => h.ChequeId == cheque.Id).ToListAsync();
                    if (histories.Any())
                        _context.ChequeHistories.RemoveRange(histories);

                    if (receipt != null && siblingCount == 0)
                    {
                        int? jvId = receipt.JournalEntryHeaderId;
                        _context.Cheques.Remove(cheque);
                        _context.IncomingChequeReceipts.Remove(receipt);
                        await _context.SaveChangesAsync();

                        if (jvId.HasValue)
                        {
                            var jv = await _context.JournalEntryHeaders
                                .Include(j => j.Lines)
                                .FirstOrDefaultAsync(j => j.Id == jvId.Value);
                            if (jv != null)
                            {
                                if (jv.Lines.Any())
                                    _context.JournalEntryLines.RemoveRange(jv.Lines);
                                _context.JournalEntryHeaders.Remove(jv);
                                await _context.SaveChangesAsync();
                            }
                        }
                    }
                    else
                    {
                        decimal removedForeign = cheque.OriginalAmountForeign;
                        decimal removedLocal = cheque.OriginalAmountLocal;
                        _context.Cheques.Remove(cheque);

                        if (receipt != null)
                        {
                            receipt.TotalAmountForeign = Math.Max(0m, Math.Round(receipt.TotalAmountForeign - removedForeign, 4));
                            receipt.TotalAmountLocal = Math.Max(0m, Math.Round(receipt.TotalAmountLocal - removedLocal, 4));
                            receipt.UpdatedAt = DateTime.UtcNow;
                            receipt.UpdatedByUserId = _currentUser.UserId;

                            if (receipt.JournalEntryHeaderId.HasValue)
                            {
                                var jv = await _context.JournalEntryHeaders
                                    .Include(j => j.Lines)
                                    .FirstOrDefaultAsync(j => j.Id == receipt.JournalEntryHeaderId.Value);
                                if (jv != null)
                                {
                                    jv.TotalDebitLocal = receipt.TotalAmountLocal;
                                    jv.TotalCreditLocal = receipt.TotalAmountLocal;
                                    foreach (var line in jv.Lines)
                                    {
                                        if (line.DebitLocal > 0)
                                        {
                                            bool lineUsesBase = line.CurrencyId != receipt.CurrencyId;
                                            line.DebitForeign = lineUsesBase ? receipt.TotalAmountLocal : receipt.TotalAmountForeign;
                                            line.DebitLocal = receipt.TotalAmountLocal;
                                        }
                                        else if (line.CreditLocal > 0)
                                        {
                                            line.CreditForeign = receipt.TotalAmountForeign;
                                            line.CreditLocal = receipt.TotalAmountLocal;
                                        }
                                    }
                                    await _validationService.ValidateAsync(jv, _currentUser.UserId, isManualAction: false);
                                }
                            }
                        }

                        await _context.SaveChangesAsync();
                    }

                    await _audit.LogDeleteAsync(SC_Code, SC_Name, SC_Module, "Cheque", chequeId.ToString(), oldValues,
                        $"حذف الشيك رقم ({chequeNumber}) نهائياً وتحديث/حذف القيد المرتبط");

                    await transaction.CommitAsync();
                    return new ChequeOperationResultDto
                    {
                        Success = true,
                        Message = $"تم حذف الشيك رقم ({chequeNumber}) والقيد المرتبط به بنجاح.",
                        OperationId = chequeId,
                        OperationNumber = chequeNumber
                    };
                }
                catch (Exception ex)
                {
                    await transaction.RollbackAsync();
                    return Fail($"حدث خطأ أثناء حذف الشيك: {ex.Message}");
                }
            });
        }

        public static string GetStatusTextAr(ChequeStatus status) => status switch
        {
            ChequeStatus.Received => "مستلم",
            ChequeStatus.InPortfolio => "في حافظة الشيكات",
            ChequeStatus.Deposited => "مودع بالبنك",
            ChequeStatus.PartiallyCollected => "تحصيل جزئي",
            ChequeStatus.FullyCollected => "محصل بالكامل",
            ChequeStatus.Returned => "مرتجع",
            ChequeStatus.Cancelled => "ملغي",
            _ => "-"
        };

        public static string GetOperationTextAr(ChequeOperationType op) => op switch
        {
            ChequeOperationType.Received => "استلام الشيك",
            ChequeOperationType.PlacedInPortfolio => "إدراج بالحافظة",
            ChequeOperationType.Deposited => "إيداع بالبنك",
            ChequeOperationType.PartialCollection => "تحصيل جزئي",
            ChequeOperationType.FullCollection => "تحصيل كامل",
            ChequeOperationType.Returned => "مرتجع",
            ChequeOperationType.Cancelled => "إلغاء",
            _ => "-"
        };
    }
}
