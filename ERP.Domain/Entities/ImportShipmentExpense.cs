using System;
using System.Collections.Generic;
using ERP.Domain.Enums;
using ERP.Domain.Interfaces;

namespace ERP.Domain.Entities
{
    public class ImportShipmentExpense : IAuditableEntity, IMustHaveBranch, IConcurrencyAware
    {
        public int Id { get; set; }
        public byte[] RowVersion { get; set; } = Array.Empty<byte>();

        public int BranchId { get; set; }
        public int ImportShipmentId { get; set; }
        public int LineNumber { get; set; } = 1;

        public ImportExpenseType ExpenseType { get; set; } = ImportExpenseType.OceanFreight;
        public string Description { get; set; } = string.Empty;

        public int? VendorId { get; set; }
        public int? LinkedVendorInvoiceId { get; set; }
        public int? GeneratedVendorInvoiceId { get; set; }

        public string? InvoiceNumber { get; set; }
        public DateTime? InvoiceDate { get; set; }
        public string? ReferenceNumber { get; set; }

        public int GLAccountId { get; set; }
        public int CurrencyId { get; set; } = 1;
        public decimal AmountForeign { get; set; } = 0m;
        public decimal ExchangeRate { get; set; } = 1m;
        public decimal AmountLocal { get; set; } = 0m;

        public decimal TaxRate { get; set; } = 0m;
        public decimal TaxAmountForeign { get; set; } = 0m;
        public decimal TaxAmountLocal { get; set; } = 0m;
        public bool IsTaxRecoverable { get; set; } = false;

        public bool IsCapitalizable { get; set; } = true;
        public LandedCostAllocationMethod AllocationMethod { get; set; } = LandedCostAllocationMethod.ByValue;
        public decimal CapitalizableAmountLocal { get; set; } = 0m;

        public int? JournalEntryHeaderId { get; set; }
        public string? Notes { get; set; }

        public string? CreatedByUserId { get; set; }
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
        public DateTime? UpdatedAt { get; set; }

        // Navigations
        public Branch? Branch { get; set; }
        public ImportShipment? ImportShipment { get; set; }
        public Vendor? Vendor { get; set; }
        public DocumentHeader? LinkedVendorInvoice { get; set; }
        public DocumentHeader? GeneratedVendorInvoice { get; set; }
        public GLAccount? GLAccount { get; set; }
        public Currency? Currency { get; set; }
        public JournalEntryHeader? JournalEntryHeader { get; set; }

        public ICollection<LandedCostAllocationDetail> AllocationDetails { get; set; } = new List<LandedCostAllocationDetail>();
    }
}
