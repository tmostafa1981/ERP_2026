using ERP.Domain.Interfaces;
using ERP.Domain.Enums;

namespace ERP.Domain.Entities
{
    public class LandedCostAllocationDetail : IAuditableEntity
    {
        public int Id { get; set; }
        public int LandedCostAllocationId { get; set; }
        public int ImportShipmentExpenseId { get; set; }
        public int ReceiptDocumentLineId { get; set; }

        public LandedCostAllocationMethod AllocationMethod { get; set; }
        public decimal BasisValue { get; set; } = 0m;
        public decimal AllocatedAmountLocal { get; set; } = 0m;
        public bool IsManualOverride { get; set; } = false;

        // Navigations
        public LandedCostAllocation? LandedCostAllocation { get; set; }
        public ImportShipmentExpense? ImportShipmentExpense { get; set; }
        public DocumentLine? ReceiptDocumentLine { get; set; }
    }
}
