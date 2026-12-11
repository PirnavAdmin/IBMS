using Billing.Application.Interfaces;
using Billing.Domain.Entities;
using Billing.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace Billing.Infrastructure.Repositories;

public class ExchangeRateRepository : IExchangeRateRepository
{
    private readonly BillingDbContext _context;

    public ExchangeRateRepository(BillingDbContext context)
    {
        _context = context;
    }

    public async Task<ExchangeRate?> GetRateAsync(int tenantId, string baseCurrency, string targetCurrency, CancellationToken cancellationToken = default)
    {
        var baseNorm = baseCurrency.Trim().ToUpperInvariant();
        var targetNorm = targetCurrency.Trim().ToUpperInvariant();

        return await _context.ExchangeRates
            .AsNoTracking()
            .FirstOrDefaultAsync(
                e => e.TenantId == tenantId && e.BaseCurrency == baseNorm && e.TargetCurrency == targetNorm,
                cancellationToken);
    }

    public async Task<List<ExchangeRate>> GetAllForTenantAsync(int tenantId, string? baseCurrency = null, CancellationToken cancellationToken = default)
    {
        var query = _context.ExchangeRates
            .AsNoTracking()
            .Where(e => e.TenantId == tenantId);

        if (!string.IsNullOrWhiteSpace(baseCurrency))
        {
            var baseNorm = baseCurrency.Trim().ToUpperInvariant();
            query = query.Where(e => e.BaseCurrency == baseNorm);
        }

        return await query
            .OrderBy(e => e.TargetCurrency)
            .ToListAsync(cancellationToken);
    }

    public async Task<List<ExchangeRate>> UpsertRatesAsync(
        int tenantId,
        string baseCurrency,
        string provider,
        IReadOnlyDictionary<string, decimal> rates,
        DateTime retrievedAtUtc,
        CancellationToken cancellationToken = default)
    {
        var baseNorm = baseCurrency.Trim().ToUpperInvariant();
        var now = DateTime.UtcNow;

        var existingRows = await _context.ExchangeRates
            .Where(e => e.TenantId == tenantId && e.BaseCurrency == baseNorm)
            .ToListAsync(cancellationToken);

        var byTarget = existingRows.ToDictionary(e => e.TargetCurrency, StringComparer.OrdinalIgnoreCase);
        var updatedList = new List<ExchangeRate>();

        foreach (var kv in rates)
        {
            if (kv.Value <= 0m) continue;
            var targetNorm = kv.Key.Trim().ToUpperInvariant();
            if (string.Equals(baseNorm, targetNorm, StringComparison.OrdinalIgnoreCase)) continue;

            if (byTarget.TryGetValue(targetNorm, out var existing))
            {
                existing.Rate = Math.Round(kv.Value, 8, MidpointRounding.AwayFromZero);
                existing.Provider = provider;
                existing.RetrievedAtUtc = retrievedAtUtc;
                existing.LastUpdatedAtUtc = now;
                updatedList.Add(existing);
            }
            else
            {
                var created = new ExchangeRate
                {
                    TenantId = tenantId,
                    BaseCurrency = baseNorm,
                    TargetCurrency = targetNorm,
                    Rate = Math.Round(kv.Value, 8, MidpointRounding.AwayFromZero),
                    Provider = provider,
                    RetrievedAtUtc = retrievedAtUtc,
                    LastUpdatedAtUtc = now,
                    CreatedAtUtc = now
                };
                _context.ExchangeRates.Add(created);
                updatedList.Add(created);
            }
        }

        await _context.SaveChangesAsync(cancellationToken);
        return updatedList.OrderBy(r => r.TargetCurrency).ToList();
    }
}
