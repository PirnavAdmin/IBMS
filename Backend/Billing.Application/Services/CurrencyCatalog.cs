using Billing.Contracts.Currency;

namespace Billing.Application.Services;

public static class CurrencyCatalog
{
    public sealed record CurrencyMetadata(string Code, string Name, string Symbol, int DecimalPlaces);

    private static readonly List<CurrencyMetadata> Supported = new()
    {
        new("INR", "Indian Rupee", "₹", 2),
        new("USD", "US Dollar", "$", 2),
        new("EUR", "Euro", "€", 2),
        new("GBP", "British Pound", "£", 2),
        new("AED", "UAE Dirham", "د.إ", 2),
        new("AUD", "Australian Dollar", "A$", 2),
        new("CAD", "Canadian Dollar", "CA$", 2),
        new("SGD", "Singapore Dollar", "S$", 2),
        new("SAR", "Saudi Riyal", "﷼", 2),
        new("JPY", "Japanese Yen", "¥", 0),
        new("CHF", "Swiss Franc", "CHF", 2),
        new("CNY", "Chinese Yuan", "¥", 2),
        new("NZD", "New Zealand Dollar", "NZ$", 2),
        new("ZAR", "South African Rand", "R", 2),
        new("HKD", "Hong Kong Dollar", "HK$", 2),
        new("MYR", "Malaysian Ringgit", "RM", 2),
        new("THB", "Thai Baht", "฿", 2),
        new("IDR", "Indonesian Rupiah", "Rp", 2),
        new("KRW", "South Korean Won", "₩", 0),
        new("KWD", "Kuwaiti Dinar", "KD", 3),
        new("BHD", "Bahraini Dinar", "BD", 3),
        new("OMR", "Omani Rial", "OMR", 3),
        new("QAR", "Qatari Riyal", "QR", 2),
        new("BRL", "Brazilian Real", "R$", 2),
        new("MXN", "Mexican Peso", "MX$", 2),
        new("SEK", "Swedish Krona", "kr", 2),
        new("NOK", "Norwegian Krone", "kr", 2),
        new("DKK", "Danish Krone", "kr", 2),
        new("PLN", "Polish Zloty", "zł", 2),
        new("TRY", "Turkish Lira", "₺", 2),
        new("PHP", "Philippine Peso", "₱", 2),
        new("VND", "Vietnamese Dong", "₫", 0),
        new("LKR", "Sri Lankan Rupee", "Rs", 2),
        new("NPR", "Nepalese Rupee", "Rs", 2),
        new("BDT", "Bangladeshi Taka", "৳", 2),
        new("PKR", "Pakistani Rupee", "Rs", 2),
        new("EGP", "Egyptian Pound", "E£", 2),
        new("NGN", "Nigerian Naira", "₦", 2),
        new("KES", "Kenyan Shilling", "KSh", 2),
        new("ILS", "Israeli New Shekel", "₪", 2),
        new("TWD", "New Taiwan Dollar", "NT$", 2)
    };

    private static readonly Dictionary<string, CurrencyMetadata> ByCode =
        Supported.ToDictionary(c => c.Code, StringComparer.OrdinalIgnoreCase);

    public static IReadOnlyList<CurrencyMetadata> All => Supported;

    public static string Normalize(string? code, string fallback = "INR")
    {
        return string.IsNullOrWhiteSpace(code)
            ? fallback
            : code.Trim().ToUpperInvariant();
    }

    public static bool IsSupported(string? code)
    {
        if (string.IsNullOrWhiteSpace(code)) return false;
        var norm = code.Trim().ToUpperInvariant();
        if (ByCode.ContainsKey(norm)) return true;
        return norm.Length == 3 && norm.All(char.IsLetter);
    }

    public static CurrencyMetadata GetMetadata(string? code)
    {
        var norm = Normalize(code);
        if (ByCode.TryGetValue(norm, out var meta))
        {
            return meta;
        }
        return new CurrencyMetadata(norm, norm, norm, 2);
    }

    public static int GetDecimalPlaces(string? code) => GetMetadata(code).DecimalPlaces;

    public static string GetSymbol(string? code) => GetMetadata(code).Symbol;

    public static decimal Round(decimal amount, string? currencyCode)
    {
        var decimals = GetDecimalPlaces(currencyCode);
        return Math.Round(amount, decimals, MidpointRounding.AwayFromZero);
    }

    public static long ToMinorUnits(decimal amount, string? currencyCode)
    {
        var decimals = GetDecimalPlaces(currencyCode);
        var multiplier = decimals switch
        {
            0 => 1m,
            3 => 1000m,
            _ => 100m
        };
        return (long)Math.Round(amount * multiplier, 0, MidpointRounding.AwayFromZero);
    }

    public static List<CurrencyInfoDto> ToDtoList(string? baseCurrencyCode)
    {
        var baseNorm = Normalize(baseCurrencyCode);
        return Supported.Select(c => new CurrencyInfoDto
        {
            Code = c.Code,
            Name = c.Name,
            Symbol = c.Symbol,
            DecimalPlaces = c.DecimalPlaces,
            IsBaseCurrency = string.Equals(c.Code, baseNorm, StringComparison.OrdinalIgnoreCase)
        }).ToList();
    }
}
