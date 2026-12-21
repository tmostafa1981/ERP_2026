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
    public class OutgoingChequeService : IOutgoingChequeService
    {
        private readonly ErpDbContext _context;
        private readonly ICurrentUserContext _currentUser;
        private readonly IAuditService _audit;
        private readonly ICodeSequenceService _codeSequence;
        private readonly IFiscalPeriodService _fiscalPeriodService;
        private readonly IJournalEntryValidationService _validationService;
        private readonly ICurrencyRateService? _currencyRateService;

        private const string SC_Code = "OUTGOING_CHEQUES";
        private const string SC_Name = "OutgoingCheques";
        private const string SC_Module = "Cash";

        public OutgoingChequeService(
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

        public async Task<OutgoingChequePagedResultDto> GetPagedAsync(OutgoingChequeFilterDto filter)
        {
            int branchId = _currentUser.BranchId;
            var query = _context.OutgoingCheques
                .Include(c => c.OutgoingChequeIssue)
                .Include(c => c.Vendor)
                .Include(c => c.Bank)
                .Include(c => c.BankAccount)
                .Include(c => c.Currency)
                .Include(c => c.Branch)
                .AsNoTracking();

            if (branchId > 0)
                query = query.Where(c => c.BranchId == branchId);

            int totalRecords = await query.CountAsync();

            if (!string.IsNullOrWhiteSpace(filter.Search))
            {
                var s = filter.Search.Trim();
                query = query.Where(c =>
                    c.ChequeNumber.Contains(s) ||
                    (c.OutgoingChequeIssue != null && c.OutgoingChequeIssue.IssueNumber.Contains(s)) ||
                    (c.Vendor != null && (c.Vendor.Code.Contains(s) || c.Vendor.NameAr.Contains(s) || c.Vendor.NameEn.Contains(s))) ||
                    (c.PayeeName != null && c.PayeeName.Contains(s)));
            }

            if (!string.IsNullOrWhiteSpace(filter.ChequeNumber))
            {
                var cn = filter.ChequeNumber.Trim();
                query = query.Where(c => c.ChequeNumber.Contains(cn));
            }

            if (filter.VendorId.HasValue && filter.VendorId.Value > 0)
                query = query.Where(c => c.VendorId == filter.VendorId.Value);

            if (filter.BankAccountId.HasValue && filter.BankAccountId.Value > 0)
                query = query.Where(c => c.BankAccountId == filter.BankAccountId.Value);

            if (filter.Status.HasValue)
                query = query.Where(c => c.Status == filter.Status.Value);

            if (filter.DueDateFrom.HasValue)
                query = query.Where(c => c.DueDate >= filter.DueDateFrom.Value.Date);

            if (filter.DueDateTo.HasValue)
                query = query.Where(c => c.DueDate <= filter.DueDateTo.Value.Date);

            int filteredRecords = await query.CountAsync();

            var data = await query
                .OrderByDescending(c => c.DueDate)
                .ThenByDescending(c => c.Id)
                .Skip(Math.Max(0, filter.Start))
                .Take(filter.Length <= 0 ? 25 : Math.Min(filter.Length, 200))
                .Select(c => new OutgoingChequeListItemDto
                {
                    Id = c.Id,
                    OutgoingChequeIssueId = c.OutgoingChequeIssueId,
                    IssueNumber = c.OutgoingChequeIssue != null ? c.OutgoingChequeIssue.IssueNumber : "",
                    IssueDate = c.OutgoingChequeIssue != null ? c.OutgoingChequeIssue.IssueDate : c.CreatedAt,
                    ChequeNumber = c.ChequeNumber,
                    VendorId = c.VendorId,
                    VendorCode = c.Vendor != null ? c.Vendor.Code : "",
                    VendorName = c.Vendor != null ? c.Vendor.LocalizedName : "",
                    BankName = c.Bank != null ? c.Bank.LocalizedName : c.BankName,
                    BankAccountName = c.BankAccount != null ? $"{c.BankAccount.Code} - {c.BankAccount.LocalizedName}" : "",
                    PayeeName = c.PayeeName,
                    ChequeDate = c.ChequeDate,
                    DueDate = c.DueDate,
                    CurrencyCode = c.Currency != null ? c.Currency.Code : "EGP",
                    ExchangeRate = c.ExchangeRate,
                    AmountForeign = c.AmountForeign,
                    AmountLocal = c.AmountLocal,
                    Status = c.Status,
                    StatusText = GetStatusTextAr(c.Status),
                    ClearedAt = c.ClearedAt,
                    ClearanceReference = c.ClearanceReference,
                    ReturnedAt = c.ReturnedAt,
                    ReturnReason = c.ReturnReason,
                    BranchName = c.Branch != null ? c.Branch.LocalizedName : ""
                })
                .ToListAsync();

            return new OutgoingChequePagedResultDto
            {
                TotalRecords = totalRecords,
                FilteredRecords = filteredRecords,
                Data = data
            };
        }

        public async Task<OutgoingChequeIssueDetailsDto?> GetIssueDetailsAsync(int issueId)
        {
            var issue = await _context.OutgoingChequeIssues
                .Include(i => i.Branch)
                .Include(i => i.Vendor)
                .Include(i => i.VendorAccount)
                .Include(i => i.NotesPayableAccount)
                .Include(i => i.Currency)
                .Include(i => i.JournalEntryHeader)
                .Include(i => i.Cheques).ThenInclude(c => c.BankAccount)
                .Include(i => i.Cheques).ThenInclude(c => c.Bank)
                .AsNoTracking()
                .FirstOrDefaultAsync(i => i.Id == issueId);

            if (issue == null) return null;
            if (_currentUser.BranchId > 0 && issue.BranchId != _currentUser.BranchId) return null;

            return new OutgoingChequeIssueDetailsDto
            {
                Id = issue.Id,
                IssueNumber = issue.IssueNumber,
                IssueDate = issue.IssueDate,
                BranchName = issue.Branch?.LocalizedName ?? "",
                VendorId = issue.VendorId,
                VendorCode = issue.Vendor?.Code ?? "",
                VendorName = issue.Vendor?.LocalizedName ?? "",
                VendorAccountName = issue.VendorAccount != null ? $"{issue.VendorAccount.Code} - {issue.VendorAccount.LocalizedName}" : "",
                NotesPayableAccountName = issue.NotesPayableAccount != null ? $"{issue.NotesPayableAccount.Code} - {issue.NotesPayableAccount.LocalizedName}" : "",
                CurrencyCode = issue.Currency?.Code ?? "EGP",
                ExchangeRate = issue.ExchangeRate,
                TotalAmountForeign = issue.TotalAmountForeign,
                TotalAmountLocal = issue.TotalAmountLocal,
                Notes = issue.Notes,
                AttachmentPath = issue.AttachmentPath,
                JournalEntryHeaderId = issue.JournalEntryHeaderId,
                JournalEntryNumber = issue.JournalEntryHeader?.EntryNumber,
                Cheques = issue.Cheques.OrderBy(c => c.Id).Select(c => new OutgoingChequeListItemDto
                {
                    Id = c.Id,
                    OutgoingChequeIssueId = issue.Id,
                    IssueNumber = issue.IssueNumber,
                    IssueDate = issue.IssueDate,
                    ChequeNumber = c.ChequeNumber,
                    VendorId = c.VendorId,
                    VendorCode = issue.Vendor?.Code ?? "",
                    VendorName = issue.Vendor?.LocalizedName ?? "",
                    BankName = c.Bank?.LocalizedName ?? c.BankName,
                    BankAccountName = c.BankAccount != null ? $"{c.BankAccount.Code} - {c.BankAccount.LocalizedName}" : "",
                    PayeeName = c.PayeeName,
                    ChequeDate = c.ChequeDate,
                    DueDate = c.DueDate,
                    CurrencyCode = issue.Currency?.Code ?? "EGP",
                    ExchangeRate = c.ExchangeRate,
                    AmountForeign = c.AmountForeign,
                    AmountLocal = c.AmountLocal,
                    Status = c.Status,
                    StatusText = GetStatusTextAr(c.Status),
                    ClearedAt = c.ClearedAt,
                    ClearanceReference = c.ClearanceReference,
                    ReturnedAt = c.ReturnedAt,
                    ReturnReason = c.ReturnReason,
                    BranchName = issue.Branch?.LocalizedName ?? ""
                }).ToList()
            };
        }

        public async Task<ChequeOperationResultDto> IssueChequesAsync(CreateOutgoingChequeIssueDto dto)
        {
            if (dto.VendorId <= 0)
                return Fail("يرجى اختيار المورد.");

            if (dto.Cheques == null || dto.Cheques.Count == 0)
                return Fail("يرجى إضافة شيك واحد على الأقل.");

            var (isPeriodAllowed, periodError) = await _fiscalPeriodService.ValidateDatePeriodAsync(dto.IssueDate);
            if (!isPeriodAllowed)
                return Fail(periodError ?? "الفترة المالية مغلقة.");

            int currentBranchId = _currentUser.BranchId;
            if (currentBranchId <= 0)
                return Fail("يرجى تحديد الفرع النشط أولاً.");

            var activeFy = await _context.FiscalYears.AsNoTracking()
                .FirstOrDefaultAsync(f => f.IsActive && !f.IsClosed && dto.IssueDate >= f.StartDate && dto.IssueDate <= f.EndDate);
            if (activeFy == null)
                return Fail("لا توجد سنة مالية نشطة ومفتوحة تغطي تاريخ الإصدار.");

            var vendor = await _context.Vendors
                .Include(v => v.VendorCategory)
                .AsNoTracking()
                .FirstOrDefaultAsync(v => v.Id == dto.VendorId && v.IsActive);
            if (vendor == null)
                return Fail("المورد المحدد غير موجود أو غير نشط.");

            if (vendor.BranchId != currentBranchId)
                return Fail("غير مصرح لك بإصدار شيكات لمورد تابع لفرع آخر.");

            int? vendorAccountId = vendor.FinancialAccountId ?? vendor.VendorCategory?.ControlAccountId;
            if (!vendorAccountId.HasValue || vendorAccountId.Value <= 0)
            {
                var defaultAp = await _context.GLAccounts.IgnoreQueryFilters().AsNoTracking()
                    .FirstOrDefaultAsync(a => a.Code == "210101" && a.IsActive && !a.IsGroup);
                vendorAccountId = defaultAp?.Id;
            }
            if (!vendorAccountId.HasValue || vendorAccountId.Value <= 0)
                return Fail("لا يوجد حساب مالي مرتبط بالمورد أو بتصنيف المورد.");

            var notesPayableAcc = await ResolveNotesPayableAccountAsync();
            if (notesPayableAcc == null)
                return Fail("حساب أوراق الدفع (210103) غير موجود في شجرة الحسابات.");

            int currencyId = dto.CurrencyId ?? vendor.CurrencyId ?? 0;
            Currency? currency = null;
            if (currencyId > 0)
                currency = await _context.Currencies.AsNoTracking().FirstOrDefaultAsync(c => c.Id == currencyId && c.IsActive);
            if (currency == null)
                currency = await _context.Currencies.AsNoTracking().FirstOrDefaultAsync(c => c.IsBaseCurrency && c.IsActive);
            if (currency == null)
                return Fail("يرجى تحديد عملة صالحة.");

            if (vendor.CurrencyId.HasValue && vendor.CurrencyId.Value != currency.Id)
                return Fail("عملة الحركة لا تطابق عملة المورد المعتمدة.");

            decimal exchangeRate;
            if (currency.IsBaseCurrency)
            {
                exchangeRate = 1.000000m;
            }
            else if (_currencyRateService != null && !(_currentUser.HasPermission("MasterData.CurrencyRates.Override") && dto.ExchangeRate.HasValue && dto.ExchangeRate.Value > 0))
            {
                var rateRes = await _currencyRateService.ResolveExchangeRateAsync(currency.Id, dto.IssueDate);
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

            var seenKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < dto.Cheques.Count; i++)
            {
                var line = dto.Cheques[i];
                int row = i + 1;
                if (string.IsNullOrWhiteSpace(line.ChequeNumber))
                    return Fail($"الشيك رقم {row}: يرجى إدخال رقم الشيك.");
                if (line.BankAccountId <= 0)
                    return Fail($"الشيك رقم {row}: يرجى اختيار الحساب البنكي المسحوب عليه.");
                if (line.DueDate == default)
                    return Fail($"الشيك رقم {row}: يرجى تحديد تاريخ الاستحقاق.");
                if (line.AmountForeign <= 0)
                    return Fail($"الشيك رقم {row}: المبلغ يجب أن يكون أكبر من صفر.");

                string key = $"{line.ChequeNumber.Trim().ToLowerInvariant()}|{line.BankAccountId}";
                if (!seenKeys.Add(key))
                    return Fail($"رقم الشيك ({line.ChequeNumber.Trim()}) مكرر في نفس الحركة لنفس الحساب البنكي.");
            }

            var strategy = _context.Database.CreateExecutionStrategy();
            return await strategy.ExecuteAsync(async () =>
            {
                using var transaction = await _context.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
                try
                {
                    var bankAccountIds = dto.Cheques.Select(c => c.BankAccountId).Distinct().ToList();
                    var bankAccounts = await _context.GLAccounts.AsNoTracking()
                        .Where(a => bankAccountIds.Contains(a.Id) && a.IsActive && !a.IsGroup)
                        .ToDictionaryAsync(a => a.Id);

                    foreach (var line in dto.Cheques)
                    {
                        if (!bankAccounts.TryGetValue(line.BankAccountId, out var bankAcc))
                            return Fail("الحساب البنكي المحدد غير موجود أو غير نشط.");
                        if (bankAcc.BranchId.HasValue && bankAcc.BranchId.Value != currentBranchId)
                            return Fail($"الحساب البنكي ({bankAcc.Code}) مخصص لفرع آخر.");

                        string chqNum = line.ChequeNumber.Trim();
                        bool dup = await _context.OutgoingCheques.AsNoTracking()
                            .AnyAsync(c => c.BranchId == currentBranchId
                                && c.Status != OutgoingChequeStatus.Cancelled
                                && c.BankAccountId == line.BankAccountId
                                && c.ChequeNumber == chqNum);
                        if (dup)
                            return Fail($"الشيك الصادر رقم ({chqNum}) مسجل مسبقاً على نفس الحساب البنكي في هذا الفرع.");
                    }

                    string issueNumber = await _codeSequence.GetNextCodeAsync("OutgoingChequeIssue", currentBranchId);
                    decimal totalForeign = dto.Cheques.Sum(c => Math.Round(c.AmountForeign, 4));
                    decimal totalLocal = Math.Round(totalForeign * exchangeRate, 4);

                    var issue = new OutgoingChequeIssue
                    {
                        BranchId = currentBranchId,
                        FiscalYearId = activeFy.Id,
                        IssueNumber = issueNumber,
                        IssueDate = dto.IssueDate.Date,
                        VendorId = vendor.Id,
                        VendorAccountId = vendorAccountId.Value,
                        NotesPayableAccountId = notesPayableAcc.Id,
                        CurrencyId = currency.Id,
                        ExchangeRate = exchangeRate,
                        TotalAmountForeign = totalForeign,
                        TotalAmountLocal = totalLocal,
                        Notes = dto.Notes?.Trim(),
                        AttachmentPath = dto.AttachmentPath?.Trim(),
                        CreatedAt = DateTime.UtcNow,
                        CreatedByUserId = _currentUser.UserId
                    };

                    _context.OutgoingChequeIssues.Add(issue);
                    await _context.SaveChangesAsync();

                    foreach (var line in dto.Cheques)
                    {
                        decimal amtForeign = Math.Round(line.AmountForeign, 4);
                        decimal amtLocal = Math.Round(amtForeign * exchangeRate, 4);
                        var bankAcc = bankAccounts[line.BankAccountId];

                        _context.OutgoingCheques.Add(new OutgoingCheque
                        {
                            BranchId = currentBranchId,
                            FiscalYearId = activeFy.Id,
                            OutgoingChequeIssueId = issue.Id,
                            VendorId = vendor.Id,
                            VendorAccountId = vendorAccountId.Value,
                            NotesPayableAccountId = notesPayableAcc.Id,
                            ChequeNumber = line.ChequeNumber.Trim(),
                            ChequeDate = line.ChequeDate?.Date ?? dto.IssueDate.Date,
                            DueDate = line.DueDate.Date,
                            BankId = line.BankId,
                            BankAccountId = line.BankAccountId,
                            BankName = line.BankName?.Trim() ?? bankAcc.LocalizedName,
                            PayeeName = string.IsNullOrWhiteSpace(line.PayeeName) ? vendor.LocalizedName : line.PayeeName.Trim(),
                            CurrencyId = currency.Id,
                            ExchangeRate = exchangeRate,
                            AmountForeign = amtForeign,
                            AmountLocal = amtLocal,
                            Status = OutgoingChequeStatus.Issued,
                            Notes = line.Notes?.Trim() ?? dto.Notes?.Trim(),
                            AttachmentPath = dto.AttachmentPath?.Trim(),
                            CreatedAt = DateTime.UtcNow,
                            CreatedByUserId = _currentUser.UserId
                        });
                    }

                    await _context.SaveChangesAsync();

                    bool npUsesBase = false;
                    if (notesPayableAcc.CurrencyId.HasValue && notesPayableAcc.CurrencyId.Value != currency.Id)
                    {
                        var npCurr = await _context.Currencies.AsNoTracking().FirstOrDefaultAsync(c => c.Id == notesPayableAcc.CurrencyId.Value);
                        npUsesBase = npCurr != null && npCurr.IsBaseCurrency;
                    }

                    var jvHeader = new JournalEntryHeader
                    {
                        BranchId = currentBranchId,
                        FiscalYearId = activeFy.Id,
                        EntryDate = dto.IssueDate.Date,
                        EntryNumber = $"JV-{issueNumber}",
                        Description = $"إصدار شيكات صادرة للمورد ({vendor.LocalizedName}) - {issueNumber}",
                        ReferenceNumber = issueNumber,
                        Notes = dto.Notes?.Trim(),
                        Status = JournalEntryStatus.Posted,
                        SourceDocumentType = SourceDocumentType.OutgoingChequeIssue,
                        SourceDocumentId = issue.Id,
                        TotalDebitLocal = totalLocal,
                        TotalCreditLocal = totalLocal,
                        PostedAt = DateTime.UtcNow,
                        PostedByUserId = _currentUser.UserId,
                        CreatedAt = DateTime.UtcNow,
                        Lines = new List<JournalEntryLine>
                        {
                            new()
                            {
                                LineNumber = 1,
                                AccountId = vendorAccountId.Value,
                                SubLedgerType = SubLedgerType.Vendor,
                                SubLedgerId = vendor.Id,
                                CurrencyId = currency.Id,
                                ExchangeRate = exchangeRate,
                                DebitForeign = totalForeign,
                                DebitLocal = totalLocal,
                                CreditForeign = 0,
                                CreditLocal = 0,
                                Description = $"سداد مورد ({vendor.Code} - {vendor.LocalizedName}) بشيكات صادرة {issueNumber}",
                                CreatedAt = DateTime.UtcNow
                            },
                            new()
                            {
                                LineNumber = 2,
                                AccountId = notesPayableAcc.Id,
                                SubLedgerType = SubLedgerType.None,
                                CurrencyId = npUsesBase ? notesPayableAcc.CurrencyId!.Value : currency.Id,
                                ExchangeRate = npUsesBase ? 1.0m : exchangeRate,
                                DebitForeign = 0,
                                DebitLocal = 0,
                                CreditForeign = npUsesBase ? totalLocal : totalForeign,
                                CreditLocal = totalLocal,
                                Description = $"إثبات أوراق دفع شيكات صادرة {issueNumber}",
                                CreatedAt = DateTime.UtcNow
                            }
                        }
                    };

                    await _validationService.ValidateAsync(jvHeader, _currentUser.UserId, isManualAction: false);
                    _context.JournalEntryHeaders.Add(jvHeader);
                    await _context.SaveChangesAsync();

                    issue.JournalEntryHeaderId = jvHeader.Id;
                    await _context.SaveChangesAsync();

                    await _audit.LogCreateAsync(SC_Code, SC_Name, SC_Module, "OutgoingChequeIssue", issue.Id.ToString(), new
                    {
                        issue.Id,
                        issue.IssueNumber,
                        issue.VendorId,
                        ChequeCount = dto.Cheques.Count,
                        issue.TotalAmountLocal,
                        JournalEntryHeaderId = jvHeader.Id
                    });

                    await transaction.CommitAsync();
                    return new ChequeOperationResultDto
                    {
                        Success = true,
                        Message = $"تم إصدار ({dto.Cheques.Count}) شيك للمورد بنجاح برقم حركة ({issueNumber}).",
                        OperationId = issue.Id,
                        OperationNumber = issueNumber,
                        JournalEntryHeaderId = jvHeader.Id
                    };
                }
                catch (Exception ex)
                {
                    await transaction.RollbackAsync();
                    return Fail($"حدث خطأ أثناء إصدار الشيكات: {ex.Message}");
                }
            });
        }

        public async Task<ChequeOperationResultDto> ClearChequeAsync(ClearOutgoingChequeDto dto)
        {
            var (isPeriodAllowed, periodError) = await _fiscalPeriodService.ValidateDatePeriodAsync(dto.ClearDate);
            if (!isPeriodAllowed)
                return Fail(periodError ?? "الفترة المالية مغلقة.");

            int currentBranchId = _currentUser.BranchId;
            var activeFy = await _context.FiscalYears.AsNoTracking()
                .FirstOrDefaultAsync(f => f.IsActive && !f.IsClosed && dto.ClearDate >= f.StartDate && dto.ClearDate <= f.EndDate);
            if (activeFy == null)
                return Fail("لا توجد سنة مالية نشطة ومفتوحة تغطي تاريخ الصرف.");

            var strategy = _context.Database.CreateExecutionStrategy();
            return await strategy.ExecuteAsync(async () =>
            {
                using var transaction = await _context.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
                try
                {
                    var cheque = await LockChequeAsync(dto.OutgoingChequeId);
                    if (cheque == null)
                        return Fail("الشيك الصادر غير موجود.");

                    if (currentBranchId > 0 && cheque.BranchId != currentBranchId)
                        return Fail("غير مصرح لك بصرف شيك تابع لفرع آخر.");

                    if (cheque.Status != OutgoingChequeStatus.Issued)
                        return Fail($"لا يمكن صرف شيك حالته الحالية ({GetStatusTextAr(cheque.Status)}).");

                    int bankAccId = dto.BankAccountId.HasValue && dto.BankAccountId.Value > 0
                        ? dto.BankAccountId.Value
                        : cheque.BankAccountId;

                    var bankAcc = await _context.GLAccounts.AsNoTracking().FirstOrDefaultAsync(a => a.Id == bankAccId && a.IsActive && !a.IsGroup);
                    if (bankAcc == null)
                        return Fail("الحساب البنكي غير موجود أو غير نشط.");
                    if (bankAcc.BranchId.HasValue && currentBranchId > 0 && bankAcc.BranchId.Value != currentBranchId)
                        return Fail("الحساب البنكي مخصص لفرع آخر.");

                    string clearNum = await _codeSequence.GetNextCodeAsync("OutgoingChequeClearance", cheque.BranchId);

                    bool bankUsesBase = false;
                    if (bankAcc.CurrencyId.HasValue && bankAcc.CurrencyId.Value != cheque.CurrencyId)
                    {
                        var bCurr = await _context.Currencies.AsNoTracking().FirstOrDefaultAsync(c => c.Id == bankAcc.CurrencyId.Value);
                        bankUsesBase = bCurr != null && bCurr.IsBaseCurrency;
                    }

                    var notesPayableAcc = await _context.GLAccounts.AsNoTracking().FirstOrDefaultAsync(a => a.Id == cheque.NotesPayableAccountId);
                    bool npUsesBase = false;
                    if (notesPayableAcc != null && notesPayableAcc.CurrencyId.HasValue && notesPayableAcc.CurrencyId.Value != cheque.CurrencyId)
                    {
                        var npCurr = await _context.Currencies.AsNoTracking().FirstOrDefaultAsync(c => c.Id == notesPayableAcc.CurrencyId.Value);
                        if (npCurr != null && npCurr.IsBaseCurrency)
                            npUsesBase = true;
                        else
                            return Fail($"حساب أوراق الدفع ({notesPayableAcc.Code}) مقيد بعملة تختلف عن عملة الشيك.");
                    }

                    var jvHeader = new JournalEntryHeader
                    {
                        BranchId = cheque.BranchId,
                        FiscalYearId = activeFy.Id,
                        EntryDate = dto.ClearDate.Date,
                        EntryNumber = $"JV-{clearNum}",
                        Description = $"صرف شيك صادر رقم {cheque.ChequeNumber} ({clearNum}) من {bankAcc.LocalizedName}",
                        ReferenceNumber = clearNum,
                        Notes = dto.Notes?.Trim(),
                        Status = JournalEntryStatus.Posted,
                        SourceDocumentType = SourceDocumentType.OutgoingChequeClearance,
                        SourceDocumentId = cheque.Id,
                        TotalDebitLocal = cheque.AmountLocal,
                        TotalCreditLocal = cheque.AmountLocal,
                        PostedAt = DateTime.UtcNow,
                        PostedByUserId = _currentUser.UserId,
                        CreatedAt = DateTime.UtcNow,
                        Lines = new List<JournalEntryLine>
                        {
                            new()
                            {
                                LineNumber = 1,
                                AccountId = cheque.NotesPayableAccountId,
                                SubLedgerType = SubLedgerType.None,
                                CurrencyId = npUsesBase ? notesPayableAcc!.CurrencyId!.Value : cheque.CurrencyId,
                                ExchangeRate = npUsesBase ? 1.0m : cheque.ExchangeRate,
                                DebitForeign = npUsesBase ? cheque.AmountLocal : cheque.AmountForeign,
                                DebitLocal = cheque.AmountLocal,
                                CreditForeign = 0,
                                CreditLocal = 0,
                                Description = $"إقفال ورقة دفع شيك رقم {cheque.ChequeNumber}",
                                CreatedAt = DateTime.UtcNow
                            },
                            new()
                            {
                                LineNumber = 2,
                                AccountId = bankAcc.Id,
                                SubLedgerType = SubLedgerType.None,
                                CurrencyId = bankUsesBase ? bankAcc.CurrencyId!.Value : cheque.CurrencyId,
                                ExchangeRate = bankUsesBase ? 1.0m : cheque.ExchangeRate,
                                DebitForeign = 0,
                                DebitLocal = 0,
                                CreditForeign = bankUsesBase ? cheque.AmountLocal : cheque.AmountForeign,
                                CreditLocal = cheque.AmountLocal,
                                Description = $"خصم بنكي لصرف شيك صادر رقم {cheque.ChequeNumber}",
                                CreatedAt = DateTime.UtcNow
                            }
                        }
                    };

                    await _validationService.ValidateAsync(jvHeader, _currentUser.UserId, isManualAction: false);
                    _context.JournalEntryHeaders.Add(jvHeader);
                    await _context.SaveChangesAsync();

                    cheque.Status = OutgoingChequeStatus.Cleared;
                    cheque.ClearedAt = dto.ClearDate.Date;
                    cheque.ClearedBankAccountId = bankAcc.Id;
                    cheque.ClearanceReference = dto.ClearanceReference?.Trim();
                    cheque.ClearanceJournalEntryId = jvHeader.Id;
                    cheque.UpdatedAt = DateTime.UtcNow;
                    cheque.UpdatedByUserId = _currentUser.UserId;

                    await _context.SaveChangesAsync();
                    await _audit.LogUpdateAsync(SC_Code, SC_Name, SC_Module, "OutgoingCheque", cheque.Id.ToString(),
                        new { Status = OutgoingChequeStatus.Issued },
                        new { Status = OutgoingChequeStatus.Cleared, cheque.ClearedAt, cheque.ClearedBankAccountId, cheque.ClearanceReference });

                    await transaction.CommitAsync();
                    return new ChequeOperationResultDto
                    {
                        Success = true,
                        Message = $"تم تسجيل صرف الشيك رقم ({cheque.ChequeNumber}) من البنك بنجاح.",
                        OperationId = cheque.Id,
                        OperationNumber = clearNum,
                        JournalEntryHeaderId = jvHeader.Id
                    };
                }
                catch (Exception ex)
                {
                    await transaction.RollbackAsync();
                    return Fail($"حدث خطأ أثناء صرف الشيك: {ex.Message}");
                }
            });
        }

        public async Task<ChequeOperationResultDto> ReturnChequeAsync(ReturnOutgoingChequeDto dto)
        {
            if (string.IsNullOrWhiteSpace(dto.ReturnReason))
                return Fail("يرجى إدخال سبب الارتداد.");

            var (isPeriodAllowed, periodError) = await _fiscalPeriodService.ValidateDatePeriodAsync(dto.ReturnDate);
            if (!isPeriodAllowed)
                return Fail(periodError ?? "الفترة المالية مغلقة.");

            int currentBranchId = _currentUser.BranchId;
            var activeFy = await _context.FiscalYears.AsNoTracking()
                .FirstOrDefaultAsync(f => f.IsActive && !f.IsClosed && dto.ReturnDate >= f.StartDate && dto.ReturnDate <= f.EndDate);
            if (activeFy == null)
                return Fail("لا توجد سنة مالية نشطة ومفتوحة تغطي تاريخ الارتداد.");

            var strategy = _context.Database.CreateExecutionStrategy();
            return await strategy.ExecuteAsync(async () =>
            {
                using var transaction = await _context.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
                try
                {
                    var cheque = await LockChequeAsync(dto.OutgoingChequeId);
                    if (cheque == null)
                        return Fail("الشيك الصادر غير موجود.");

                    if (currentBranchId > 0 && cheque.BranchId != currentBranchId)
                        return Fail("غير مصرح لك بالتعامل مع شيك تابع لفرع آخر.");

                    if (cheque.Status != OutgoingChequeStatus.Issued && cheque.Status != OutgoingChequeStatus.Cleared)
                        return Fail($"لا يمكن تسجيل ارتداد لشيك حالته الحالية ({GetStatusTextAr(cheque.Status)}).");

                    string retNum = await _codeSequence.GetNextCodeAsync("OutgoingChequeReturn", cheque.BranchId);
                    decimal feeForeign = dto.BankFeeAmountForeign > 0 ? dto.BankFeeAmountForeign : 0m;
                    decimal feeLocal = feeForeign > 0 ? Math.Round(feeForeign * cheque.ExchangeRate, 4) : 0m;

                    var oldStatus = cheque.Status;
                    var jvLines = new List<JournalEntryLine>();
                    int lineNum = 1;

                    if (oldStatus == OutgoingChequeStatus.Cleared && cheque.ClearedBankAccountId.HasValue)
                    {
                        jvLines.Add(new JournalEntryLine
                        {
                            LineNumber = lineNum++,
                            AccountId = cheque.ClearedBankAccountId.Value,
                            SubLedgerType = SubLedgerType.None,
                            CurrencyId = cheque.CurrencyId,
                            ExchangeRate = cheque.ExchangeRate,
                            DebitForeign = cheque.AmountForeign,
                            DebitLocal = cheque.AmountLocal,
                            CreditForeign = 0,
                            CreditLocal = 0,
                            Description = $"عكس صرف شيك صادر مرتد رقم {cheque.ChequeNumber}",
                            CreatedAt = DateTime.UtcNow
                        });
                        jvLines.Add(new JournalEntryLine
                        {
                            LineNumber = lineNum++,
                            AccountId = cheque.VendorAccountId,
                            SubLedgerType = SubLedgerType.Vendor,
                            SubLedgerId = cheque.VendorId,
                            CurrencyId = cheque.CurrencyId,
                            ExchangeRate = cheque.ExchangeRate,
                            DebitForeign = 0,
                            DebitLocal = 0,
                            CreditForeign = cheque.AmountForeign,
                            CreditLocal = cheque.AmountLocal,
                            Description = $"إعادة مديونية مورد لشيك صادر مرتد بعد الصرف رقم {cheque.ChequeNumber}",
                            CreatedAt = DateTime.UtcNow
                        });
                    }
                    else
                    {
                        jvLines.Add(new JournalEntryLine
                        {
                            LineNumber = lineNum++,
                            AccountId = cheque.NotesPayableAccountId,
                            SubLedgerType = SubLedgerType.None,
                            CurrencyId = cheque.CurrencyId,
                            ExchangeRate = cheque.ExchangeRate,
                            DebitForeign = cheque.AmountForeign,
                            DebitLocal = cheque.AmountLocal,
                            CreditForeign = 0,
                            CreditLocal = 0,
                            Description = $"إقفال ورقة دفع شيك مرتد رقم {cheque.ChequeNumber}",
                            CreatedAt = DateTime.UtcNow
                        });
                        jvLines.Add(new JournalEntryLine
                        {
                            LineNumber = lineNum++,
                            AccountId = cheque.VendorAccountId,
                            SubLedgerType = SubLedgerType.Vendor,
                            SubLedgerId = cheque.VendorId,
                            CurrencyId = cheque.CurrencyId,
                            ExchangeRate = cheque.ExchangeRate,
                            DebitForeign = 0,
                            DebitLocal = 0,
                            CreditForeign = cheque.AmountForeign,
                            CreditLocal = cheque.AmountLocal,
                            Description = $"إعادة مديونية مورد لشيك صادر مرتد رقم {cheque.ChequeNumber}",
                            CreatedAt = DateTime.UtcNow
                        });
                    }

                    if (feeForeign > 0)
                    {
                        var feeAcc = dto.BankFeeAccountId.HasValue && dto.BankFeeAccountId.Value > 0
                            ? await _context.GLAccounts.AsNoTracking().FirstOrDefaultAsync(a => a.Id == dto.BankFeeAccountId.Value && a.IsActive && !a.IsGroup)
                            : await _context.GLAccounts.IgnoreQueryFilters().AsNoTracking()
                                .FirstOrDefaultAsync(a => a.IsActive && !a.IsGroup && (a.Code == "520301" || a.Code == "5203" || a.NameAr.Contains("مصاريف بنكية") || a.NameAr.Contains("عمولات بنكية")));
                        if (feeAcc == null)
                            return Fail("يرجى تحديد حساب مصاريف بنكية لتسجيل رسوم الارتداد.");

                        int feeBankAccId = cheque.ClearedBankAccountId ?? cheque.BankAccountId;
                        jvLines.Add(new JournalEntryLine
                        {
                            LineNumber = lineNum++,
                            AccountId = feeAcc.Id,
                            SubLedgerType = SubLedgerType.None,
                            CurrencyId = cheque.CurrencyId,
                            ExchangeRate = cheque.ExchangeRate,
                            DebitForeign = feeForeign,
                            DebitLocal = feeLocal,
                            CreditForeign = 0,
                            CreditLocal = 0,
                            Description = $"رسوم ارتداد شيك صادر رقم {cheque.ChequeNumber}",
                            CreatedAt = DateTime.UtcNow
                        });
                        jvLines.Add(new JournalEntryLine
                        {
                            LineNumber = lineNum++,
                            AccountId = feeBankAccId,
                            SubLedgerType = SubLedgerType.None,
                            CurrencyId = cheque.CurrencyId,
                            ExchangeRate = cheque.ExchangeRate,
                            DebitForeign = 0,
                            DebitLocal = 0,
                            CreditForeign = feeForeign,
                            CreditLocal = feeLocal,
                            Description = $"خصم رسوم ارتداد شيك صادر رقم {cheque.ChequeNumber}",
                            CreatedAt = DateTime.UtcNow
                        });
                    }

                    var totalLocal = jvLines.Sum(l => l.DebitLocal);
                    var jvHeader = new JournalEntryHeader
                    {
                        BranchId = cheque.BranchId,
                        FiscalYearId = activeFy.Id,
                        EntryDate = dto.ReturnDate.Date,
                        EntryNumber = $"JV-{retNum}",
                        Description = $"ارتداد شيك صادر رقم {cheque.ChequeNumber} ({retNum}) - {dto.ReturnReason.Trim()}",
                        ReferenceNumber = retNum,
                        Notes = dto.Notes?.Trim(),
                        Status = JournalEntryStatus.Posted,
                        SourceDocumentType = SourceDocumentType.OutgoingChequeReturn,
                        SourceDocumentId = cheque.Id,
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

                    cheque.Status = OutgoingChequeStatus.Returned;
                    cheque.ReturnedAt = dto.ReturnDate.Date;
                    cheque.ReturnReason = dto.ReturnReason.Trim();
                    cheque.BankFeeAmountForeign = feeForeign;
                    cheque.BankFeeAmountLocal = feeLocal;
                    cheque.ReturnJournalEntryId = jvHeader.Id;
                    cheque.UpdatedAt = DateTime.UtcNow;
                    cheque.UpdatedByUserId = _currentUser.UserId;

                    await _context.SaveChangesAsync();
                    await _audit.LogUpdateAsync(SC_Code, SC_Name, SC_Module, "OutgoingCheque", cheque.Id.ToString(),
                        new { Status = oldStatus },
                        new { Status = OutgoingChequeStatus.Returned, cheque.ReturnReason, cheque.BankFeeAmountLocal });

                    await transaction.CommitAsync();
                    return new ChequeOperationResultDto
                    {
                        Success = true,
                        Message = $"تم تسجيل ارتداد الشيك الصادر رقم ({cheque.ChequeNumber}) بنجاح.",
                        OperationId = cheque.Id,
                        OperationNumber = retNum,
                        JournalEntryHeaderId = jvHeader.Id
                    };
                }
                catch (Exception ex)
                {
                    await transaction.RollbackAsync();
                    return Fail($"حدث خطأ أثناء تسجيل ارتداد الشيك: {ex.Message}");
                }
            });
        }

        public async Task<ChequeOperationResultDto> CancelChequeAsync(int outgoingChequeId, string reason)
        {
            if (string.IsNullOrWhiteSpace(reason))
                return Fail("يرجى إدخال سبب الإلغاء.");

            var cheque = await LockChequeAsync(outgoingChequeId);
            if (cheque == null)
                return Fail("الشيك غير موجود.");

            if (_currentUser.BranchId > 0 && cheque.BranchId != _currentUser.BranchId)
                return Fail("غير مصرح لك بإلغاء شيك تابع لفرع آخر.");

            if (cheque.Status != OutgoingChequeStatus.Issued)
                return Fail($"لا يمكن إلغاء شيك حالته الحالية ({GetStatusTextAr(cheque.Status)}).");

            var (isPeriodAllowed, periodError) = await _fiscalPeriodService.ValidateDatePeriodAsync(DateTime.UtcNow.Date);
            if (!isPeriodAllowed)
                return Fail(periodError ?? "الفترة المالية مغلقة.");

            var activeFy = await _context.FiscalYears.AsNoTracking()
                .FirstOrDefaultAsync(f => f.IsActive && !f.IsClosed);
            if (activeFy == null)
                return Fail("لا توجد سنة مالية نشطة ومفتوحة.");

            string cancelNum = await _codeSequence.GetNextCodeAsync("OutgoingChequeReturn", cheque.BranchId);

            var jvHeader = new JournalEntryHeader
            {
                BranchId = cheque.BranchId,
                FiscalYearId = activeFy.Id,
                EntryDate = DateTime.UtcNow.Date,
                EntryNumber = $"JV-{cancelNum}",
                Description = $"إلغاء شيك صادر رقم {cheque.ChequeNumber} - {reason.Trim()}",
                ReferenceNumber = cancelNum,
                Status = JournalEntryStatus.Posted,
                SourceDocumentType = SourceDocumentType.OutgoingChequeReturn,
                SourceDocumentId = cheque.Id,
                TotalDebitLocal = cheque.AmountLocal,
                TotalCreditLocal = cheque.AmountLocal,
                PostedAt = DateTime.UtcNow,
                PostedByUserId = _currentUser.UserId,
                CreatedAt = DateTime.UtcNow,
                Lines = new List<JournalEntryLine>
                {
                    new()
                    {
                        LineNumber = 1,
                        AccountId = cheque.NotesPayableAccountId,
                        SubLedgerType = SubLedgerType.None,
                        CurrencyId = cheque.CurrencyId,
                        ExchangeRate = cheque.ExchangeRate,
                        DebitForeign = cheque.AmountForeign,
                        DebitLocal = cheque.AmountLocal,
                        CreditForeign = 0,
                        CreditLocal = 0,
                        Description = $"إلغاء ورقة دفع شيك رقم {cheque.ChequeNumber}",
                        CreatedAt = DateTime.UtcNow
                    },
                    new()
                    {
                        LineNumber = 2,
                        AccountId = cheque.VendorAccountId,
                        SubLedgerType = SubLedgerType.Vendor,
                        SubLedgerId = cheque.VendorId,
                        CurrencyId = cheque.CurrencyId,
                        ExchangeRate = cheque.ExchangeRate,
                        DebitForeign = 0,
                        DebitLocal = 0,
                        CreditForeign = cheque.AmountForeign,
                        CreditLocal = cheque.AmountLocal,
                        Description = $"إعادة رصيد مورد لإلغاء شيك رقم {cheque.ChequeNumber}",
                        CreatedAt = DateTime.UtcNow
                    }
                }
            };

            await _validationService.ValidateAsync(jvHeader, _currentUser.UserId, isManualAction: false);
            _context.JournalEntryHeaders.Add(jvHeader);

            cheque.Status = OutgoingChequeStatus.Cancelled;
            cheque.CancelledAt = DateTime.UtcNow;
            cheque.CancelledByUserId = _currentUser.UserId;
            cheque.CancellationReason = reason.Trim();
            cheque.ReturnJournalEntry = jvHeader;
            cheque.UpdatedAt = DateTime.UtcNow;
            cheque.UpdatedByUserId = _currentUser.UserId;

            await _context.SaveChangesAsync();
            await _audit.LogUpdateAsync(SC_Code, SC_Name, SC_Module, "OutgoingCheque", cheque.Id.ToString(),
                new { Status = OutgoingChequeStatus.Issued },
                new { Status = OutgoingChequeStatus.Cancelled, cheque.CancellationReason });

            return new ChequeOperationResultDto { Success = true, Message = "تم إلغاء الشيك الصادر وعكس قيده بنجاح.", JournalEntryHeaderId = jvHeader.Id };
        }

        public async Task<OutgoingChequeEditDto?> GetChequeForEditAsync(int outgoingChequeId)
        {
            var query = _context.OutgoingCheques
                .AsNoTracking()
                .Include(c => c.Vendor)
                .Include(c => c.BankAccount)
                .Include(c => c.NotesPayableAccount)
                .Include(c => c.Currency)
                .Include(c => c.Branch)
                .Include(c => c.OutgoingChequeIssue)
                .Where(c => c.Id == outgoingChequeId);

            if (_currentUser.BranchId > 0)
                query = query.Where(c => c.BranchId == _currentUser.BranchId);

            var c = await query.FirstOrDefaultAsync();
            if (c == null) return null;

            return new OutgoingChequeEditDto
            {
                Id = c.Id,
                OutgoingChequeIssueId = c.OutgoingChequeIssueId,
                IssueNumber = c.OutgoingChequeIssue?.IssueNumber ?? string.Empty,
                IssueDate = c.OutgoingChequeIssue?.IssueDate ?? c.CreatedAt.Date,
                BranchName = c.Branch?.LocalizedName ?? string.Empty,
                VendorId = c.VendorId,
                VendorDisplay = c.Vendor != null ? $"{c.Vendor.Code} - {c.Vendor.LocalizedName}" : string.Empty,
                ChequeNumber = c.ChequeNumber,
                ChequeDate = c.ChequeDate,
                DueDate = c.DueDate,
                BankId = c.BankId,
                BankAccountId = c.BankAccountId,
                BankAccountDisplay = c.BankAccount != null ? $"{c.BankAccount.Code} - {c.BankAccount.LocalizedName}" : string.Empty,
                NotesPayableAccountId = c.NotesPayableAccountId,
                NotesPayableAccountDisplay = c.NotesPayableAccount != null ? $"{c.NotesPayableAccount.Code} - {c.NotesPayableAccount.LocalizedName}" : string.Empty,
                BankName = c.BankName,
                PayeeName = c.PayeeName,
                CurrencyCode = c.Currency?.Code ?? "EGP",
                ExchangeRate = c.ExchangeRate,
                AmountForeign = c.AmountForeign,
                AmountLocal = c.AmountLocal,
                Status = c.Status,
                StatusText = GetStatusTextAr(c.Status),
                Notes = c.Notes
            };
        }

        public async Task<ChequeOperationResultDto> EditChequeAsync(EditOutgoingChequeDto dto)
        {
            if (dto == null || dto.OutgoingChequeId <= 0)
                return Fail("بيانات الشيك الصادر غير صالحة.");
            if (string.IsNullOrWhiteSpace(dto.ChequeNumber))
                return Fail("يرجى إدخال رقم الشيك.");
            if (dto.DueDate == default)
                return Fail("يرجى تحديد تاريخ الاستحقاق.");
            if (dto.BankAccountId <= 0)
                return Fail("يرجى تحديد الحساب البنكي المسحوب عليه.");

            var strategy = _context.Database.CreateExecutionStrategy();
            return await strategy.ExecuteAsync(async () =>
            {
                using var transaction = await _context.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
                try
                {
                    var cheque = await LockChequeAsync(dto.OutgoingChequeId);
                    if (cheque == null)
                        return Fail("الشيك غير موجود.");

                    if (_currentUser.BranchId > 0 && cheque.BranchId != _currentUser.BranchId)
                        return Fail("غير مصرح لك بتعديل شيك تابع لفرع آخر.");

                    if (cheque.Status != OutgoingChequeStatus.Issued)
                        return Fail($"لا يمكن تعديل شيك حالته الحالية ({GetStatusTextAr(cheque.Status)}).");

                    if (cheque.ClearanceJournalEntryId.HasValue || cheque.ReturnJournalEntryId.HasValue)
                        return Fail("لا يمكن تعديل شيك تمت عليه عمليات صرف أو ارتجاع.");

                    var fy = await _context.FiscalYears.AsNoTracking().FirstOrDefaultAsync(f => f.Id == cheque.FiscalYearId);
                    if (fy == null || fy.IsClosed)
                        return Fail("لا يمكن تعديل شيك في سنة مالية مغلقة.");

                    var bankAcc = await _context.GLAccounts.AsNoTracking()
                        .FirstOrDefaultAsync(a => a.Id == dto.BankAccountId && a.IsActive && !a.IsGroup);
                    if (bankAcc == null)
                        return Fail("الحساب البنكي المحدد غير موجود أو غير نشط.");
                    if (bankAcc.BranchId.HasValue && bankAcc.BranchId.Value != cheque.BranchId)
                        return Fail($"الحساب البنكي ({bankAcc.Code}) مخصص لفرع آخر.");

                    var userAccountPerms = await _context.AccountPermissions.AsNoTracking()
                        .Where(p => p.UserId == _currentUser.UserId)
                        .ToListAsync();
                    if (userAccountPerms.Any() && !userAccountPerms.Any(p => p.AccountId == bankAcc.Id && p.CanPost))
                        return Fail($"ليس لديك صلاحية الترحيل على الحساب البنكي ({bankAcc.Code}).");

                    string chqNum = dto.ChequeNumber.Trim();
                    bool dup = await _context.OutgoingCheques.AsNoTracking()
                        .AnyAsync(c => c.Id != cheque.Id
                            && c.BranchId == cheque.BranchId
                            && c.Status != OutgoingChequeStatus.Cancelled
                            && c.BankAccountId == dto.BankAccountId
                            && c.ChequeNumber == chqNum);
                    if (dup)
                        return Fail($"الشيك الصادر رقم ({chqNum}) مسجل مسبقاً على نفس الحساب البنكي في هذا الفرع.");

                    var oldValues = new
                    {
                        cheque.ChequeNumber,
                        cheque.ChequeDate,
                        cheque.DueDate,
                        cheque.BankId,
                        cheque.BankAccountId,
                        cheque.NotesPayableAccountId,
                        cheque.BankName,
                        cheque.PayeeName,
                        cheque.AmountForeign,
                        cheque.Notes
                    };

                    bool changeAmount = dto.AmountForeign.HasValue
                        && Math.Round(dto.AmountForeign.Value, 4) != cheque.AmountForeign;
                    bool changeNotesPayableAccount = dto.NotesPayableAccountId.HasValue
                        && dto.NotesPayableAccountId.Value > 0
                        && dto.NotesPayableAccountId.Value != cheque.NotesPayableAccountId;

                    if (dto.AmountForeign.HasValue && Math.Round(dto.AmountForeign.Value, 4) <= 0)
                        return Fail("قيمة الشيك يجب أن تكون أكبر من الصفر.");

                    OutgoingChequeIssue? issue = null;
                    if (changeAmount || changeNotesPayableAccount)
                    {
                        issue = await _context.OutgoingChequeIssues
                            .FirstOrDefaultAsync(i => i.Id == cheque.OutgoingChequeIssueId);
                        if (issue == null)
                            return Fail("حركة إصدار الشيكات المرتبطة غير موجودة.");

                        var (isPeriodAllowed, periodError) = await _fiscalPeriodService.ValidateDatePeriodAsync(issue.IssueDate);
                        if (!isPeriodAllowed)
                            return Fail(periodError ?? "الفترة المالية لحركة الإصدار مغلقة.");
                    }

                    GLAccount? newNotesPayableAcc = null;
                    if (changeNotesPayableAccount && issue != null)
                    {
                        newNotesPayableAcc = await _context.GLAccounts.AsNoTracking()
                            .FirstOrDefaultAsync(a => a.Id == dto.NotesPayableAccountId!.Value && a.IsActive && !a.IsGroup);
                        if (newNotesPayableAcc == null)
                            return Fail("حساب أوراق الدفع المحدد غير موجود أو غير نشط.");
                        if (newNotesPayableAcc.BranchId.HasValue && cheque.BranchId > 0 && newNotesPayableAcc.BranchId.Value != cheque.BranchId)
                            return Fail("حساب أوراق الدفع المحدد مخصص لفرع آخر.");
                        bool isBlocked = await _context.AccountPermissions.AsNoTracking()
                            .AnyAsync(p => p.UserId == _currentUser.UserId && p.AccountId == newNotesPayableAcc.Id && !p.CanPost);
                        if (isBlocked)
                            return Fail("غير مصرح لك بالترحيل على حساب أوراق الدفع المحدد.");

                        bool anySiblingOperated = await _context.OutgoingCheques.AsNoTracking()
                            .AnyAsync(c => c.OutgoingChequeIssueId == issue.Id
                                && c.Id != cheque.Id
                                && c.Status != OutgoingChequeStatus.Cancelled
                                && c.Status != OutgoingChequeStatus.Issued);
                        if (anySiblingOperated)
                            return Fail("لا يمكن تغيير حساب أوراق الدفع لأن حركة الإصدار تحتوي على شيكات تم صرفها أو إرجاعها بالفعل.");

                        issue.NotesPayableAccountId = newNotesPayableAcc.Id;
                        issue.UpdatedAt = DateTime.UtcNow;
                        issue.UpdatedByUserId = _currentUser.UserId;

                        var siblings = await _context.OutgoingCheques
                            .Where(c => c.OutgoingChequeIssueId == issue.Id && c.Id != cheque.Id && c.Status != OutgoingChequeStatus.Cancelled)
                            .ToListAsync();
                        foreach (var sib in siblings)
                        {
                            sib.NotesPayableAccountId = newNotesPayableAcc.Id;
                            sib.UpdatedAt = DateTime.UtcNow;
                            sib.UpdatedByUserId = _currentUser.UserId;
                        }
                        cheque.NotesPayableAccountId = newNotesPayableAcc.Id;
                    }

                    if (changeAmount && issue != null)
                    {
                        decimal newAmtForeign = Math.Round(dto.AmountForeign!.Value, 4);
                        decimal newAmtLocal = Math.Round(newAmtForeign * cheque.ExchangeRate, 4);
                        cheque.AmountForeign = newAmtForeign;
                        cheque.AmountLocal = newAmtLocal;

                        var otherSumForeign = await _context.OutgoingCheques
                            .Where(c => c.OutgoingChequeIssueId == issue.Id && c.Id != cheque.Id && c.Status != OutgoingChequeStatus.Cancelled)
                            .SumAsync(c => c.AmountForeign);
                        var otherSumLocal = await _context.OutgoingCheques
                            .Where(c => c.OutgoingChequeIssueId == issue.Id && c.Id != cheque.Id && c.Status != OutgoingChequeStatus.Cancelled)
                            .SumAsync(c => c.AmountLocal);

                        issue.TotalAmountForeign = Math.Round(otherSumForeign + newAmtForeign, 4);
                        issue.TotalAmountLocal = Math.Round(otherSumLocal + newAmtLocal, 4);
                        issue.UpdatedAt = DateTime.UtcNow;
                        issue.UpdatedByUserId = _currentUser.UserId;
                    }

                    if ((changeAmount || changeNotesPayableAccount) && issue != null && issue.JournalEntryHeaderId.HasValue)
                    {
                        var jv = await _context.JournalEntryHeaders
                            .Include(j => j.Lines)
                            .FirstOrDefaultAsync(j => j.Id == issue.JournalEntryHeaderId.Value);
                        if (jv != null)
                        {
                            jv.TotalDebitLocal = issue.TotalAmountLocal;
                            jv.TotalCreditLocal = issue.TotalAmountLocal;

                            int effectiveNpAccountId = newNotesPayableAcc?.Id ?? issue.NotesPayableAccountId;
                            int? npCurrencyId = newNotesPayableAcc?.CurrencyId;
                            if (newNotesPayableAcc == null)
                            {
                                var npAcc = await _context.GLAccounts.AsNoTracking().FirstOrDefaultAsync(a => a.Id == effectiveNpAccountId);
                                npCurrencyId = npAcc?.CurrencyId;
                            }
                            bool npUsesBase = false;
                            if (npCurrencyId.HasValue && npCurrencyId.Value != issue.CurrencyId)
                            {
                                var npCurr = await _context.Currencies.AsNoTracking().FirstOrDefaultAsync(c => c.Id == npCurrencyId.Value);
                                npUsesBase = npCurr != null && npCurr.IsBaseCurrency;
                            }

                            foreach (var line in jv.Lines)
                            {
                                if (line.DebitLocal > 0)
                                {
                                    line.DebitForeign = issue.TotalAmountForeign;
                                    line.DebitLocal = issue.TotalAmountLocal;
                                }
                                else if (line.CreditLocal > 0)
                                {
                                    line.AccountId = effectiveNpAccountId;
                                    line.CurrencyId = npUsesBase ? npCurrencyId!.Value : issue.CurrencyId;
                                    line.ExchangeRate = npUsesBase ? 1.000000m : issue.ExchangeRate;
                                    line.CreditForeign = npUsesBase ? issue.TotalAmountLocal : issue.TotalAmountForeign;
                                    line.CreditLocal = issue.TotalAmountLocal;
                                }
                            }
                            await _validationService.ValidateAsync(jv, _currentUser.UserId, isManualAction: false);
                        }
                    }

                    cheque.ChequeNumber = chqNum;
                    cheque.ChequeDate = dto.ChequeDate?.Date;
                    cheque.DueDate = dto.DueDate.Date;
                    cheque.BankId = dto.BankId.HasValue && dto.BankId.Value > 0 ? dto.BankId.Value : null;
                    cheque.BankAccountId = dto.BankAccountId;
                    cheque.BankName = string.IsNullOrWhiteSpace(dto.BankName) ? bankAcc.LocalizedName : dto.BankName.Trim();
                    cheque.PayeeName = string.IsNullOrWhiteSpace(dto.PayeeName) ? cheque.PayeeName : dto.PayeeName.Trim();
                    cheque.Notes = dto.Notes?.Trim();
                    cheque.UpdatedAt = DateTime.UtcNow;
                    cheque.UpdatedByUserId = _currentUser.UserId;

                    await _context.SaveChangesAsync();

                    await _audit.LogUpdateAsync(SC_Code, SC_Name, SC_Module, "OutgoingCheque", cheque.Id.ToString(), oldValues, new
                    {
                        cheque.ChequeNumber,
                        cheque.ChequeDate,
                        cheque.DueDate,
                        cheque.BankId,
                        cheque.BankAccountId,
                        cheque.NotesPayableAccountId,
                        cheque.BankName,
                        cheque.PayeeName,
                        cheque.AmountForeign,
                        cheque.Notes
                    });

                    await transaction.CommitAsync();
                    return new ChequeOperationResultDto
                    {
                        Success = true,
                        Message = $"تم تعديل بيانات الشيك الصادر رقم ({cheque.ChequeNumber}) بنجاح.",
                        OperationId = cheque.Id,
                        OperationNumber = cheque.ChequeNumber
                    };
                }
                catch (Exception ex)
                {
                    await transaction.RollbackAsync();
                    return Fail($"حدث خطأ أثناء تعديل الشيك الصادر: {ex.Message}");
                }
            });
        }

        private async Task<OutgoingCheque?> LockChequeAsync(int id)
        {
            if (_context.Database.IsSqlServer())
            {
                return await _context.OutgoingCheques
                    .FromSqlRaw("SELECT * FROM OutgoingCheques WITH (UPDLOCK, ROWLOCK) WHERE Id = {0}", id)
                    .FirstOrDefaultAsync();
            }
            return await _context.OutgoingCheques.FirstOrDefaultAsync(c => c.Id == id);
        }

        private async Task<GLAccount?> ResolveNotesPayableAccountAsync()
        {
            var setting = await _context.SystemSettings.AsNoTracking().FirstOrDefaultAsync(s => s.SettingKey == "Cheques.NotesPayableAccountCode");
            string code = !string.IsNullOrWhiteSpace(setting?.SettingValue) ? setting.SettingValue : "210103";
            return await _context.GLAccounts.IgnoreQueryFilters().AsNoTracking()
                .FirstOrDefaultAsync(a => a.Code == code && a.IsActive && !a.IsGroup);
        }

        private static ChequeOperationResultDto Fail(string message) => new() { Success = false, Message = message };

        public static string GetStatusTextAr(OutgoingChequeStatus status) => status switch
        {
            OutgoingChequeStatus.Issued => "صادر للمورد",
            OutgoingChequeStatus.Cleared => "مصروف من البنك",
            OutgoingChequeStatus.Returned => "مرتجع",
            OutgoingChequeStatus.Cancelled => "ملغي",
            _ => "-"
        };
    }
}
