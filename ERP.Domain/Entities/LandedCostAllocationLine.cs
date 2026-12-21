using ERP.Domain.Interfaces;
namespace ERP.Domain.Entities
{
    public class LandedCostAllocationLine : IAuditableEntity
    {
        public int Id { get; set; }
        public int LandedCostAllocationId { get; set; }
        public int ReceiptDocumentId { get; set; }
        public int ReceiptDocumentLineId { get; set; }

        public int ItemId { get; set; }
        public int WarehouseId { get; set; }
        public decimal QuantityBase { get; set; } = 0m;

        public decimal BaseUnitCostLocal { get; set; } = 0m;
        public decimal BaseTotalCostLocal { get; set; } = 0m;
        public decimal PreviousAllocatedCostLocal { get; set; } = 0m;

        public decimal FreightShareLocal { get; set; } = 0m;
        public decimal CustomsShareLocal { get; set; } = 0m;
        public decimal InsuranceShareLocal { get; set; } = 0m;
        public decimal OtherExpensesShareLocal { get; set; } = 0m;

        public decimal TotalAllocatedCostLocal { get; set; } = 0m;
        public decimal FinalTotalCostLocal { get; set; } = 0m;
        public decimal FinalUnitCostLocal { get; set; } = 0m;

        // Navigations
        public LandedCostAllocation? LandedCostAllocation { get; set; }
        public DocumentHeader? ReceiptDocument { get; set; }
        public DocumentLine? ReceiptDocumentLine { get; set; }
        public Item? Item { get; set; }
        public Warehouse? Warehouse { get; set; }
    }
}
