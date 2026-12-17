using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using ERP.Application.DTOs.Printing;

namespace ERP.Application.Interfaces
{
    public interface IPrintTemplateService
    {
        /// <summary>Returns the catalog of known ERP reports and documents filtered by current user's financial field permissions.</summary>
        IReadOnlyList<ReportDefinitionDto> GetReportCatalog(int? transactionTypeId = null);

        /// <summary>Returns authorized Print Profiles for the current user.</summary>
        Task<List<PrintProfileDto>> GetAuthorizedProfilesAsync(CancellationToken ct = default);

        /// <summary>Returns actual active TransactionTypes from the database for template assignment.</summary>
        Task<List<TransactionTypeOptionDto>> GetTransactionTypesAsync(CancellationToken ct = default);

        /// <summary>Returns the valid, permission-filtered column catalog for a specific DocumentType/TransactionType/ReportType/Profile scope.</summary>
        Task<List<PrintColumnConfigDto>> GetColumnsForScopeAsync(
            string reportKey,
            string? documentType = null,
            int? transactionTypeId = null,
            string? documentSubType = null,
            string? reportType = null,
            int? printProfileId = null,
            CancellationToken ct = default);

        /// <summary>Lists templates accessible in the current user's company/branch scope.</summary>
        Task<List<PrintTemplateListItemDto>> GetAllAsync(
            string? reportKey = null,
            int? transactionTypeId = null,
            int? printProfileId = null,
            CancellationToken ct = default);

        /// <summary>Gets a single template by ID if accessible in current company/branch scope.</summary>
        Task<PrintTemplateDetailDto?> GetByIdAsync(int id, CancellationToken ct = default);

        /// <summary>
        /// Deterministic template resolution by DocumentType/TransactionTypeId/DocumentSubType or ReportType + PrintProfileId,
        /// validating document/branch authorization and filtering restricted financial fields server-side.
        /// </summary>
        Task<ResolvePrintTemplatesResponseDto> ResolveForReportAsync(
            string reportKey,
            int? templateId = null,
            int? documentId = null,
            int? transactionTypeId = null,
            string? documentType = null,
            string? documentSubType = null,
            string? reportType = null,
            int? printProfileId = null,
            CancellationToken ct = default);

        /// <summary>Creates or updates a print template with strict scope ownership, sanitization, DefaultScopeKey uniqueness, and RowVersion checks.</summary>
        Task<(bool Success, string Message, int Id, string? RowVersionBase64)> SaveAsync(SavePrintTemplateRequestDto request, CancellationToken ct = default);

        /// <summary>Marks an active template as default for its exact scope (enforcing scope ownership and preventing duplicates).</summary>
        Task<(bool Success, string Message)> SetDefaultAsync(int id, CancellationToken ct = default);

        /// <summary>Approves a print template and records AuditAction.Approve.</summary>
        Task<(bool Success, string Message, string? RowVersionBase64)> ApproveAsync(int id, string? rowVersionBase64, CancellationToken ct = default);

        /// <summary>Duplicates an existing template under a new name within the user's authorized scope.</summary>
        Task<(bool Success, string Message, int NewId)> CloneAsync(int id, string? newNameAr = null, CancellationToken ct = default);

        /// <summary>Archives (deactivates) a template instead of physically deleting it (enforcing scope ownership).</summary>
        Task<(bool Success, string Message)> DeleteAsync(int id, CancellationToken ct = default);

        /// <summary>Records a print or reprint audit event via IAuditService.</summary>
        Task LogPrintAsync(string reportKey, int? templateId = null, int? documentId = null, bool isReprint = false, CancellationToken ct = default);
    }
}
