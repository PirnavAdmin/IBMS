using Billing.Domain.Entities;

namespace Billing.Application.Interfaces;

public interface ITenantDocumentPreferenceRepository
{
    Task<TenantDocumentPreference?> GetByTenantIdAsync(int tenantId, CancellationToken ct = default);

    Task<TenantDocumentPreference> UpsertAsync(TenantDocumentPreference preference, CancellationToken ct = default);
}
