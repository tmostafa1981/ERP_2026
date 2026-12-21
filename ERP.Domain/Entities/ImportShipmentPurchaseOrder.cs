using ERP.Domain.Interfaces;
using System;

namespace ERP.Domain.Entities
{
    public class ImportShipmentPurchaseOrder : IAuditableEntity
    {
        public int Id { get; set; }
        public int ImportShipmentId { get; set; }
        public int PurchaseOrderId { get; set; }

        public DateTime LinkedAt { get; set; } = DateTime.UtcNow;
        public string? LinkedByUserId { get; set; }

        public ImportShipment? ImportShipment { get; set; }
        public DocumentHeader? PurchaseOrder { get; set; }
    }
}
