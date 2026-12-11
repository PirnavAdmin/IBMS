using Billing.Domain.Entities;

namespace Billing.Application.Interfaces;

public interface IExchangeRateRepository
{
    Task<ExchangeRate?> GetRateAsync(int tenantId, string baseCurrency, string targetCurrency, CancellationToken cancellationToken = default);
    Task<List<ExchangeRate>> GetAllForTenantAsync(int tenantId, string? baseCurrency = null, CancellationToken cancellationToken = default);
    Task<List<ExchangeRate>> UpsertRatesAsync(
        int tenantId,
        string baseCurrency,
        string provider,
        IReadOnlyDictionary<string, decimal> rates,
        DateTime retrievedAtUtc,
        CancellationToken cancellationToken = default);
}
