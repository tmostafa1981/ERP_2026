using System;
using System.Collections.Generic;
using ERP.Domain.Enums;
using ERP.Domain.Interfaces;

namespace ERP.Domain.Entities
{
    public class ImportShipment : IAuditableEntity, IMustHaveBranch, IConcurrencyAware
    {
        public int Id { get; set; }
        public byte[] RowVersion { get; set; } = Array.Empty<byte>();

        public int BranchId { get; set; }
        public int FiscalYearId { get; set; }

        public string ShipmentNumber { get; set; } = string.Empty;
        public DateTime ShipmentDate { get; set; } = DateTime.Today;

        public int? MainVendorId { get; set; }
        public string? OriginCountry { get; set; }
        public int CurrencyId { get; set; } = 1;
        public decimal EstimatedCost { get; set; } = 0m;

        public ImportShipmentStatus Status { get; set; } = ImportShipmentStatus.Draft;
        public string? Notes { get; set; }

        public string? CreatedByUserId { get; set; }
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
        public DateTime? UpdatedAt { get; set; }

        // Navigations
        public Branch? Branch { get; set; }
        public FiscalYear? FiscalYear { get; set; }
        public Vendor? MainVendor { get; set; }
        public Currency? Currency { get; set; }

        public ICollection<ImportShipmentPurchaseOrder> PurchaseOrders { get; set; } = new List<ImportShipmentPurchaseOrder>();
        public ICollection<ImportShipmentReceipt> Receipts { get; set; } = new List<ImportShipmentReceipt>();
        public ICollection<ImportShipmentExpense> Expenses { get; set; } = new List<ImportShipmentExpense>();
        public ICollection<LandedCostAllocation> Allocations { get; set; } = new List<LandedCostAllocation>();
    }
}
