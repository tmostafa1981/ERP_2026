using System;
using ERP.Domain.Interfaces;

namespace ERP.Domain.Entities
{
    public class ChequeReturn : IAuditableEntity, IMustHaveBranch, IConcurrencyAware
    {
        public int Id { get; set; }
        public byte[] RowVersion { get; set; } = Array.Empty<byte>();

        public int BranchId { get; set; }
        public int FiscalYearId { get; set; }

        public string ReturnNumber { get; set; } = string.Empty;
        public DateTime ReturnDate { get; set; } = DateTime.UtcNow.Date;

        public int ChequeId { get; set; }
        public int? ChequeCollectionId { get; set; }
        public int? BankId { get; set; }
        public string ReturnReason { get; set; } = string.Empty;

        public int CurrencyId { get; set; }
        public decimal ExchangeRate { get; set; } = 1.000000m;
        public decimal AmountForeign { get; set; }
        public decimal AmountLocal { get; set; }

        public decimal BankFeeAmountForeign { get; set; }
        public decimal BankFeeAmountLocal { get; set; }
        public int? BankFeeAccountId { get; set; }

        public bool ReopenChequeBalance { get; set; } = true;
        public string? Notes { get; set; }
        public string? AttachmentPath { get; set; }
        public int? JournalEntryHeaderId { get; set; }

        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
        public string? CreatedByUserId { get; set; }
        public DateTime? UpdatedAt { get; set; }

        public Branch? Branch { get; set; }
        public FiscalYear? FiscalYear { get; set; }
        public Cheque? Cheque { get; set; }
        public ChequeCollection? ChequeCollection { get; set; }
        public Bank? Bank { get; set; }
        public GLAccount? BankFeeAccount { get; set; }
        public Currency? Currency { get; set; }
        public JournalEntryHeader? JournalEntryHeader { get; set; }
    }
}
