using System;
using ERP.Domain.Interfaces;

namespace ERP.Domain.Entities
{
    /// <summary>
    /// Defines print output profiles (e.g. Customer Copy, Accounting Copy, Warehouse Copy,
    /// Management Copy, Detailed A4, Compact Thermal) with optional RBAC permission gating
    /// and financial field visibility defaults.
    /// </summary>
    public class PrintProfile : IAuditableEntity, IConcurrencyAware
    {
        public int Id { get; set; }

        /// <summary>Stable system code (e.g. DEFAULT, CUSTOMER_COPY, WAREHOUSE_COPY, ACCOUNTING_COPY, MANAGEMENT_COPY).</summary>
        public string Code { get; set; } = string.Empty;

        public string NameAr { get; set; } = string.Empty;
        public string NameEn { get; set; } = string.Empty;
        public string? Description { get; set; }

        /// <summary>Optional RBAC permission code required to use this profile (null = available to all authenticated users).</summary>
        public string? RequiredPermissionCode { get; set; }

        /// <summary>When true (e.g. Warehouse Copy), price/discount/tax/total columns are hidden by default.</summary>
        public bool HidePricesByDefault { get; set; }

        /// <summary>When true, cost/margin columns are hidden by default (even for users with ViewCost).</summary>
        public bool HideCostByDefault { get; set; }

        public bool IsSystem { get; set; } = true;
        public bool IsActive { get; set; } = true;
        public int SortOrder { get; set; }

        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
        public DateTime? UpdatedAt { get; set; }
        public byte[] RowVersion { get; set; } = Array.Empty<byte>();
    }
}