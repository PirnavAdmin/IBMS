using Billing.Application.Interfaces;
using Billing.Contracts;
using Billing.Contracts.Currency;
using Billing.Domain.Entities;

namespace Billing.Application.Services;

public class CurrencyService : ICurrencyService
{
    private readonly ITenantRepository _tenantRepository;
    private readonly IExchangeRateRepository _exchangeRateRepository;
    private readonly IExchangeRateProvider _exchangeRateProvider;
    private readonly IAuditLogRepository? _auditLogRepository;

    public CurrencyService(
        ITenantRepository tenantRepository,
        IExchangeRateRepository exchangeRateRepository,
        IExchangeRateProvider exchangeRateProvider,
        IAuditLogRepository? auditLogRepository = null)
    {
        _tenantRepository = tenantRepository;
        _exchangeRateRepository = exchangeRateRepository;
        _exchangeRateProvider = exchangeRateProvider;
        _auditLogRepository = auditLogRepository;
    }

    public async Task<string> ResolveBaseCurrencyAsync(int tenantId, CancellationToken cancellationToken = default)
    {
        if (tenantId <= 0) return "INR";
        var tenant = await _tenantRepository.GetByIdAsync(tenantId);
        return tenant?.GetBaseCurrency() ?? "INR";
    }

    public async Task<ApiResponse<List<CurrencyInfoDto>>> GetSupportedCurrenciesAsync(int tenantId)
    {
        var baseCode = await ResolveBaseCurrencyAsync(tenantId);
        return ApiResponse<List<CurrencyInfoDto>>.Ok(CurrencyCatalog.ToDtoList(baseCode));
    }

    public async Task<ApiResponse<CompanyCurrencySettingsDto>> GetCompanyCurrencySettingsAsync(int tenantId)
    {
        if (tenantId <= 0)
            return ApiResponse<CompanyCurrencySettingsDto>.Fail("Invalid tenant identifier", "Tenant ID must be greater than 0.");

        var tenant = await _tenantRepository.GetByIdAsync(tenantId);
        if (tenant == null)
            return ApiResponse<CompanyCurrencySettingsDto>.Fail("Tenant not found", $"Organization with ID {tenantId} was not found.");

        var baseCode = tenant.GetBaseCurrency();
        return ApiResponse<CompanyCurrencySettingsDto>.Ok(new CompanyCurrencySettingsDto
        {
            TenantId = tenantId,
            BaseCurrencyCode = baseCode,
            BaseCurrencySymbol = CurrencyCatalog.GetSymbol(baseCode),
            BaseCurrencyDecimalPlaces = CurrencyCatalog.GetDecimalPlaces(baseCode),
            ExchangeRateProvider = _exchangeRateProvider.ProviderName,
            CacheDurationMinutes = _exchangeRateProvider.CacheDurationMinutes,
            UpdatedAtUtc = tenant.UpdatedAtUtc
        });
    }

    public async Task<ApiResponse<CompanyCurrencySettingsDto>> UpdateCompanyBaseCurrencyAsync(
        int tenantId,
        UpdateCompanyCurrencySettingsRequest request,
        string? updatedBy = null)
    {
        if (tenantId <= 0)
            return ApiResponse<CompanyCurrencySettingsDto>.Fail("Invalid tenant identifier", "Tenant ID must be greater than 0.");

        if (request == null || !CurrencyCatalog.IsSupported(request.BaseCurrencyCode))
        {
            return ApiResponse<CompanyCurrencySettingsDto>.Fail(
                "Unsupported currency code",
                $"Currency '{request?.BaseCurrencyCode}' is not a valid ISO currency code.",
                "INVALID_CURRENCY");
        }

        var tenant = await _tenantRepository.GetByIdAsync(tenantId);
        if (tenant == null)
            return ApiResponse<CompanyCurrencySettingsDto>.Fail("Tenant not found", $"Organization with ID {tenantId} was not found.");

        var previous = tenant.GetBaseCurrency();
        var next = CurrencyCatalog.Normalize(request.BaseCurrencyCode);

        tenant.BaseCurrencyCode = next;
        tenant.UpdatedAtUtc = DateTime.UtcNow;
        await _tenantRepository.UpdateAsync(tenant);

        if (_auditLogRepository != null && !string.Equals(previous, next, StringComparison.OrdinalIgnoreCase))
        {
            try
            {
                await _auditLogRepository.AddAsync(new AuditLog
                {
                    TenantId = tenantId,
                    EntityName = "Tenant",
                    EntityId = tenantId.ToString(),
                    Action = "BaseCurrencyUpdated",
                    UserName = updatedBy ?? "system",
                    Changes = $"Company base currency changed from {previous} to {next}.",
                    Timestamp = DateTime.UtcNow
                });
            }
            catch
            {
                // Non-blocking audit log
            }
        }

        return await GetCompanyCurrencySettingsAsync(tenantId);
    }

    public async Task<ApiResponse<List<ExchangeRateDto>>> GetExchangeRatesAsync(int tenantId, string? baseCurrency = null)
    {
        if (tenantId <= 0)
            return ApiResponse<List<ExchangeRateDto>>.Fail("Invalid tenant identifier", "Tenant ID must be greater than 0.");

        var resolvedBase = string.IsNullOrWhiteSpace(baseCurrency)
            ? await ResolveBaseCurrencyAsync(tenantId)
            : CurrencyCatalog.Normalize(baseCurrency);

        var rows = await _exchangeRateRepository.GetAllForTenantAsync(tenantId, resolvedBase);
        var cacheTtl = TimeSpan.FromMinutes(Math.Max(1, _exchangeRateProvider.CacheDurationMinutes));
        var now = DateTime.UtcNow;

        var dtos = rows.Select(r => MapRateDto(r, now - r.LastUpdatedAtUtc <= cacheTtl)).ToList();
        return ApiResponse<List<ExchangeRateDto>>.Ok(dtos);
    }

    public async Task<ApiResponse<ExchangeRateDto>> GetExchangeRateAsync(
        int tenantId,
        string fromCurrency,
        string toCurrency,
        bool forceRefresh = false,
        CancellationToken cancellationToken = default)
    {
        if (tenantId <= 0)
            return ApiResponse<ExchangeRateDto>.Fail("Invalid tenant identifier", "Tenant ID must be greater than 0.");

        if (!CurrencyCatalog.IsSupported(fromCurrency))
            return ApiResponse<ExchangeRateDto>.Fail("Invalid source currency", $"Unsupported currency code '{fromCurrency}'.", "INVALID_CURRENCY");

        if (!CurrencyCatalog.IsSupported(toCurrency))
            return ApiResponse<ExchangeRateDto>.Fail("Invalid target currency", $"Unsupported currency code '{toCurrency}'.", "INVALID_CURRENCY");

        var from = CurrencyCatalog.Normalize(fromCurrency);
        var to = CurrencyCatalog.Normalize(toCurrency);

        if (string.Equals(from, to, StringComparison.OrdinalIgnoreCase))
        {
            var now = DateTime.UtcNow;
            return ApiResponse<ExchangeRateDto>.Ok(new ExchangeRateDto
            {
                Id = 0,
                TenantId = tenantId,
                BaseCurrency = from,
                TargetCurrency = to,
                Rate = 1m,
                ReverseRate = 1m,
                Provider = "Identity",
                RetrievedAtUtc = now,
                LastUpdatedAtUtc = now,
                IsCached = true
            });
        }

        var cacheTtl = TimeSpan.FromMinutes(Math.Max(1, _exchangeRateProvider.CacheDurationMinutes));
        if (!forceRefresh)
        {
            var cached = await _exchangeRateRepository.GetRateAsync(tenantId, from, to, cancellationToken);
            if (cached != null && cached.Rate > 0m && DateTime.UtcNow - cached.LastUpdatedAtUtc <= cacheTtl)
            {
                return ApiResponse<ExchangeRateDto>.Ok(MapRateDto(cached, isCached: true));
            }
        }

        var targets = CurrencyCatalog.All.Select(c => c.Code).Append(to).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        var providerResult = await _exchangeRateProvider.FetchRatesAsync(from, targets, cancellationToken);
        if (!providerResult.Success)
        {
            return ApiResponse<ExchangeRateDto>.Fail(
                "Exchange rate service unavailable",
                providerResult.ErrorMessage ?? $"Unable to retrieve live exchange rate for {from} -> {to}.",
                "EXCHANGE_RATE_UNAVAILABLE");
        }

        var validRates = providerResult.Rates
            .Where(kv => CurrencyCatalog.IsSupported(kv.Key) && kv.Value > 0m)
            .ToDictionary(kv => CurrencyCatalog.Normalize(kv.Key), kv => kv.Value, StringComparer.OrdinalIgnoreCase);

        if (!validRates.TryGetValue(to, out var targetRate) || targetRate <= 0m)
        {
            return ApiResponse<ExchangeRateDto>.Fail(
                "Exchange rate unavailable",
                $"Exchange rate provider '{providerResult.ProviderName}' did not return a valid positive rate for {from} -> {to}.",
                "EXCHANGE_RATE_UNAVAILABLE");
        }

        var persisted = await _exchangeRateRepository.UpsertRatesAsync(
            tenantId,
            from,
            providerResult.ProviderName,
            validRates,
            providerResult.RetrievedAtUtc,
            cancellationToken);

        var matched = persisted.FirstOrDefault(r => string.Equals(r.TargetCurrency, to, StringComparison.OrdinalIgnoreCase));
        if (matched != null)
        {
            return ApiResponse<ExchangeRateDto>.Ok(MapRateDto(matched, isCached: false));
        }

        return ApiResponse<ExchangeRateDto>.Ok(new ExchangeRateDto
        {
            TenantId = tenantId,
            BaseCurrency = from,
            TargetCurrency = to,
            Rate = targetRate,
            ReverseRate = Math.Round(1m / targetRate, 8, MidpointRounding.AwayFromZero),
            Provider = providerResult.ProviderName,
            RetrievedAtUtc = providerResult.RetrievedAtUtc,
            LastUpdatedAtUtc = providerResult.RetrievedAtUtc,
            IsCached = false
        });
    }

    public async Task<ApiResponse<List<ExchangeRateDto>>> RefreshExchangeRatesAsync(
        int tenantId,
        RefreshExchangeRatesRequest? request = null,
        string? requestedBy = null)
    {
        if (tenantId <= 0)
            return ApiResponse<List<ExchangeRateDto>>.Fail("Invalid tenant identifier", "Tenant ID must be greater than 0.");

        var baseCode = !string.IsNullOrWhiteSpace(request?.BaseCurrency)
            ? CurrencyCatalog.Normalize(request.BaseCurrency)
            : await ResolveBaseCurrencyAsync(tenantId);

        if (!CurrencyCatalog.IsSupported(baseCode))
            return ApiResponse<List<ExchangeRateDto>>.Fail("Invalid base currency", $"Unsupported currency code '{baseCode}'.", "INVALID_CURRENCY");

        var targets = request?.TargetCurrencies is { Count: > 0 }
            ? request.TargetCurrencies.Where(CurrencyCatalog.IsSupported).Select(c => CurrencyCatalog.Normalize(c)).Distinct(StringComparer.OrdinalIgnoreCase).ToList()
            : CurrencyCatalog.All.Select(c => c.Code).Where(c => !string.Equals(c, baseCode, StringComparison.OrdinalIgnoreCase)).ToList();

        var providerResult = await _exchangeRateProvider.FetchRatesAsync(baseCode, targets);
        if (!providerResult.Success)
        {
            return ApiResponse<List<ExchangeRateDto>>.Fail(
                "Exchange rate refresh failed",
                providerResult.ErrorMessage ?? $"Unable to refresh exchange rates from '{_exchangeRateProvider.ProviderName}'.",
                "EXCHANGE_RATE_UNAVAILABLE");
        }

        var filteredRates = providerResult.Rates
            .Where(kv => CurrencyCatalog.IsSupported(kv.Key) && kv.Value > 0m)
            .Where(kv => targets.Contains(CurrencyCatalog.Normalize(kv.Key), StringComparer.OrdinalIgnoreCase))
            .ToDictionary(kv => CurrencyCatalog.Normalize(kv.Key), kv => kv.Value, StringComparer.OrdinalIgnoreCase);

        if (filteredRates.Count == 0)
        {
            return ApiResponse<List<ExchangeRateDto>>.Fail(
                "No valid exchange rates returned",
                $"Provider '{providerResult.ProviderName}' did not return any valid target currency rates for {baseCode}.",
                "EXCHANGE_RATE_UNAVAILABLE");
        }

        var saved = await _exchangeRateRepository.UpsertRatesAsync(
            tenantId,
            baseCode,
            providerResult.ProviderName,
            filteredRates,
            providerResult.RetrievedAtUtc);

        if (_auditLogRepository != null)
        {
            try
            {
                await _auditLogRepository.AddAsync(new AuditLog
                {
                    TenantId = tenantId,
                    EntityName = "ExchangeRate",
                    EntityId = baseCode,
                    Action = "Refreshed",
                    UserName = requestedBy ?? "system",
                    Changes = $"Refreshed {saved.Count} exchange rates for base currency {baseCode} via {providerResult.ProviderName}.",
                    Timestamp = DateTime.UtcNow
                });
            }
            catch
            {
                // Non-blocking audit log
            }
        }

        return ApiResponse<List<ExchangeRateDto>>.Ok(
            saved.Select(r => MapRateDto(r, isCached: false)).ToList(),
            $"Refreshed {saved.Count} exchange rates for {baseCode}.");
    }

    public async Task<ApiResponse<ConvertCurrencyResponse>> ConvertAmountAsync(int tenantId, ConvertCurrencyRequest request)
    {
        if (request == null)
            return ApiResponse<ConvertCurrencyResponse>.Fail("Invalid request", "Conversion request cannot be null.");

        if (request.Amount < 0m)
            return ApiResponse<ConvertCurrencyResponse>.Fail("Invalid amount", "Amount cannot be negative.");

        var rateResp = await GetExchangeRateAsync(tenantId, request.FromCurrency, request.ToCurrency, request.ForceRefresh);
        if (!rateResp.Success || rateResp.Data == null)
            return ApiResponse<ConvertCurrencyResponse>.Fail(rateResp.Message, rateResp.Errors, rateResp.ErrorCode);

        var to = CurrencyCatalog.Normalize(request.ToCurrency);
        var from = CurrencyCatalog.Normalize(request.FromCurrency);
        var converted = ConvertDecimal(request.Amount, rateResp.Data.Rate, to);

        return ApiResponse<ConvertCurrencyResponse>.Ok(new ConvertCurrencyResponse
        {
            FromCurrency = from,
            ToCurrency = to,
            OriginalAmount = CurrencyCatalog.Round(request.Amount, from),
            ConvertedAmount = converted,
            ExchangeRate = rateResp.Data.Rate,
            TargetDecimalPlaces = CurrencyCatalog.GetDecimalPlaces(to),
            Provider = rateResp.Data.Provider,
            RateTimestampUtc = rateResp.Data.LastUpdatedAtUtc
        });
    }

    public decimal ConvertDecimal(decimal amount, decimal exchangeRate, string targetCurrency)
    {
        if (exchangeRate <= 0m)
            throw new InvalidOperationException("Exchange rate must be greater than zero.");

        return CurrencyCatalog.Round(amount * exchangeRate, targetCurrency);
    }

    public decimal ReverseConvertDecimal(decimal foreignAmount, decimal exchangeRate, string baseCurrency)
    {
        if (exchangeRate <= 0m)
            throw new InvalidOperationException("Exchange rate must be greater than zero.");

        return CurrencyCatalog.Round(foreignAmount / exchangeRate, baseCurrency);
    }

    public decimal RoundForCurrency(decimal amount, string currencyCode) => CurrencyCatalog.Round(amount, currencyCode);

    public int GetDecimalPlaces(string currencyCode) => CurrencyCatalog.GetDecimalPlaces(currencyCode);

    public string GetCurrencySymbol(string currencyCode) => CurrencyCatalog.GetSymbol(currencyCode);

    public bool IsSupportedCurrency(string currencyCode) => CurrencyCatalog.IsSupported(currencyCode);

    private static ExchangeRateDto MapRateDto(ExchangeRate rate, bool isCached) => new()
    {
        Id = rate.Id,
        TenantId = rate.TenantId,
        BaseCurrency = rate.BaseCurrency,
        TargetCurrency = rate.TargetCurrency,
        Rate = rate.Rate,
        ReverseRate = rate.Rate > 0m ? Math.Round(1m / rate.Rate, 8, MidpointRounding.AwayFromZero) : 0m,
        Provider = rate.Provider,
        RetrievedAtUtc = rate.RetrievedAtUtc,
        LastUpdatedAtUtc = rate.LastUpdatedAtUtc,
        IsCached = isCached
    };
}
