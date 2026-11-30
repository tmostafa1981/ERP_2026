using System;
using System.Collections.Generic;
using ERP.Domain.Interfaces;

namespace ERP.Domain.Entities
{
    public class LandedCostAllocation : IAuditableEntity, IMustHaveBranch, IConcurrencyAware
    {
        public int Id { get; set; }
        public byte[] RowVersion { get; set; } = Array.Empty<byte>();

        public int BranchId { get; set; }
        public int FiscalYearId { get; set; }
        public int ImportShipmentId { get; set; }

        public string AllocationNumber { get; set; } = string.Empty;
        public int RevisionNumber { get; set; } = 1;
        public DateTime AllocationDate { get; set; } = DateTime.Today;

        public bool IsCurrent { get; set; } = true;
        public bool IsApproved { get; set; } = false;
        public bool IsReversed { get; set; } = false;

        public decimal TotalCapitalizableExpensesLocal { get; set; } = 0m;
        public decimal TotalNonCapitalizableExpensesLocal { get; set; } = 0m;
        public decimal TotalAllocatedLocal { get; set; } = 0m;
        public decimal TotalPreviousAllocatedLocal { get; set; } = 0m;
        public decimal NetAllocationDeltaLocal { get; set; } = 0m;

        public int? CapitalizationJournalEntryId { get; set; }

        public string? ApprovedByUserId { get; set; }
        public DateTime? ApprovedAt { get; set; }
        public string? Notes { get; set; }

        public string? CreatedByUserId { get; set; }
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
        public DateTime? UpdatedAt { get; set; }

        // Navigations
        public Branch? Branch { get; set; }
        public FiscalYear? FiscalYear { get; set; }
        public ImportShipment? ImportShipment { get; set; }
        public JournalEntryHeader? CapitalizationJournalEntry { get; set; }

        public ICollection<LandedCostAllocationLine> Lines { get; set; } = new List<LandedCostAllocationLine>();
        public ICollection<LandedCostAllocationDetail> Details { get; set; } = new List<LandedCostAllocationDetail>();
    }
}
