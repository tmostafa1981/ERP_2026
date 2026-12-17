using System;
using ERP.Domain.Interfaces;

namespace ERP.Domain.Entities
{
    /// <summary>
    /// Stores user-customizable print layout templates (JSON configuration) per report/document key,
    /// with optional Company and Branch scoping.
    /// </summary>
    public class PrintTemplate : IAuditableEntity, IConcurrencyAware
    {
        public int Id { get; set; }
        public byte[] RowVersion { get; set; } = Array.Empty<byte>();

        /// <summary>
        /// Identifies the target report or document key for backward compatibility
        /// (e.g. "GLOBAL_DEFAULT", "Reports.AccountStatement", "CashBankVouchers.Print", "Documents.Details").
        /// </summary>
        public string ReportKey { get; set; } = "GLOBAL_DEFAULT";

        /// <summary>
        /// High-level document type when targeting a transactional document
        /// (e.g. "SalesInvoice", "PurchaseInvoice", "SalesReturn", "InventoryIssue", "CashBankVoucher", "JournalEntry").
        /// Null for reports or global defaults.
        /// </summary>
        public string? DocumentType { get; set; }

        /// <summary>
        /// Actual TransactionType FK from TransactionTypes table (e.g. SI_MAIN, PI_MAIN, WH-ISS, TR_ISSUE).
        /// Null when template applies to all transaction types of a DocumentType or to a report.
        /// </summary>
        public int? TransactionTypeId { get; set; }
        public TransactionType? TransactionType { get; set; }

        /// <summary>
        /// Optional document sub-type qualifier (e.g. "Receipt" / "Payment" for vouchers, "Cash" / "Credit" for invoices).
        /// </summary>
        public string? DocumentSubType { get; set; }

        /// <summary>
        /// Explicit report type identifier when targeting a report (e.g. "AccountStatement", "StockBalances", "TrialBalance").
        /// Separates reports from transactional documents.
        /// </summary>
        public string? ReportType { get; set; }

        /// <summary>
        /// Optional Print Profile FK (e.g. Customer Copy, Warehouse Copy, Accounting Copy, Management Copy).
        /// Null means standard/default copy.
        /// </summary>
        public int? PrintProfileId { get; set; }
        public PrintProfile? PrintProfile { get; set; }

        /// <summary>
        /// Deterministic uniqueness key populated ONLY when IsDefault = true and IsActive = true
        /// to prevent duplicate active defaults at the same scope in SQL Server.
        /// </summary>
        public string? DefaultScopeKey { get; set; }

        public bool IsApproved { get; set; }
        public DateTime? ApprovedAt { get; set; }
        public string? ApprovedByUserId { get; set; }

        public string NameAr { get; set; } = string.Empty;
        public string? NameEn { get; set; }
        public string? Description { get; set; }

        /// <summary>
        /// Optional Company scope. Null means system-wide fallback.
        /// </summary>
        public int? CompanyId { get; set; }
        public Company? Company { get; set; }

        /// <summary>
        /// Optional Branch scope. Null means applies to all branches of the company.
        /// </summary>
        public int? BranchId { get; set; }
        public Branch? Branch { get; set; }

        /// <summary>
        /// Indicates whether this template is the default for its (CompanyId, BranchId, ReportKey) scope.
        /// </summary>
        public bool IsDefault { get; set; }

        public bool IsActive { get; set; } = true;

        /// <summary>
        /// Serialized PrintTemplateConfigDto JSON containing paper size, margins, colors,
        /// section order, column visibility/order, header/footer, logo, and signatures.
        /// </summary>
        public string ConfigJson { get; set; } = "{}";

        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
        public DateTime? UpdatedAt { get; set; }
        public string? CreatedByUserId { get; set; }
        public string? UpdatedByUserId { get; set; }
    }
}
