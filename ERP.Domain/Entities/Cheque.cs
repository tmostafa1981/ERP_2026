using System;
using System.Collections.Generic;
using ERP.Domain.Enums;
using ERP.Domain.Interfaces;

namespace ERP.Domain.Entities
{
    /// <summary>
    /// كيان الشيك المستلم ودورة حياته الكاملة
    /// </summary>
    public class Cheque : IAuditableEntity, IMustHaveBranch, IConcurrencyAware
    {
        public int Id { get; set; }
        public byte[] RowVersion { get; set; } = Array.Empty<byte>();

        public int BranchId { get; set; }
        public int FiscalYearId { get; set; }

        // الربط بسند القبض الأصلي أو حركة استلام الشيكات المستقلة
        public int? VoucherHeaderId { get; set; }
        public int? VoucherLineId { get; set; }
        public int? IncomingChequeReceiptId { get; set; }

        // بيانات العميل والحسابات
        public int? CustomerId { get; set; }
        public int CustomerAccountId { get; set; }
        public int ReceivedAccountId { get; set; }

        // بيانات الشيك الأساسية
        public string ChequeNumber { get; set; } = string.Empty;
        public DateTime? ChequeDate { get; set; }
        public DateTime DueDate { get; set; }
        public int? BankId { get; set; }
        public string? BankName { get; set; }
        public string? BankBranchName { get; set; }
        public string? DrawerName { get; set; }

        // العملة والمبالغ
        public int CurrencyId { get; set; }
        public decimal ExchangeRate { get; set; } = 1.000000m;

        public decimal OriginalAmountForeign { get; set; }
        public decimal OriginalAmountLocal { get; set; }

        public decimal CollectedAmountForeign { get; set; }
        public decimal CollectedAmountLocal { get; set; }

        public decimal ReturnedAmountForeign { get; set; }
        public decimal ReturnedAmountLocal { get; set; }

        public decimal RemainingAmountForeign { get; set; }
        public decimal RemainingAmountLocal { get; set; }

        public ChequeStatus Status { get; set; } = ChequeStatus.InPortfolio;

        // بيانات آخر إيداع بالبنك
        public int? CurrentDepositId { get; set; }
        public int? DepositBankId { get; set; }
        public int? DepositBankAccountId { get; set; }
        public DateTime? DepositedAt { get; set; }

        // بيانات الإلغاء إن وجدت
        public DateTime? CancelledAt { get; set; }
        public string? CancelledByUserId { get; set; }
        public string? CancellationReason { get; set; }

        public string? Notes { get; set; }
        public string? AttachmentPath { get; set; }

        // التتبع والتدقيق
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
        public string? CreatedByUserId { get; set; }
        public DateTime? UpdatedAt { get; set; }
        public string? UpdatedByUserId { get; set; }

        // العلاقات الملاحية
        public Branch? Branch { get; set; }
        public FiscalYear? FiscalYear { get; set; }
        public VoucherHeader? VoucherHeader { get; set; }
        public VoucherLine? VoucherLine { get; set; }
        public IncomingChequeReceipt? IncomingChequeReceipt { get; set; }
        public Customer? Customer { get; set; }
        public GLAccount? CustomerAccount { get; set; }
        public GLAccount? ReceivedAccount { get; set; }
        public Bank? Bank { get; set; }
        public Currency? Currency { get; set; }
        public ChequeDeposit? CurrentDeposit { get; set; }
        public Bank? DepositBank { get; set; }
        public GLAccount? DepositBankAccount { get; set; }

        public ICollection<ChequeDepositLine> DepositLines { get; set; } = new List<ChequeDepositLine>();
        public ICollection<ChequeCollection> Collections { get; set; } = new List<ChequeCollection>();
        public ICollection<ChequeReturn> Returns { get; set; } = new List<ChequeReturn>();
        public ICollection<ChequeHistory> Histories { get; set; } = new List<ChequeHistory>();
    }
}
