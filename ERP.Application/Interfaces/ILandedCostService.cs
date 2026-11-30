using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using ERP.Application.DTOs.LandedCost;

namespace ERP.Application.Interfaces
{
    public interface ILandedCostService
    {
        Task<(List<ImportShipmentListDto> Items, int TotalCount)> GetShipmentsPagedAsync(
            int branchId,
            string? search,
            int? status,
            DateTime? fromDate,
            DateTime? toDate,
            int page,
            int pageSize,
            CancellationToken ct = default);

        Task<ImportShipmentDto?> GetShipmentByIdAsync(int id, CancellationToken ct = default);

        Task<(bool Success, string Message, int? ShipmentId)> SaveShipmentAsync(
            ImportShipmentDto dto,
            string userId,
            CancellationToken ct = default);

        Task<(bool Success, string Message)> DeleteShipmentAsync(
            int shipmentId,
            string userId,
            CancellationToken ct = default);

        Task<(bool Success, string Message)> LinkPurchaseOrderAsync(
            int shipmentId,
            int purchaseOrderId,
            string userId,
            CancellationToken ct = default);

        Task<(bool Success, string Message)> UnlinkPurchaseOrderAsync(
            int shipmentId,
            int purchaseOrderId,
            string userId,
            CancellationToken ct = default);

        Task<(bool Success, string Message)> LinkReceiptAsync(
            int shipmentId,
            int receiptDocumentId,
            string userId,
            CancellationToken ct = default);

        Task<(bool Success, string Message)> UnlinkReceiptAsync(
            int shipmentId,
            int receiptDocumentId,
            string userId,
            CancellationToken ct = default);

        Task<(bool Success, string Message, int? ExpenseId)> SaveExpenseAsync(
            ImportShipmentExpenseDto dto,
            string userId,
            CancellationToken ct = default);

        Task<(bool Success, string Message)> DeleteExpenseAsync(
            int expenseId,
            string userId,
            CancellationToken ct = default);

        Task<(bool Success, string Message, LandedCostPreviewResultDto? Preview)> CalculatePreviewAsync(
            int shipmentId,
            List<ManualAllocationOverrideDto>? manualOverrides = null,
            CancellationToken ct = default);

        Task<LandedCostApproveResultDto> ApproveAllocationAsync(
            ApproveLandedCostRequestDto request,
            string userId,
            CancellationToken ct = default);

        Task<List<ShipmentReceiptDto>> SearchAvailableReceiptsAsync(
            int branchId,
            int shipmentId,
            string? search,
            CancellationToken ct = default);

        Task<List<ShipmentPurchaseOrderDto>> SearchAvailablePurchaseOrdersAsync(
            int branchId,
            int? shipmentId,
            int? vendorId,
            string? search,
            CancellationToken ct = default);
    }
}
