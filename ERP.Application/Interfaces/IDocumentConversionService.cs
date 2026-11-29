using System.Collections.Generic;
using System.Threading.Tasks;
using ERP.Application.DTOs;

namespace ERP.Application.Interfaces
{
    public interface IDocumentConversionService
    {
        Task<List<AvailableForConversionDocumentDto>> GetAvailableSourceDocumentsAsync(int targetTransactionTypeId, int branchId, int? partyId = null);
        Task<List<TransactionTypeDto>> GetAllowedTargetTypesAsync(int sourceTransactionTypeId);
        Task<(bool Success, string Message, int? NewDocumentId, string? DocumentNumber)> ConvertDocumentsAsync(ConvertDocumentRequestDto request, string userId, int branchId);
        Task<bool> CanConvertAsync(int sourceTransactionTypeId, int targetTransactionTypeId);
        Task<DocumentRelationshipMapDto?> GetDocumentRelationshipMapAsync(int documentId, string userId, int? allowedBranchId = null, bool hasAllBranches = true);
    }
}
