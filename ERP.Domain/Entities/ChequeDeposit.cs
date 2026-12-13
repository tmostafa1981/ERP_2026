using System;
using System.Collections.Generic;
using ERP.Domain.Interfaces;

namespace ERP.Domain.Entities
{
    public class ChequeDeposit : IAuditableEntity, IMustHaveBranch, IConcurrencyAware
    {
        public int Id { get; set; }
        public byte[] RowVersion { get; set; } = Array.Empty<byte>();

        public int BranchId { get; set; }
        public int FiscalYearId { get; set; }

        public string DepositNumber { get; set; } = string.Empty;
        public DateTime DepositDate { get; set; } = DateTime.UtcNow.Date;

        public int? BankId { get; set; }
        public int BankAccountId { get; set; }
        public int? UnderCollectionAccountId { get; set; }

        public decimal TotalAmountForeign { get; set; }
        public decimal TotalAmountLocal { get; set; }

        public string? DepositSlipNumber { get; set; }
        public string? Notes { get; set; }
        public string? AttachmentPath { get; set; }
        public int? JournalEntryHeaderId { get; set; }

        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
        public string? CreatedByUserId { get; set; }
        public DateTime? UpdatedAt { get; set; }

        public Branch? Branch { get; set; }
        public FiscalYear? FiscalYear { get; set; }
        public Bank? Bank { get; set; }
        public GLAccount? BankAccount { get; set; }
        public GLAccount? UnderCollectionAccount { get; set; }
        public JournalEntryHeader? JournalEntryHeader { get; set; }
        public ICollection<ChequeDepositLine> Lines { get; set; } = new List<ChequeDepositLine>();
    }
}
