using System.Threading;
using System.Threading.Tasks;
using ERP.Application.DTOs;

namespace ERP.Application.Interfaces
{
    public interface ITransactionNavigationService
    {
        /// <summary>
        /// Computes server-side Keyset navigation targets (First, Previous, Next, Last)
        /// for a single transaction screen without loading the full document list.
        /// </summary>
        Task<TransactionNavigationStateDto> GetNavigationStateAsync(
            TransactionNavigationRequestDto request,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// Searches directly by document/voucher/entry number within the user's authorized
        /// branch, company, fiscal year, and transaction type scope.
        /// </summary>
        Task<TransactionSearchResultDto> SearchByNumberAsync(
            TransactionEntityKind entityKind,
            string documentNumber,
            int? transactionTypeId = null,
            int? voucherType = null,
            int? fiscalYearId = null,
            string mode = "Details",
            CancellationToken cancellationToken = default);
    }
}
