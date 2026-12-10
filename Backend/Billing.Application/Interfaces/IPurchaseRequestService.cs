using Billing.Contracts;
using Billing.Contracts.PurchaseRequest;

namespace Billing.Application.Interfaces;

public interface IPurchaseRequestService
{
    Task<ApiResponse<PurchaseRequestDto>> CreateCustomerRequestAsync(
        CreatePurchaseRequest request,
        int tenantId,
        int customerId,
        int userId);

    Task<ApiResponse<PagedResult<PurchaseRequestDto>>> GetCustomerRequestsAsync(
        PurchaseRequestQueryParameters query,
        int tenantId,
        int customerId);

    Task<ApiResponse<PurchaseRequestDto>> GetCustomerRequestByIdAsync(
        int id,
        int tenantId,
        int customerId);

    Task<ApiResponse<PurchaseRequestDto>> CancelCustomerRequestAsync(
        int id,
        int tenantId,
        int customerId,
        int userId);

    Task<ApiResponse<PagedResult<PurchaseRequestDto>>> GetTenantRequestsAsync(
        PurchaseRequestQueryParameters query,
        int tenantId);

    Task<ApiResponse<PurchaseRequestDto>> GetTenantRequestByIdAsync(
        int id,
        int tenantId);

    Task<ApiResponse<int>> GetPendingCountAsync(int tenantId);

    Task<ApiResponse<PurchaseRequestDto>> MarkUnderReviewAsync(
        int id,
        int tenantId,
        string? userName = null);

    Task<ApiResponse<PurchaseRequestDto>> RejectRequestAsync(
        int id,
        int tenantId,
        string reason,
        string? userName = null);

    Task<ApiResponse<PurchaseRequestQuotationPrefillDto>> GetQuotationPrefillAsync(
        int id,
        int tenantId);
}
