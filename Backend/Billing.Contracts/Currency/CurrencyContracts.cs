using System.ComponentModel.DataAnnotations;

namespace Billing.Contracts.Currency;

public class CurrencyInfoDto
{
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Symbol { get; set; } = string.Empty;
    public int DecimalPlaces { get; set; } = 2;
    public bool IsBaseCurrency { get; set; }
}

public class ExchangeRateDto
{
    public int Id { get; set; }
    public int TenantId { get; set; }
    public string BaseCurrency { get; set; } = "INR";
    public string TargetCurrency { get; set; } = string.Empty;
    public decimal Rate { get; set; }
    public decimal ReverseRate { get; set; }
    public string Provider { get; set; } = string.Empty;
    public DateTime RetrievedAtUtc { get; set; }
    public DateTime LastUpdatedAtUtc { get; set; }
    public bool IsCached { get; set; }
}

public class ConvertCurrencyRequest
{
    [Required]
    public string FromCurrency { get; set; } = "INR";

    [Required]
    public string ToCurrency { get; set; } = "USD";

    [Range(0, 1000000000000)]
    public decimal Amount { get; set; }

    public bool ForceRefresh { get; set; }
}

public class ConvertCurrencyResponse
{
    public string FromCurrency { get; set; } = string.Empty;
    public string ToCurrency { get; set; } = string.Empty;
    public decimal OriginalAmount { get; set; }
    public decimal ConvertedAmount { get; set; }
    public decimal ExchangeRate { get; set; }
    public int TargetDecimalPlaces { get; set; } = 2;
    public string Provider { get; set; } = string.Empty;
    public DateTime RateTimestampUtc { get; set; }
}

public class CompanyCurrencySettingsDto
{
    public int TenantId { get; set; }
    public string BaseCurrencyCode { get; set; } = "INR";
    public string BaseCurrencySymbol { get; set; } = "₹";
    public int BaseCurrencyDecimalPlaces { get; set; } = 2;
    public string ExchangeRateProvider { get; set; } = string.Empty;
    public int CacheDurationMinutes { get; set; }
    public DateTime? UpdatedAtUtc { get; set; }
}

public class UpdateCompanyCurrencySettingsRequest
{
    [Required]
    [StringLength(10, MinimumLength = 3)]
    public string BaseCurrencyCode { get; set; } = "INR";
}

public class RefreshExchangeRatesRequest
{
    public string? BaseCurrency { get; set; }
    public List<string>? TargetCurrencies { get; set; }
}

public class CustomerCurrencyDto
{
    public int CustomerId { get; set; }
    public string PreferredCurrencyCode { get; set; } = "INR";
    public string CompanyBaseCurrencyCode { get; set; } = "INR";
    public string Symbol { get; set; } = "₹";
    public int DecimalPlaces { get; set; } = 2;
    public decimal? CurrentExchangeRate { get; set; }
    public string? ExchangeRateProvider { get; set; }
    public DateTime? ExchangeRateTimestamp { get; set; }
}

public class DocumentCurrencyDetailsDto
{
    public int DocumentId { get; set; }
    public string DocumentType { get; set; } = string.Empty;
    public string DocumentNumber { get; set; } = string.Empty;
    public string BaseCurrencyCode { get; set; } = "INR";
    public string CurrencyCode { get; set; } = "INR";
    public string CurrencySymbol { get; set; } = "₹";
    public int DecimalPlaces { get; set; } = 2;
    public decimal ExchangeRate { get; set; } = 1m;
    public decimal OriginalSubtotal { get; set; }
    public decimal ConvertedSubtotal { get; set; }
    public decimal OriginalDiscountAmount { get; set; }
    public decimal ConvertedDiscountAmount { get; set; }
    public decimal OriginalTaxAmount { get; set; }
    public decimal ConvertedTaxAmount { get; set; }
    public decimal OriginalChargesAmount { get; set; }
    public decimal ConvertedChargesAmount { get; set; }
    public decimal OriginalGrandTotal { get; set; }
    public decimal ConvertedGrandTotal { get; set; }
    public string? ExchangeRateProvider { get; set; }
    public DateTime? ExchangeRateTimestamp { get; set; }
    public bool IsRateFrozen { get; set; }
}
