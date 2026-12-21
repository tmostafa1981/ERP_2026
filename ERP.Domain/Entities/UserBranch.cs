using ERP.Domain.Interfaces;
namespace ERP.Domain.Entities
{
    public class UserBranch : IAuditableEntity
    {
        public int Id { get; set; }
        public string UserId { get; set; } = string.Empty;
        public int BranchId { get; set; }
        
        public Branch Branch { get; set; } = null!;
    }
}
