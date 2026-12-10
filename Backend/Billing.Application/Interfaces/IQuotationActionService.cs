using Billing.Contracts;
using Billing.Contracts.Quotation;

namespace Billing.Application.Interfaces;

public interface IQuotationActionService
{
    Task<ApiResponse<bool>> CalculateAndFreezeSnapshotAsync(int quotationId, int tenantId);
    Task<ApiResponse<string>> GenerateQuotationNumberAsync(int tenantId);
    Task<ApiResponse<bool>> SendQuotationAsync(int quotationId, int tenantId, string userId);
    Task<ApiResponse<bool>> ApproveQuotationAsync(int quotationId, int tenantId, string approverId, string? approverRole = null);
    Task<ApiResponse<bool>> CancelQuotationAsync(int quotationId, int tenantId, string reason, string userId);
    Task<ApiResponse<int>> ConvertToInvoiceAsync(int quotationId, int tenantId, string userId);
    Task<ApiResponse<QuotationPublicDecisionResult>> ProcessCustomerDecisionAsync(string token, string action, int tenantId);
    Task<ApiResponse<QuotationPublicDecisionResult>> GetCustomerDecisionPreviewAsync(string token, string action, int tenantId)
        => ProcessCustomerDecisionAsync(token, action, tenantId);
    Task<ApiResponse<QuotationPublicDecisionResult>> CustomerDecisionAsync(
        int quotationId,
        int tenantId,
        int customerId,
        string action,
        string? reason,
        string? actorName = null);
}
