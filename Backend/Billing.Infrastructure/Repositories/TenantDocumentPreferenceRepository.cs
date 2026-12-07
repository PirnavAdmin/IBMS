using Billing.Application.Interfaces;
using Billing.Domain.Entities;
using Billing.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace Billing.Infrastructure.Repositories;

public class TenantDocumentPreferenceRepository : ITenantDocumentPreferenceRepository
{
    private readonly BillingDbContext _dbContext;

    public TenantDocumentPreferenceRepository(BillingDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    public async Task<TenantDocumentPreference?> GetByTenantIdAsync(int tenantId, CancellationToken ct = default)
    {
        return await _dbContext.TenantDocumentPreferences
            .AsNoTracking()
            .FirstOrDefaultAsync(p => p.TenantId == tenantId, ct);
    }

    public async Task<TenantDocumentPreference> UpsertAsync(TenantDocumentPreference preference, CancellationToken ct = default)
    {
        var existing = await _dbContext.TenantDocumentPreferences
            .FirstOrDefaultAsync(p => p.TenantId == preference.TenantId, ct);

        if (existing == null)
        {
            await _dbContext.TenantDocumentPreferences.AddAsync(preference, ct);
            await _dbContext.SaveChangesAsync(ct);
            return preference;
        }

        existing.InvoiceTemplateId = preference.InvoiceTemplateId;
        existing.InvoiceUseProtectedDefault = preference.InvoiceUseProtectedDefault;
        existing.QuotationTemplateId = preference.QuotationTemplateId;
        existing.UpdatedAtUtc = preference.UpdatedAtUtc;
        existing.UpdatedBy = preference.UpdatedBy;

        await _dbContext.SaveChangesAsync(ct);
        return existing;
    }
}
