using System.Collections.Generic;
using System.Threading.Tasks;
using ERP.Application.DTOs;

namespace ERP.Application.Interfaces
{
    public interface IChequeService
    {
        Task<ChequePagedResultDto> GetPagedChequesAsync(ChequeListFilterDto filter);
        Task<ChequeDetailsDto?> GetChequeDetailsAsync(int id);
        Task<List<ChequeListItemDto>> GetDepositableChequesAsync();
        Task<List<ChequeListItemDto>> GetCollectibleChequesAsync(ChequeListFilterDto? filter = null);
        Task<ChequeOperationResultDto> DepositChequesAsync(CreateChequeDepositDto dto);
        Task<ChequeOperationResultDto> CollectChequeAsync(CreateChequeCollectionDto dto);
        Task<BatchChequeCollectionResultDto> BatchCollectChequesAsync(BatchCollectChequesDto dto);
        Task<ChequeOperationResultDto> ReturnChequeAsync(CreateChequeReturnDto dto);
        Task<ChequeOperationResultDto> CancelChequeAsync(int chequeId, string reason);
        Task<ChequeOperationResultDto> ReceiveIncomingChequesAsync(CreateIncomingChequeReceiptDto dto);
        Task<IncomingChequeReceiptDetailsDto?> GetIncomingReceiptDetailsAsync(int receiptId);
        Task<ChequeOperationResultDto> EditChequeAsync(EditChequeDto dto);
        Task<ChequeOperationResultDto> CancelIncomingReceiptAsync(int receiptId, string reason);
        Task<ChequeOperationResultDto> DeleteChequeAsync(int chequeId);
        Task<ChequeOperationResultDto> DeleteIncomingReceiptAsync(int receiptId);
    }
}
