using System;
using System.Collections.Generic;
using ERP.Domain.Enums;

namespace ERP.Application.DTOs.LandedCost
{
    public class ImportShipmentListDto
    {
        public int Id { get; set; }
        public string ShipmentNumber { get; set; } = string.Empty;
        public DateTime ShipmentDate { get; set; }
        public int BranchId { get; set; }
        public string BranchName { get; set; } = string.Empty;
        public int? MainVendorId { get; set; }
        public string? MainVendorName { get; set; }
        public string? OriginCountry { get; set; }
        public string CurrencyCode { get; set; } = string.Empty;
        public decimal EstimatedCost { get; set; }
        public ImportShipmentStatus Status { get; set; }
        public int ReceiptsCount { get; set; }
        public int ExpensesCount { get; set; }
        public decimal TotalExpensesLocal { get; set; }
        public decimal TotalCapitalizableLocal { get; set; }
        public int CurrentRevision { get; set; }
        public bool IsApproved { get; set; }
    }

    public class ImportShipmentDto
    {
        public int Id { get; set; }
        public string RowVersionBase64 { get; set; } = string.Empty;
        public int BranchId { get; set; }
        public int FiscalYearId { get; set; }
        public string ShipmentNumber { get; set; } = string.Empty;
        public DateTime ShipmentDate { get; set; } = DateTime.Today;
        public int? MainVendorId { get; set; }
        public string? MainVendorName { get; set; }
        public string? OriginCountry { get; set; }
        public int CurrencyId { get; set; } = 1;
        public string CurrencyCode { get; set; } = string.Empty;
        public decimal EstimatedCost { get; set; } = 0m;
        public ImportShipmentStatus Status { get; set; } = ImportShipmentStatus.Draft;
        public string? Notes { get; set; }

        public List<int> PurchaseOrderIds { get; set; } = new();
        public List<ShipmentPurchaseOrderDto> PurchaseOrders { get; set; } = new();
        public List<ShipmentReceiptDto> Receipts { get; set; } = new();
        public List<ImportShipmentExpenseDto> Expenses { get; set; } = new();
        public List<LandedCostAllocationSummaryDto> Allocations { get; set; } = new();
    }

    public class ShipmentPurchaseOrderDto
    {
        public int PurchaseOrderId { get; set; }
        public string DocumentNumber { get; set; } = string.Empty;
        public DateTime DocumentDate { get; set; }
        public string? VendorName { get; set; }
        public string CurrencyCode { get; set; } = string.Empty;
        public decimal TotalAmountNet { get; set; }
    }

    public class ShipmentReceiptDto
    {
        public int Id { get; set; }
        public int ReceiptDocumentId { get; set; }
        public string DocumentNumber { get; set; } = string.Empty;
        public DateTime DocumentDate { get; set; }
        public string? VendorName { get; set; }
        public string BranchName { get; set; } = string.Empty;
        public string WarehouseName { get; set; } = string.Empty;
        public int ItemsCount { get; set; }
        public decimal TotalQuantity { get; set; }
        public decimal OriginalGoodsValueLocal { get; set; }
        public decimal CurrentTotalCostLocal { get; set; }
        public decimal AllocatedLandedCostLocal { get; set; }
        public decimal ExistingAdditionsForeign { get; set; }
        public decimal ExistingAdditionsLocal { get; set; }
        public string? CurrencyCode { get; set; }
        public string? ExistingAdditionsSummary { get; set; }
        public string InvoiceStatus { get; set; } = string.Empty;
        public string AllocationStatus { get; set; } = string.Empty;
    }

    public class ImportShipmentExpenseDto
    {
        public int Id { get; set; }
        public int ImportShipmentId { get; set; }
        public int LineNumber { get; set; }
        public ImportExpenseType ExpenseType { get; set; }
        public string Description { get; set; } = string.Empty;
        public int? VendorId { get; set; }
        public string? VendorName { get; set; }
        public int? LinkedVendorInvoiceId { get; set; }
        public string? LinkedVendorInvoiceNumber { get; set; }
        public int? GeneratedVendorInvoiceId { get; set; }
        public string? InvoiceNumber { get; set; }
        public DateTime? InvoiceDate { get; set; }
        public string? ReferenceNumber { get; set; }
        public int GLAccountId { get; set; }
        public string? GLAccountName { get; set; }
        public int CurrencyId { get; set; } = 1;
        public string? CurrencyCode { get; set; }
        public decimal AmountForeign { get; set; }
        public decimal ExchangeRate { get; set; } = 1m;
        public decimal AmountLocal { get; set; }
        public decimal TaxRate { get; set; }
        public decimal TaxAmountForeign { get; set; }
        public decimal TaxAmountLocal { get; set; }
        public bool IsTaxRecoverable { get; set; }
        public bool IsCapitalizable { get; set; } = true;
        public LandedCostAllocationMethod AllocationMethod { get; set; } = LandedCostAllocationMethod.ByValue;
        public decimal CapitalizableAmountLocal { get; set; }
        public string? Notes { get; set; }
    }

    public class LandedCostAllocationSummaryDto
    {
        public int Id { get; set; }
        public string AllocationNumber { get; set; } = string.Empty;
        public int RevisionNumber { get; set; }
        public DateTime AllocationDate { get; set; }
        public bool IsCurrent { get; set; }
        public bool IsApproved { get; set; }
        public bool IsReversed { get; set; }
        public decimal TotalCapitalizableExpensesLocal { get; set; }
        public decimal TotalNonCapitalizableExpensesLocal { get; set; }
        public decimal TotalAllocatedLocal { get; set; }
        public decimal NetAllocationDeltaLocal { get; set; }
        public int? CapitalizationJournalEntryId { get; set; }
        public string? CapitalizationJournalEntryNumber { get; set; }
        public string? ApprovedByUserId { get; set; }
        public DateTime? ApprovedAt { get; set; }
    }

    public class LandedCostPreviewResultDto
    {
        public int ImportShipmentId { get; set; }
        public string ShipmentNumber { get; set; } = string.Empty;
        public int CurrentRevision { get; set; }
        public decimal TotalCapitalizableExpensesLocal { get; set; }
        public decimal TotalNonCapitalizableExpensesLocal { get; set; }
        public decimal TotalPreviousAllocatedLocal { get; set; }
        public decimal NetDeltaLocal { get; set; }
        public List<string> Warnings { get; set; } = new();
        public List<LandedCostPreviewLineDto> Lines { get; set; } = new();
        public List<LandedCostPreviewDetailDto> Details { get; set; } = new();
    }

    public class LandedCostPreviewLineDto
    {
        public int ReceiptDocumentId { get; set; }
        public string ReceiptDocumentNumber { get; set; } = string.Empty;
        public int ReceiptDocumentLineId { get; set; }
        public int ItemId { get; set; }
        public string ItemCode { get; set; } = string.Empty;
        public string ItemName { get; set; } = string.Empty;
        public int WarehouseId { get; set; }
        public string WarehouseName { get; set; } = string.Empty;
        public decimal QuantityBase { get; set; }
        public decimal WeightTotal { get; set; }
        public decimal VolumeTotal { get; set; }
        public decimal BaseUnitCostLocal { get; set; }
        public decimal BaseTotalCostLocal { get; set; }
        public decimal PreviousAllocatedCostLocal { get; set; }
        public decimal FreightShareLocal { get; set; }
        public decimal CustomsShareLocal { get; set; }
        public decimal InsuranceShareLocal { get; set; }
        public decimal OtherExpensesShareLocal { get; set; }
        public decimal TotalAllocatedCostLocal { get; set; }
        public decimal FinalTotalCostLocal { get; set; }
        public decimal FinalUnitCostLocal { get; set; }
        public decimal CostDeltaLocal { get; set; }
    }

    public class LandedCostPreviewDetailDto
    {
        public int ImportShipmentExpenseId { get; set; }
        public string ExpenseDescription { get; set; } = string.Empty;
        public ImportExpenseType ExpenseType { get; set; }
        public int ReceiptDocumentLineId { get; set; }
        public string ReceiptDocumentNumber { get; set; } = string.Empty;
        public string ItemName { get; set; } = string.Empty;
        public LandedCostAllocationMethod AllocationMethod { get; set; }
        public decimal BasisValue { get; set; }
        public decimal AllocatedAmountLocal { get; set; }
        public bool IsManualOverride { get; set; }
    }

    public class ManualAllocationOverrideDto
    {
        public int ImportShipmentExpenseId { get; set; }
        public int ReceiptDocumentLineId { get; set; }
        public decimal AllocatedAmountLocal { get; set; }
    }

    public class ApproveLandedCostRequestDto
    {
        public int ImportShipmentId { get; set; }
        public string RowVersionBase64 { get; set; } = string.Empty;
        public DateTime? AllocationDate { get; set; }
        public string? Notes { get; set; }
        public List<ManualAllocationOverrideDto> ManualOverrides { get; set; } = new();
    }

    public class LandedCostApproveResultDto
    {
        public bool Success { get; set; }
        public string Message { get; set; } = string.Empty;
        public int? AllocationId { get; set; }
        public string? AllocationNumber { get; set; }
        public int RevisionNumber { get; set; }
        public int? CapitalizationJournalEntryId { get; set; }
        public decimal TotalAllocatedLocal { get; set; }
        public decimal NetDeltaLocal { get; set; }
        public int AffectedSalesCount { get; set; }
        public int AffectedTransfersCount { get; set; }
        public decimal TotalCogsDifferenceLocal { get; set; }
    }

    public class LinkedShipmentCostInfoDto
    {
        public int ShipmentId { get; set; }
        public string ShipmentNumber { get; set; } = string.Empty;
        public string? AllocationNumber { get; set; }
        public int RevisionNumber { get; set; }
        public decimal TotalAllocatedLocal { get; set; }
        public int? JournalEntryId { get; set; }
        public string? JournalEntryNumber { get; set; }
        public List<LinkedShipmentJournalLineDto> JournalLines { get; set; } = new();
    }

    public class LinkedShipmentJournalLineDto
    {
        public int LineNumber { get; set; }
        public string AccountCode { get; set; } = string.Empty;
        public string AccountName { get; set; } = string.Empty;
        public decimal DebitLocal { get; set; }
        public decimal CreditLocal { get; set; }
        public decimal DebitForeign { get; set; }
        public decimal CreditForeign { get; set; }
        public string CurrencyCode { get; set; } = "EGP";
        public string? Description { get; set; }
    }
}
