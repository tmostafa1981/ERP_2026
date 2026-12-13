using System.Threading.Tasks;
using ERP.Application.DTOs;

namespace ERP.Application.Interfaces
{
    public interface IOutgoingChequeService
    {
        Task<OutgoingChequePagedResultDto> GetPagedAsync(OutgoingChequeFilterDto filter);
        Task<OutgoingChequeIssueDetailsDto?> GetIssueDetailsAsync(int issueId);
        Task<ChequeOperationResultDto> IssueChequesAsync(CreateOutgoingChequeIssueDto dto);
        Task<ChequeOperationResultDto> ClearChequeAsync(ClearOutgoingChequeDto dto);
        Task<ChequeOperationResultDto> ReturnChequeAsync(ReturnOutgoingChequeDto dto);
        Task<ChequeOperationResultDto> CancelChequeAsync(int outgoingChequeId, string reason);
        Task<OutgoingChequeEditDto?> GetChequeForEditAsync(int outgoingChequeId);
        Task<ChequeOperationResultDto> EditChequeAsync(EditOutgoingChequeDto dto);
    }
}
