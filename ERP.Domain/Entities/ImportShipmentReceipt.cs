using System;

namespace ERP.Domain.Entities
{
    public class ImportShipmentReceipt
    {
        public int Id { get; set; }
        public int ImportShipmentId { get; set; }
        public int ReceiptDocumentId { get; set; }

        public DateTime LinkedAt { get; set; } = DateTime.UtcNow;
        public string? LinkedByUserId { get; set; }
        public string? Notes { get; set; }

        public ImportShipment? ImportShipment { get; set; }
        public DocumentHeader? ReceiptDocument { get; set; }
    }
}
