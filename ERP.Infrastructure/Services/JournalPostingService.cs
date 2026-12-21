using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using ERP.Application.Interfaces;
using ERP.Domain.Entities;
using ERP.Domain.Enums;
using ERP.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace ERP.Infrastructure.Services
{
    public class JournalPostingService : IJournalPostingService
    {
        private readonly ErpDbContext _context;
        private readonly IFiscalPeriodService _fiscalPeriodService;
        private readonly IJournalEntryValidationService _validationService;
        private readonly ICodeSequenceService _codeSequenceService;

        public JournalPostingService(
            ErpDbContext context,
            IFiscalPeriodService fiscalPeriodService,
            IJournalEntryValidationService validationService,
            ICodeSequenceService codeSequenceService)
        {
            _context = context;
            _fiscalPeriodService = fiscalPeriodService;
            _validationService = validationService;
            _codeSequenceService = codeSequenceService;
        }

        public async Task<(bool Success, string Message, JournalEntryHeader? Entry)> PostJournalEntryAsync(
            JournalEntryHeader entry,
            string? userId,
            bool isManualAction = false,
            CancellationToken cancellationToken = default)
        {
            if (entry == null)
                return (false, "بيانات القيد غير صالحة.", null);

            var (isPeriodAllowed, periodError) = await _fiscalPeriodService.ValidateDatePeriodAsync(entry.EntryDate);
            if (!isPeriodAllowed)
                return (false, periodError ?? "الفترة المحاسبية مغلقة.", null);

            if (entry.Lines != null && entry.Lines.Count > 0)
            {
                entry.TotalDebitLocal = Math.Round(entry.Lines.Sum(l => l.DebitLocal), 4, MidpointRounding.AwayFromZero);
                entry.TotalCreditLocal = Math.Round(entry.Lines.Sum(l => l.CreditLocal), 4, MidpointRounding.AwayFromZero);
            }

            try
            {
                await _validationService.ValidateAsync(entry, userId, isManualAction);
            }
            catch (Exception ex)
            {
                return (false, ex.Message, null);
            }

            var fy = await _context.FiscalYears.AsNoTracking().FirstOrDefaultAsync(f => f.Id == entry.FiscalYearId, cancellationToken);
            string fyYear = fy?.Year ?? DateTime.UtcNow.Year.ToString();
            string prefix = $"JV-{entry.BranchId}-{fyYear}-";

            var entryLock = UniversalDocumentService.GetBranchJournalLock(entry.BranchId);
            const int maxRetries = 5;

            for (int attempt = 1; attempt <= maxRetries; attempt++)
            {
                await entryLock.WaitAsync(cancellationToken);
                try
                {
                    var strategy = _context.Database.CreateExecutionStrategy();
                    await strategy.ExecuteAsync(async () =>
                    {
                        bool ownsTransaction = _context.Database.IsRelational() && _context.Database.CurrentTransaction == null;
                        await using var transaction = ownsTransaction
                            ? await _context.Database.BeginTransactionAsync(System.Data.IsolationLevel.ReadCommitted, cancellationToken)
                            : null;

                        try
                        {
                            if (entry.SourceDocumentType == SourceDocumentType.ManualJV || string.IsNullOrWhiteSpace(entry.EntryNumber) || attempt > 1)
                            {
                                var recentNumbers = await _context.JournalEntryHeaders
                                    .IgnoreQueryFilters()
                                    .AsNoTracking()
                                    .Where(h => h.BranchId == entry.BranchId && h.FiscalYearId == entry.FiscalYearId && h.EntryNumber.StartsWith(prefix))
                                    .OrderByDescending(h => h.Id)
                                    .Select(h => h.EntryNumber)
                                    .Take(200)
                                    .ToListAsync(cancellationToken);

                                long maxNum = 0;
                                foreach (var num in recentNumbers)
                                {
                                    if (num.Length > prefix.Length && long.TryParse(num.Substring(prefix.Length), out long parsed) && parsed > maxNum)
                                        maxNum = parsed;
                                }

                                var seqCode = await _codeSequenceService.GetNextFormattedNumberAsync(
                                    sequenceKey: $"JV_{entry.FiscalYearId}",
                                    branchId: entry.BranchId,
                                    prefix: prefix,
                                    paddingLength: 5,
                                    seedFloor: maxNum,
                                    existsCheck: code => _context.JournalEntryHeaders
                                        .IgnoreQueryFilters()
                                        .AsNoTracking()
                                        .AnyAsync(h => h.BranchId == entry.BranchId && h.EntryNumber == code, cancellationToken));

                                if (!string.IsNullOrWhiteSpace(seqCode))
                                {
                                    entry.EntryNumber = seqCode;
                                }
                                else
                                {
                                    long candidate = maxNum + 1;
                                    string candidateCode = $"{prefix}{candidate:D5}";
                                    while (await _context.JournalEntryHeaders.IgnoreQueryFilters().AsNoTracking()
                                               .AnyAsync(h => h.BranchId == entry.BranchId && h.EntryNumber == candidateCode, cancellationToken))
                                    {
                                        candidate++;
                                        candidateCode = $"{prefix}{candidate:D5}";
                                    }
                                    entry.EntryNumber = candidateCode;
                                }
                            }

                            entry.Status = JournalEntryStatus.Posted;
                            if (!entry.PostedAt.HasValue)
                                entry.PostedAt = DateTime.UtcNow;
                            if (string.IsNullOrEmpty(entry.PostedByUserId))
                                entry.PostedByUserId = userId;

                            if (_context.Entry(entry).State == EntityState.Detached)
                            {
                                _context.JournalEntryHeaders.Add(entry);
                            }

                            await _context.SaveChangesAsync(cancellationToken);
                            if (transaction != null)
                                await transaction.CommitAsync(cancellationToken);
                        }
                        catch
                        {
                            if (transaction != null)
                                await transaction.RollbackAsync(cancellationToken);
                            throw;
                        }
                    });

                    return (true, "تم ترحيل القيد المحاسبي بنجاح.", entry);
                }
                catch (DbUpdateException) when (attempt < maxRetries)
                {
                    _context.Entry(entry).State = EntityState.Detached;
                    if (entry.Lines != null)
                    {
                        foreach (var line in entry.Lines)
                        {
                            line.Id = 0;
                            _context.Entry(line).State = EntityState.Detached;
                        }
                    }
                    entry.Id = 0;
                    await Task.Delay(50 * attempt, cancellationToken);
                }
                catch (Exception ex)
                {
                    return (false, "حدث خطأ أثناء ترحيل القيد: " + ex.Message, null);
                }
                finally
                {
                    entryLock.Release();
                }
            }

            return (false, "تعذر حفظ القيد بعد عدة محاولات متزامنة.", null);
        }
    }
}
