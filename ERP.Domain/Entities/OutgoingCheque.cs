using System;
using ERP.Domain.Enums;
using ERP.Domain.Interfaces;

namespace ERP.Domain.Entities
{
    /// <summary>
    /// كيان الشيك الصادر للمورد ودورة حياته (أوراق الدفع)
    /// </summary>
    public class OutgoingCheque : IAuditableEntity, IMustHaveBranch, IConcurrencyAware
    {
        public int Id { get; set; }
        public byte[] RowVersion { get; set; } = Array.Empty<byte>();

        public int BranchId { get; set; }
        public int FiscalYearId { get; set; }
        public int OutgoingChequeIssueId { get; set; }

        public int VendorId { get; set; }
        public int VendorAccountId { get; set; }
        public int NotesPayableAccountId { get; set; }

        public string ChequeNumber { get; set; } = string.Empty;
        public DateTime? ChequeDate { get; set; }
        public DateTime DueDate { get; set; }

        public int? BankId { get; set; }
        public int BankAccountId { get; set; } // حساب البنك المسحوب عليه الشيك
        public string? BankName { get; set; }
        public string? PayeeName { get; set; }

        public int CurrencyId { get; set; }
        public decimal ExchangeRate { get; set; } = 1.000000m;
        public decimal AmountForeign { get; set; }
        public decimal AmountLocal { get; set; }

        public OutgoingChequeStatus Status { get; set; } = OutgoingChequeStatus.Issued;

        // بيانات الصرف من البنك
        public DateTime? ClearedAt { get; set; }
        public int? ClearedBankAccountId { get; set; }
        public string? ClearanceReference { get; set; }
        public int? ClearanceJournalEntryId { get; set; }

        // بيانات الارتداد / الإلغاء
        public DateTime? ReturnedAt { get; set; }
        public string? ReturnReason { get; set; }
        public decimal BankFeeAmountForeign { get; set; }
        public decimal BankFeeAmountLocal { get; set; }
        public int? ReturnJournalEntryId { get; set; }

        public DateTime? CancelledAt { get; set; }
        public string? CancelledByUserId { get; set; }
        public string? CancellationReason { get; set; }

        public string? Notes { get; set; }
        public string? AttachmentPath { get; set; }

        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
        public string? CreatedByUserId { get; set; }
        public DateTime? UpdatedAt { get; set; }
        public string? UpdatedByUserId { get; set; }

        public Branch? Branch { get; set; }
        public FiscalYear? FiscalYear { get; set; }
        public OutgoingChequeIssue? OutgoingChequeIssue { get; set; }
        public Vendor? Vendor { get; set; }
        public GLAccount? VendorAccount { get; set; }
        public GLAccount? NotesPayableAccount { get; set; }
        public Bank? Bank { get; set; }
        public GLAccount? BankAccount { get; set; }
        public GLAccount? ClearedBankAccount { get; set; }
        public Currency? Currency { get; set; }
        public JournalEntryHeader? ClearanceJournalEntry { get; set; }
        public JournalEntryHeader? ReturnJournalEntry { get; set; }
    }
}
