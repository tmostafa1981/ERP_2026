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
        Task<List<ChequeListItemDto>> GetCollectibleChequesAsync();
        Task<ChequeOperationResultDto> DepositChequesAsync(CreateChequeDepositDto dto);
        Task<ChequeOperationResultDto> CollectChequeAsync(CreateChequeCollectionDto dto);
        Task<ChequeOperationResultDto> ReturnChequeAsync(CreateChequeReturnDto dto);
        Task<ChequeOperationResultDto> CancelChequeAsync(int chequeId, string reason);
    }
}
