using System;
using System.Collections.Generic;
using ERP.Domain.Interfaces;

namespace ERP.Domain.Entities
{
    /// <summary>
    /// حركة استلام شيكات واردة مستقلة عن سند القبض
    /// </summary>
    public class IncomingChequeReceipt : IAuditableEntity, IMustHaveBranch, IConcurrencyAware
    {
        public int Id { get; set; }
        public byte[] RowVersion { get; set; } = Array.Empty<byte>();

        public int BranchId { get; set; }
        public int FiscalYearId { get; set; }

        public string ReceiptNumber { get; set; } = string.Empty;
        public DateTime ReceiptDate { get; set; } = DateTime.UtcNow.Date;

        public int CustomerId { get; set; }
        public int CustomerAccountId { get; set; }
        public int ReceivedAccountId { get; set; }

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
        public Customer? Customer { get; set; }
        public GLAccount? CustomerAccount { get; set; }
        public GLAccount? ReceivedAccount { get; set; }
        public Currency? Currency { get; set; }
        public JournalEntryHeader? JournalEntryHeader { get; set; }

        public ICollection<Cheque> Cheques { get; set; } = new List<Cheque>();
    }
}
