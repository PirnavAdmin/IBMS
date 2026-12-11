using Billing.Contracts.PurchaseRequest;
using Billing.Domain.Entities;

namespace Billing.Application.Interfaces;

public interface IPurchaseRequestRepository
{
    Task<PurchaseRequest?> GetByIdAsync(int id, int tenantId);
    Task<PurchaseRequest?> GetByIdForUpdateAsync(int id, int tenantId);
    Task<PurchaseRequest?> GetByQuotationIdAsync(int quotationId, int tenantId);
    Task<string> GetNextRequestNumberAsync(int tenantId);
    Task<int> GetPendingCountAsync(int tenantId);
    Task<(List<PurchaseRequest> Items, int TotalCount)> GetPagedListAsync(
        int tenantId,
        PurchaseRequestQueryParameters query,
        int? customerId = null);
    Task<PurchaseRequest> AddAsync(PurchaseRequest entity);
    Task<PurchaseRequest> UpdateAsync(PurchaseRequest entity);
}
