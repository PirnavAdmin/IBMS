using Billing.Contracts;
using Billing.Contracts.Currency;

namespace Billing.Application.Interfaces;

public interface ICurrencyService
{
    Task<ApiResponse<List<CurrencyInfoDto>>> GetSupportedCurrenciesAsync(int tenantId);
    Task<ApiResponse<CompanyCurrencySettingsDto>> GetCompanyCurrencySettingsAsync(int tenantId);
    Task<ApiResponse<CompanyCurrencySettingsDto>> UpdateCompanyBaseCurrencyAsync(int tenantId, UpdateCompanyCurrencySettingsRequest request, string? updatedBy = null);
    Task<string> ResolveBaseCurrencyAsync(int tenantId, CancellationToken cancellationToken = default);
    Task<ApiResponse<List<ExchangeRateDto>>> GetExchangeRatesAsync(int tenantId, string? baseCurrency = null);
    Task<ApiResponse<ExchangeRateDto>> GetExchangeRateAsync(int tenantId, string fromCurrency, string toCurrency, bool forceRefresh = false, CancellationToken cancellationToken = default);
    Task<ApiResponse<List<ExchangeRateDto>>> RefreshExchangeRatesAsync(int tenantId, RefreshExchangeRatesRequest? request = null, string? requestedBy = null);
    Task<ApiResponse<ConvertCurrencyResponse>> ConvertAmountAsync(int tenantId, ConvertCurrencyRequest request);

    decimal ConvertDecimal(decimal amount, decimal exchangeRate, string targetCurrency);
    decimal ReverseConvertDecimal(decimal foreignAmount, decimal exchangeRate, string baseCurrency);
    decimal RoundForCurrency(decimal amount, string currencyCode);
    int GetDecimalPlaces(string currencyCode);
    string GetCurrencySymbol(string currencyCode);
    bool IsSupportedCurrency(string currencyCode);
}
