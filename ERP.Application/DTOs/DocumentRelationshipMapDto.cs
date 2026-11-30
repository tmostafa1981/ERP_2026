using System;
using System.Collections.Generic;
using ERP.Domain.Enums;

namespace ERP.Application.DTOs
{
    public class DocumentRelationshipMapDto
    {
        public int RootDocumentId { get; set; }
        public string RootDocumentNumber { get; set; } = string.Empty;
        public string? PartyType { get; set; }
        public string? PartyCode { get; set; }
        public string? PartyName { get; set; }
        public List<DocumentRelationshipNodeDto> Nodes { get; set; } = new();
        public List<DocumentRelationshipEdgeDto> Edges { get; set; } = new();
    }

    public class DocumentRelationshipNodeDto
    {
        public int DocumentId { get; set; }
        public string DocumentNumber { get; set; } = string.Empty;
        public DateTime DocumentDate { get; set; }
        public string TransactionTypeName { get; set; } = string.Empty;
        public string TransactionTypeCode { get; set; } = string.Empty;
        public TransactionModule Module { get; set; }
        public DocumentBaseNature BaseNature { get; set; }
        public DocumentStatus Status { get; set; }
        public DocumentConversionStatus ConversionStatus { get; set; }
        public decimal TotalAmountNet { get; set; }
        public string CurrencyCode { get; set; } = "EGP";
        public int? JournalEntryId { get; set; }
        public string? JournalEntryNumber { get; set; }
        public int StageColumn { get; set; }
        public bool IsCurrent { get; set; }
        public bool CanView { get; set; }
        public string? CustomUrl { get; set; }
    }

    public class DocumentRelationshipEdgeDto
    {
        public int SourceDocumentId { get; set; }
        public int TargetDocumentId { get; set; }
        public DateTime ConversionDate { get; set; }
        public string? Notes { get; set; }
    }
}
