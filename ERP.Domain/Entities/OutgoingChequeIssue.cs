using System;
using System.Collections.Generic;
using ERP.Domain.Interfaces;

namespace ERP.Domain.Entities
{
    /// <summary>
    /// حركة إصدار شيكات صادرة للموردين (أوراق الدفع)
    /// </summary>
    public class OutgoingChequeIssue : IAuditableEntity, IMustHaveBranch, IConcurrencyAware
    {
        public int Id { get; set; }
        public byte[] RowVersion { get; set; } = Array.Empty<byte>();

        public int BranchId { get; set; }
        public int FiscalYearId { get; set; }

        public string IssueNumber { get; set; } = string.Empty;
        public DateTime IssueDate { get; set; } = DateTime.UtcNow.Date;

        public int VendorId { get; set; }
        public int VendorAccountId { get; set; }
        public int NotesPayableAccountId { get; set; }

        public int CurrencyId { get; set; }
        public decimal ExchangeRate { get; set; } = 1.000000m;
        public decimal TotalAmountForeign { get; set; }
        public decimal TotalAmountLocal { get; set; }

        public string? Notes { get; set; }
        public string? AttachmentPath { get; set; }
        public int? JournalEntryHeaderId { get; set; }

        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
        public string? CreatedByUserId { get; set; }
        public DateTime? UpdatedAt { get; set; }
        public string? UpdatedByUserId { get; set; }

        public Branch? Branch { get; set; }
        public FiscalYear? FiscalYear { get; set; }
        public Vendor? Vendor { get; set; }
        public GLAccount? VendorAccount { get; set; }
        public GLAccount? NotesPayableAccount { get; set; }
        public Currency? Currency { get; set; }
        public JournalEntryHeader? JournalEntryHeader { get; set; }

        public ICollection<OutgoingCheque> Cheques { get; set; } = new List<OutgoingCheque>();
    }
}
