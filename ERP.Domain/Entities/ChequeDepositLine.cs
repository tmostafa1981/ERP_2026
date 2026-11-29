using System;
using ERP.Domain.Interfaces;

namespace ERP.Domain.Entities
{
    public class ChequeDepositLine : IAuditableEntity
    {
        public int Id { get; set; }
        public int ChequeDepositId { get; set; }
        public int ChequeId { get; set; }

        public decimal AmountForeign { get; set; }
        public decimal AmountLocal { get; set; }
        public string? Notes { get; set; }

        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

        public ChequeDeposit? ChequeDeposit { get; set; }
        public Cheque? Cheque { get; set; }
    }
}
