using ERP.Application.DTOs;

namespace ERP.Web.Models
{
    public class TransactionNavigationBarModel
    {
        public TransactionEntityKind EntityKind { get; set; }
        public int? CurrentId { get; set; }
        public int? TransactionTypeId { get; set; }
        public int? VoucherType { get; set; }
        public int? FiscalYearId { get; set; }
        public string Mode { get; set; } = "Details"; // "Details", "Edit", or "Create"

        // Optional initial display metadata (rendered immediately before async state hydration)
        public string? DocumentNumber { get; set; }
        public string? DocumentDate { get; set; }
        public string? TransactionTypeName { get; set; }
        public string? BranchName { get; set; }
    }
}
