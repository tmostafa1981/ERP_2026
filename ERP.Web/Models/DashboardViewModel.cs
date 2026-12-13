using ERP.Domain.Enums;

namespace ERP.Web.Models;

public class DashboardViewModel
{
    public int SalesCount { get; set; }
    public decimal SalesTotal { get; set; }
    public int PurchaseCount { get; set; }
    public decimal PurchaseTotal { get; set; }
    public int VouchersCount { get; set; }
    public decimal VouchersTotal { get; set; }
    public int ActiveItemsCount { get; set; }
    public int ShipmentsCount { get; set; }

    public List<DashboardRecentDocItem> RecentDocs { get; set; } = new();
    public List<DashboardRecentVoucherItem> RecentVouchers { get; set; } = new();
}

public class DashboardRecentDocItem
{
    public int Id { get; set; }
    public string DocumentNumber { get; set; } = string.Empty;
    public DateTime DocumentDate { get; set; }
    public decimal TotalAmountNet { get; set; }
    public DocumentStatus Status { get; set; }
    public int Module { get; set; }
    public string TypeName { get; set; } = "-";
}

public class DashboardRecentVoucherItem
{
    public int Id { get; set; }
    public string VoucherNumber { get; set; } = string.Empty;
    public DateTime VoucherDate { get; set; }
    public VoucherType VoucherType { get; set; }
    public decimal TotalAmountLocal { get; set; }
    public VoucherStatus Status { get; set; }
}
