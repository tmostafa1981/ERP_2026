using System;
using ERP.Domain.Interfaces;

namespace ERP.Domain.Entities
{
    public class SystemSetting : IAuditableEntity, IConcurrencyAware
    {
        public int Id { get; set; }
        public string SettingKey { get; set; } = string.Empty;
        public string SettingValue { get; set; } = string.Empty;
        public string ValueType { get; set; } = "string"; // int, string, bool, decimal
        public int? CompanyId { get; set; }
        public Company? Company { get; set; }
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
        public DateTime? UpdatedAt { get; set; }
        public string? UpdatedByUserId { get; set; }
        public byte[] RowVersion { get; set; } = Array.Empty<byte>();
    }
}
