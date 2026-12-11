using System.Text.Json;
using Billing.Application.Interfaces;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace Billing.Infrastructure.Services;

public class ConfigurableExchangeRateProvider : IExchangeRateProvider
{
    private readonly HttpClient _httpClient;
    private readonly IConfiguration _configuration;
    private readonly ILogger<ConfigurableExchangeRateProvider> _logger;

    public ConfigurableExchangeRateProvider(
        HttpClient httpClient,
        IConfiguration configuration,
        ILogger<ConfigurableExchangeRateProvider> logger)
    {
        _httpClient = httpClient;
        _configuration = configuration;
        _logger = logger;

        var timeoutSeconds = int.TryParse(_configuration["ExchangeRateSettings:RequestTimeoutSeconds"], out var parsedTimeout)
            ? parsedTimeout
            : 10;
        if (_httpClient.Timeout != TimeSpan.FromSeconds(timeoutSeconds))
        {
            _httpClient.Timeout = TimeSpan.FromSeconds(Math.Clamp(timeoutSeconds, 2, 60));
        }
    }

    public string ProviderName => _configuration["ExchangeRateSettings:Provider"] ?? "OpenExchangeRateApi";

    public int CacheDurationMinutes => Math.Max(1, int.TryParse(_configuration["ExchangeRateSettings:CacheDurationMinutes"], out var parsedCache) ? parsedCache : 60);

    public async Task<ExchangeRateProviderResult> FetchRatesAsync(
        string baseCurrency,
        IReadOnlyCollection<string>? targetCurrencies = null,
        CancellationToken cancellationToken = default)
    {
        var baseNorm = string.IsNullOrWhiteSpace(baseCurrency) ? "INR" : baseCurrency.Trim().ToUpperInvariant();
        var provider = ProviderName.Trim();
        var apiKey = _configuration["ExchangeRateSettings:ApiKey"] ?? string.Empty;
        var configuredTemplate = _configuration["ExchangeRateSettings:BaseUrlTemplate"];

        var urlTemplate = !string.IsNullOrWhiteSpace(configuredTemplate)
            ? configuredTemplate
            : provider.ToLowerInvariant() switch
            {
                "exchangerateapi" or "exchangerate-api" => "https://v6.exchangerate-api.com/v6/{apiKey}/latest/{base}",
                "frankfurter" => "https://api.frankfurter.dev/v1/latest?base={base}",
                _ => "https://open.er-api.com/v6/latest/{base}"
            };

        var requestUrl = urlTemplate
            .Replace("{base}", Uri.EscapeDataString(baseNorm), StringComparison.OrdinalIgnoreCase)
            .Replace("{apiKey}", Uri.EscapeDataString(apiKey), StringComparison.OrdinalIgnoreCase);

        try
        {
            using var response = await _httpClient.GetAsync(requestUrl, cancellationToken);
            var payload = await response.Content.ReadAsStringAsync(cancellationToken);

            if (!response.IsSuccessStatusCode)
            {
                _logger.LogWarning(
                    "Exchange rate API '{Provider}' returned HTTP {StatusCode} for base {Base}: {Body}",
                    provider, (int)response.StatusCode, baseNorm, payload);

                return new ExchangeRateProviderResult
                {
                    Success = false,
                    ProviderName = provider,
                    BaseCurrency = baseNorm,
                    ErrorMessage = $"Exchange rate provider '{provider}' returned HTTP {(int)response.StatusCode}."
                };
            }

            using var doc = JsonDocument.Parse(payload);
            var root = doc.RootElement;

            if (root.TryGetProperty("result", out var resultProp) &&
                resultProp.ValueKind == JsonValueKind.String &&
                string.Equals(resultProp.GetString(), "error", StringComparison.OrdinalIgnoreCase))
            {
                var errType = root.TryGetProperty("error-type", out var errProp) ? errProp.GetString() : "provider_error";
                return new ExchangeRateProviderResult
                {
                    Success = false,
                    ProviderName = provider,
                    BaseCurrency = baseNorm,
                    ErrorMessage = $"Exchange rate provider '{provider}' reported error: {errType}."
                };
            }

            JsonElement ratesElement;
            if (!root.TryGetProperty("rates", out ratesElement) &&
                !root.TryGetProperty("conversion_rates", out ratesElement))
            {
                return new ExchangeRateProviderResult
                {
                    Success = false,
                    ProviderName = provider,
                    BaseCurrency = baseNorm,
                    ErrorMessage = $"Exchange rate provider '{provider}' response did not contain a valid rates dictionary."
                };
            }

            if (ratesElement.ValueKind != JsonValueKind.Object)
            {
                return new ExchangeRateProviderResult
                {
                    Success = false,
                    ProviderName = provider,
                    BaseCurrency = baseNorm,
                    ErrorMessage = $"Exchange rate provider '{provider}' returned invalid rates structure."
                };
            }

            var targetFilter = targetCurrencies != null && targetCurrencies.Count > 0
                ? new HashSet<string>(targetCurrencies.Select(c => c.Trim().ToUpperInvariant()), StringComparer.OrdinalIgnoreCase)
                : null;

            var parsedRates = new Dictionary<string, decimal>(StringComparer.OrdinalIgnoreCase);
            foreach (var prop in ratesElement.EnumerateObject())
            {
                var code = prop.Name.Trim().ToUpperInvariant();
                if (targetFilter != null && !targetFilter.Contains(code)) continue;
                if (prop.Value.ValueKind == JsonValueKind.Number && prop.Value.TryGetDecimal(out var rateValue) && rateValue > 0m)
                {
                    parsedRates[code] = rateValue;
                }
            }

            return new ExchangeRateProviderResult
            {
                Success = parsedRates.Count > 0,
                ProviderName = provider,
                BaseCurrency = baseNorm,
                Rates = parsedRates,
                RetrievedAtUtc = DateTime.UtcNow,
                ErrorMessage = parsedRates.Count > 0 ? null : $"Exchange rate provider '{provider}' returned no positive rates."
            };
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException)
        {
            _logger.LogWarning(ex, "Failed fetching exchange rates from '{Provider}' for base {Base}", provider, baseNorm);
            return new ExchangeRateProviderResult
            {
                Success = false,
                ProviderName = provider,
                BaseCurrency = baseNorm,
                ErrorMessage = $"Failed to contact exchange rate provider '{provider}': {ex.Message}"
            };
        }
    }
}
