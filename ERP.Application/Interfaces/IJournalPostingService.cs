using System.Threading;
using System.Threading.Tasks;
using ERP.Domain.Entities;

namespace ERP.Application.Interfaces
{
    /// <summary>
    /// Unified entry point for validating, atomically numbering, and transactionally posting
    /// journal entries from controllers and services.
    /// </summary>
    public interface IJournalPostingService
    {
        Task<(bool Success, string Message, JournalEntryHeader? Entry)> PostJournalEntryAsync(
            JournalEntryHeader entry,
            string? userId,
            bool isManualAction = false,
            CancellationToken cancellationToken = default);
    }
}
