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

        private const string SC_Code = "CHEQUE_MGMT";
        private const string SC_Name = "Cheques";
        private const string SC_Module = "Cash";

        public ChequeService(
            ErpDbContext context,
            ICurrentUserContext currentUser,
            IAuditService audit,
            ICodeSequenceService codeSequence,
            IFiscalPeriodService fiscalPeriodService,
            IJournalEntryValidationService validationService)
        {
            _context = context;
            _currentUser = currentUser;
            _audit = audit;
            _codeSequence = codeSequence;
            _fiscalPeriodService = fiscalPeriodService;
            _validationService = validationService;
        }

        public async Task<ChequePagedResultDto> GetPagedChequesAsync(ChequeListFilterDto filter)
        {
            var query = _context.Cheques
                .Include(c => c.Customer)
                .Include(c => c.Bank)
                .Include(c => c.Currency)
                .Include(c => c.Branch)
                .Include(c => c.VoucherHeader)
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
                query = query.Where(c => c.VoucherHeader != null && c.VoucherHeader.VoucherNumber.Contains(vn));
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
                    DrawerName = c.DrawerName,
                    ChequeDate = c.ChequeDate,
                    DueDate = c.DueDate,
                    CurrencyCode = c.Currency != null ? c.Currency.Code : "EGP",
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
                    VoucherNumber = c.VoucherHeader != null ? c.VoucherHeader.VoucherNumber : "",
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
                DrawerName = cheque.DrawerName,
                ChequeDate = cheque.ChequeDate,
                DueDate = cheque.DueDate,
                CurrencyId = cheque.CurrencyId,
                CurrencyCode = cheque.Currency?.Code ?? "EGP",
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
                VoucherNumber = cheque.VoucherHeader?.VoucherNumber ?? "",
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
                Status = ChequeStatus.InPortfolio,
                Length = 200
            });
            return result.Data.Where(c => c.RemainingAmountForeign > 0 && c.CollectedAmountForeign == 0).ToList();
        }

        public async Task<List<ChequeListItemDto>> GetCollectibleChequesAsync()
        {
            int branchId = _currentUser.BranchId;
            var query = _context.Cheques
                .Include(c => c.Customer)
                .Include(c => c.Bank)
                .Include(c => c.Currency)
                .Include(c => c.Branch)
                .Include(c => c.VoucherHeader)
                .Include(c => c.DepositBankAccount)
                .AsNoTracking()
                .Where(c => c.RemainingAmountForeign > 0 &&
                            (c.Status == ChequeStatus.InPortfolio ||
                             c.Status == ChequeStatus.Deposited ||
                             c.Status == ChequeStatus.PartiallyCollected));

            if (branchId > 0)
                query = query.Where(c => c.BranchId == branchId);

            return await query
                .OrderBy(c => c.DueDate)
                .Take(200)
                .Select(c => new ChequeListItemDto
                {
                    Id = c.Id,
                    ChequeNumber = c.ChequeNumber,
                    CustomerId = c.CustomerId,
                    CustomerCode = c.Customer != null ? c.Customer.Code : null,
                    CustomerName = c.Customer != null ? c.Customer.LocalizedName : null,
                    BankName = c.Bank != null ? c.Bank.LocalizedName : c.BankName,
                    DrawerName = c.DrawerName,
                    ChequeDate = c.ChequeDate,
                    DueDate = c.DueDate,
                    CurrencyCode = c.Currency != null ? c.Currency.Code : "EGP",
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
                    VoucherNumber = c.VoucherHeader != null ? c.VoucherHeader.VoucherNumber : "",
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
                        if (chq.Status != ChequeStatus.InPortfolio || chq.CurrentDepositId.HasValue || chq.CollectedAmountForeign > 0 || chq.RemainingAmountForeign <= 0)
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
                    var jvLines = new List<JournalEntryLine>();
                    int lineNum = 1;
                    foreach (var chq in cheques.Where(c => c.ReceivedAccountId != underCollectionAccount.Id))
                    {
                        jvLines.Add(new JournalEntryLine
                        {
                            LineNumber = lineNum++,
                            AccountId = underCollectionAccount.Id,
                            SubLedgerType = SubLedgerType.None,
                            CurrencyId = chq.CurrencyId,
                            ExchangeRate = chq.ExchangeRate,
                            DebitForeign = chq.RemainingAmountForeign,
                            DebitLocal = chq.RemainingAmountLocal,
                            CreditForeign = 0,
                            CreditLocal = 0,
                            Description = $"إيداع شيك رقم {chq.ChequeNumber} برسم التحصيل - {bankAccount.LocalizedName}",
                            CreatedAt = DateTime.UtcNow
                        });

                        jvLines.Add(new JournalEntryLine
                        {
                            LineNumber = lineNum++,
                            AccountId = chq.ReceivedAccountId,
                            SubLedgerType = SubLedgerType.None,
                            CurrencyId = chq.CurrencyId,
                            ExchangeRate = chq.ExchangeRate,
                            DebitForeign = 0,
                            DebitLocal = 0,
                            CreditForeign = chq.RemainingAmountForeign,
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

                    var lineIds = cheques.Select(c => c.VoucherLineId).ToList();
                    var voucherLines = await _context.VoucherLines.Where(vl => lineIds.Contains(vl.Id)).ToDictionaryAsync(vl => vl.Id);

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

                        if (voucherLines.TryGetValue(chq.VoucherLineId, out var vl))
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
                        return Fail("غير مصرح لك بتحصيل شيك تابع لفرع آخر.");

                    if (cheque.Status == ChequeStatus.Cancelled || cheque.Status == ChequeStatus.Returned || cheque.Status == ChequeStatus.FullyCollected)
                        return Fail($"لا يمكن تحصيل شيك حالته الحالية ({GetStatusTextAr(cheque.Status)}).");

                    if (dto.AmountForeign > cheque.RemainingAmountForeign)
                        return Fail($"مبلغ التحصيل ({dto.AmountForeign:N2}) يتجاوز المبلغ المتبقي للشيك ({cheque.RemainingAmountForeign:N2}).");

                    bool isFullRemaining = dto.AmountForeign == cheque.RemainingAmountForeign;
                    decimal amountLocal = isFullRemaining
                        ? cheque.RemainingAmountLocal
                        : Math.Round(dto.AmountForeign * cheque.ExchangeRate, 4);

                    int sourceAccountId = cheque.CurrentDepositId.HasValue && underCollectionAccount != null
                        ? underCollectionAccount.Id
                        : cheque.ReceivedAccountId;

                    string collectionNumber = await _codeSequence.GetNextCodeAsync("ChequeCollection", cheque.BranchId);

                    var collection = new ChequeCollection
                    {
                        BranchId = cheque.BranchId,
                        FiscalYearId = activeFy.Id,
                        CollectionNumber = collectionNumber,
                        CollectionDate = dto.CollectionDate.Date,
                        ChequeId = cheque.Id,
                        CollectionMethod = dto.CollectionMethod,
                        TargetAccountId = dto.TargetAccountId,
                        SourceAccountId = sourceAccountId,
                        CurrencyId = cheque.CurrencyId,
                        ExchangeRate = cheque.ExchangeRate,
                        AmountForeign = dto.AmountForeign,
                        AmountLocal = amountLocal,
                        ReturnedAmountForeign = 0m,
                        ReturnedAmountLocal = 0m,
                        Notes = dto.Notes?.Trim(),
                        CreatedAt = DateTime.UtcNow,
                        CreatedByUserId = _currentUser.UserId
                    };

                    _context.ChequeCollections.Add(collection);
                    await _context.SaveChangesAsync();

                    // Handle base-currency restricted TargetAccount for foreign currency cheques
                    bool targetUsesBase = false;
                    if (targetAccount.CurrencyId.HasValue && targetAccount.CurrencyId.Value != cheque.CurrencyId)
                    {
                        var tCurr = await _context.Currencies.AsNoTracking().FirstOrDefaultAsync(c => c.Id == targetAccount.CurrencyId.Value);
                        targetUsesBase = tCurr != null && tCurr.IsBaseCurrency;
                    }
                    int debitCurrencyId = targetUsesBase ? targetAccount.CurrencyId!.Value : cheque.CurrencyId;
                    decimal debitRate = targetUsesBase ? 1.0m : cheque.ExchangeRate;
                    decimal debitForeign = targetUsesBase ? amountLocal : dto.AmountForeign;

                    var jvHeader = new JournalEntryHeader
                    {
                        BranchId = cheque.BranchId,
                        FiscalYearId = activeFy.Id,
                        EntryDate = dto.CollectionDate.Date,
                        EntryNumber = $"JV-{collectionNumber}",
                        Description = $"تحصيل شيك رقم {cheque.ChequeNumber} ({collectionNumber}) إلى {targetAccount.LocalizedName}",
                        ReferenceNumber = collectionNumber,
                        Notes = dto.Notes?.Trim(),
                        Status = JournalEntryStatus.Posted,
                        SourceDocumentType = SourceDocumentType.ChequeCollection,
                        SourceDocumentId = collection.Id,
                        TotalDebitLocal = amountLocal,
                        TotalCreditLocal = amountLocal,
                        PostedAt = DateTime.UtcNow,
                        PostedByUserId = _currentUser.UserId,
                        CreatedAt = DateTime.UtcNow,
                        Lines = new List<JournalEntryLine>
                        {
                            new JournalEntryLine
                            {
                                LineNumber = 1,
                                AccountId = dto.TargetAccountId,
                                SubLedgerType = SubLedgerType.None,
                                CurrencyId = debitCurrencyId,
                                ExchangeRate = debitRate,
                                DebitForeign = debitForeign,
                                DebitLocal = amountLocal,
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
                                CreditForeign = dto.AmountForeign,
                                CreditLocal = amountLocal,
                                Description = $"إقفال شيك رقم {cheque.ChequeNumber} عند التحصيل",
                                CreatedAt = DateTime.UtcNow
                            }
                        }
                    };

                    await _validationService.ValidateAsync(jvHeader, _currentUser.UserId, isManualAction: false);
                    _context.JournalEntryHeaders.Add(jvHeader);
                    await _context.SaveChangesAsync();

                    collection.JournalEntryHeaderId = jvHeader.Id;

                    var oldStatus = cheque.Status;
                    cheque.CollectedAmountForeign += dto.AmountForeign;
                    cheque.CollectedAmountLocal += amountLocal;
                    cheque.RemainingAmountForeign = cheque.OriginalAmountForeign - (cheque.CollectedAmountForeign - cheque.ReturnedAmountForeign);
                    cheque.RemainingAmountLocal = cheque.OriginalAmountLocal - (cheque.CollectedAmountLocal - cheque.ReturnedAmountLocal);
                    cheque.Status = cheque.RemainingAmountForeign <= 0 ? ChequeStatus.FullyCollected : ChequeStatus.PartiallyCollected;
                    cheque.UpdatedAt = DateTime.UtcNow;
                    cheque.UpdatedByUserId = _currentUser.UserId;

                    var vl = await _context.VoucherLines.FirstOrDefaultAsync(l => l.Id == cheque.VoucherLineId);
                    if (vl != null)
                    {
                        vl.ChequeStatus = cheque.Status;
                        vl.UpdatedAt = DateTime.UtcNow;
                    }

                    _context.ChequeHistories.Add(new ChequeHistory
                    {
                        ChequeId = cheque.Id,
                        BranchId = cheque.BranchId,
                        OperationDate = dto.CollectionDate.Date,
                        OperationType = cheque.Status == ChequeStatus.FullyCollected ? ChequeOperationType.FullCollection : ChequeOperationType.PartialCollection,
                        OldStatus = oldStatus,
                        NewStatus = cheque.Status,
                        AmountForeign = dto.AmountForeign,
                        AmountLocal = amountLocal,
                        ReferenceType = "ChequeCollection",
                        ReferenceId = collection.Id,
                        ReferenceNumber = collectionNumber,
                        JournalEntryHeaderId = jvHeader.Id,
                        AccountId = dto.TargetAccountId,
                        Notes = $"تحصيل {(cheque.Status == ChequeStatus.FullyCollected ? "كامل" : "جزئي")} إلى ({targetAccount.Code} - {targetAccount.LocalizedName}) {dto.Notes}".Trim(),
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

                    await transaction.CommitAsync();
                    return new ChequeOperationResultDto
                    {
                        Success = true,
                        Message = $"تم تسجيل عملية التحصيل ({collectionNumber}) بمبلغ {dto.AmountForeign:N2} بنجاح.",
                        OperationId = collection.Id,
                        OperationNumber = collectionNumber,
                        JournalEntryHeaderId = jvHeader.Id
                    };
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
                        if (cheque.Status != ChequeStatus.Deposited && cheque.Status != ChequeStatus.InPortfolio)
                            return Fail("يرجى تحديد عملية التحصيل المراد إرجاعها، أو أن يكون الشيك غير محصل.");

                        returnForeign = returnForeign > 0 ? returnForeign : cheque.RemainingAmountForeign;
                        returnLocal = returnForeign == cheque.RemainingAmountForeign
                            ? cheque.RemainingAmountLocal
                            : Math.Round(returnForeign * cheque.ExchangeRate, 4);

                        if (cheque.CurrentDepositId.HasValue && underCollectionAccount != null && cheque.ReceivedAccountId != underCollectionAccount.Id)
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
                        ReopenChequeBalance = dto.ReopenChequeBalance,
                        Notes = dto.Notes?.Trim(),
                        CreatedAt = DateTime.UtcNow,
                        CreatedByUserId = _currentUser.UserId
                    };

                    _context.ChequeReturns.Add(chequeReturn);
                    await _context.SaveChangesAsync();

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
                    cheque.Status = (dto.ReopenChequeBalance && netCollected > 0)
                        ? ChequeStatus.PartiallyCollected
                        : ChequeStatus.Returned;
                    cheque.UpdatedAt = DateTime.UtcNow;
                    cheque.UpdatedByUserId = _currentUser.UserId;

                    var vl = await _context.VoucherLines.FirstOrDefaultAsync(l => l.Id == cheque.VoucherLineId);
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

        private static ChequeOperationResultDto Fail(string message) =>
            new() { Success = false, Message = message };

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
