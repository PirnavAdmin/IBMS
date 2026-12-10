using Billing.Contracts;
using Billing.Contracts.Currency;
using Billing.Domain.Entities;

namespace Billing.Application.Interfaces;

public interface IInvoiceService
{
    Task<ApiResponse<DocumentCurrencyDetailsDto>> GetCurrencyDetailsAsync(int id, int tenantId);
    Task<ApiResponse<Invoice>> CreateDraftAsync(Invoice invoice, int tenantId, string? userName = null);
    Task<ApiResponse<Invoice>> UpdateDraftAsync(int id, Invoice invoice, int tenantId, string? userName = null);
    Task<ApiResponse<Invoice>> IssueInvoiceAsync(int id, int tenantId, string? userName = null);
    Task<ApiResponse<Invoice>> CancelInvoiceAsync(int id, int tenantId, string reason, string? userName = null);
    Task<ApiResponse<Invoice>> VoidInvoiceAsync(int id, int tenantId, string reason, string? userName = null);
    Task<ApiResponse<bool>> DeliverInvoiceAsync(int id, int tenantId, string? userName = null, bool? allowPartialPayments = null);

    Task<ApiResponse<bool>> DeliverInvoiceAsync(int id, int tenantId, string? userName, bool? allowPartialPayments, bool includePayOnlineButton)
        => DeliverInvoiceAsync(id, tenantId, userName, allowPartialPayments);

    Task<ApiResponse<bool>> DeliverInvoiceAsync(
        int id,
        int tenantId,
        string? userName,
        bool? allowPartialPayments,
        bool includePayOnlineButton,
        decimal? minimumPaymentAmount,
        decimal? minimumPaymentPercentage)
        => DeliverInvoiceAsync(id, tenantId, userName, allowPartialPayments, includePayOnlineButton);
}
