using System;
using ERP.Domain.Enums;
using ERP.Domain.Interfaces;

namespace ERP.Domain.Entities
{
    public class ChequeHistory : IAuditableEntity
    {
        public int Id { get; set; }
        public int ChequeId { get; set; }
        public int BranchId { get; set; }

        public DateTime OperationDate { get; set; } = DateTime.UtcNow;
        public ChequeOperationType OperationType { get; set; }

        public ChequeStatus OldStatus { get; set; }
        public ChequeStatus NewStatus { get; set; }

        public decimal AmountForeign { get; set; }
        public decimal AmountLocal { get; set; }

        public string? ReferenceType { get; set; }
        public int? ReferenceId { get; set; }
        public string? ReferenceNumber { get; set; }

        public int? JournalEntryHeaderId { get; set; }
        public int? AccountId { get; set; }

        public string? Notes { get; set; }
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
        public string? CreatedByUserId { get; set; }

        public Cheque? Cheque { get; set; }
        public GLAccount? Account { get; set; }
        public JournalEntryHeader? JournalEntryHeader { get; set; }
    }
}
