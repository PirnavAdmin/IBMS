using Billing.Application.Interfaces;
using Billing.Domain.Entities;

namespace Billing.Tests.Unit.Fakes;

public class FakeExchangeRateRepository : IExchangeRateRepository
{
    public List<ExchangeRate> Rates { get; } = new();
    private int _nextId = 1;

    public Task<ExchangeRate?> GetRateAsync(int tenantId, string baseCurrency, string targetCurrency, CancellationToken cancellationToken = default)
    {
        var baseNorm = baseCurrency.Trim().ToUpperInvariant();
        var targetNorm = targetCurrency.Trim().ToUpperInvariant();
        var match = Rates.FirstOrDefault(r =>
            r.TenantId == tenantId &&
            string.Equals(r.BaseCurrency, baseNorm, StringComparison.OrdinalIgnoreCase) &&
            string.Equals(r.TargetCurrency, targetNorm, StringComparison.OrdinalIgnoreCase));
        return Task.FromResult(match);
    }

    public Task<List<ExchangeRate>> GetAllForTenantAsync(int tenantId, string? baseCurrency = null, CancellationToken cancellationToken = default)
    {
        var query = Rates.Where(r => r.TenantId == tenantId);
        if (!string.IsNullOrWhiteSpace(baseCurrency))
        {
            var baseNorm = baseCurrency.Trim().ToUpperInvariant();
            query = query.Where(r => string.Equals(r.BaseCurrency, baseNorm, StringComparison.OrdinalIgnoreCase));
        }
        return Task.FromResult(query.OrderBy(r => r.TargetCurrency).ToList());
    }

    public Task<List<ExchangeRate>> UpsertRatesAsync(
        int tenantId,
        string baseCurrency,
        string provider,
        IReadOnlyDictionary<string, decimal> rates,
        DateTime retrievedAtUtc,
        CancellationToken cancellationToken = default)
    {
        var baseNorm = baseCurrency.Trim().ToUpperInvariant();
        var now = DateTime.UtcNow;
        var updated = new List<ExchangeRate>();

        foreach (var kv in rates)
        {
            if (kv.Value <= 0m) continue;
            var targetNorm = kv.Key.Trim().ToUpperInvariant();
            if (string.Equals(baseNorm, targetNorm, StringComparison.OrdinalIgnoreCase)) continue;

            var existing = Rates.FirstOrDefault(r =>
                r.TenantId == tenantId &&
                string.Equals(r.BaseCurrency, baseNorm, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(r.TargetCurrency, targetNorm, StringComparison.OrdinalIgnoreCase));

            if (existing != null)
            {
                existing.Rate = Math.Round(kv.Value, 8, MidpointRounding.AwayFromZero);
                existing.Provider = provider;
                existing.RetrievedAtUtc = retrievedAtUtc;
                existing.LastUpdatedAtUtc = now;
                updated.Add(existing);
            }
            else
            {
                var created = new ExchangeRate
                {
                    Id = _nextId++,
                    TenantId = tenantId,
                    BaseCurrency = baseNorm,
                    TargetCurrency = targetNorm,
                    Rate = Math.Round(kv.Value, 8, MidpointRounding.AwayFromZero),
                    Provider = provider,
                    RetrievedAtUtc = retrievedAtUtc,
                    LastUpdatedAtUtc = now,
                    CreatedAtUtc = now
                };
                Rates.Add(created);
                updated.Add(created);
            }
        }

        return Task.FromResult(updated);
    }
}

public class FakeExchangeRateProvider : IExchangeRateProvider
{
    public string ProviderName { get; set; } = "MockFxProvider";
    public int CacheDurationMinutes { get; set; } = 60;
    public bool ShouldFail { get; set; }
    public string FailureMessage { get; set; } = "Upstream FX API timeout.";
    public int FetchCallCount { get; private set; }
    public Dictionary<string, decimal> MockRates { get; } = new(StringComparer.OrdinalIgnoreCase)
    {
        ["USD"] = 0.0115m,
        ["GBP"] = 0.0091m,
        ["EUR"] = 0.0108m,
        ["AED"] = 0.0422m,
        ["AUD"] = 0.0179m,
        ["CAD"] = 0.0161m,
        ["SGD"] = 0.0155m,
        ["SAR"] = 0.0431m,
        ["JPY"] = 1.74m,
        ["KWD"] = 0.00353m
    };

    public Task<ExchangeRateProviderResult> FetchRatesAsync(
        string baseCurrency,
        IReadOnlyCollection<string>? targetCurrencies = null,
        CancellationToken cancellationToken = default)
    {
        FetchCallCount++;
        if (ShouldFail)
        {
            return Task.FromResult(new ExchangeRateProviderResult
            {
                Success = false,
                ProviderName = ProviderName,
                BaseCurrency = baseCurrency,
                ErrorMessage = FailureMessage
            });
        }

        return Task.FromResult(new ExchangeRateProviderResult
        {
            Success = true,
            ProviderName = ProviderName,
            BaseCurrency = baseCurrency,
            Rates = new Dictionary<string, decimal>(MockRates, StringComparer.OrdinalIgnoreCase),
            RetrievedAtUtc = DateTime.UtcNow
        });
    }
}
