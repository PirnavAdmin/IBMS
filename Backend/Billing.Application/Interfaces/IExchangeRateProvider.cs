namespace Billing.Application.Interfaces;

public class ExchangeRateProviderResult
{
    public bool Success { get; set; }
    public string ProviderName { get; set; } = string.Empty;
    public string BaseCurrency { get; set; } = "INR";
    public Dictionary<string, decimal> Rates { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public DateTime RetrievedAtUtc { get; set; } = DateTime.UtcNow;
    public string? ErrorMessage { get; set; }
}

public interface IExchangeRateProvider
{
    string ProviderName { get; }
    int CacheDurationMinutes { get; }
    Task<ExchangeRateProviderResult> FetchRatesAsync(string baseCurrency, IReadOnlyCollection<string>? targetCurrencies = null, CancellationToken cancellationToken = default);
}
