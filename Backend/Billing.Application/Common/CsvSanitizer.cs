using System.Globalization;

namespace Billing.Application.Common;

/// <summary>
/// Sanitizes cell values against CSV/spreadsheet formula injection (=, +, -, @, tab, CR)
/// and formats values for safe RFC 4180 CSV output.
/// </summary>
public static class CsvSanitizer
{
    public static string SanitizeFormula(string? value)
    {
        if (string.IsNullOrEmpty(value))
            return string.Empty;

        var trimmed = value.TrimStart(' ', '\t', '\r', '\n');
        var firstChar = value[0];
        var firstNonWsChar = trimmed.Length > 0 ? trimmed[0] : '\0';

        if (firstChar is '=' or '@' or '\t' or '\r' ||
            firstNonWsChar is '=' or '@' ||
            ((firstChar is '+' or '-') && !decimal.TryParse(value, NumberStyles.Any, CultureInfo.InvariantCulture, out _)) ||
            ((firstNonWsChar is '+' or '-') && !decimal.TryParse(trimmed, NumberStyles.Any, CultureInfo.InvariantCulture, out _)))
        {
            return "'" + value;
        }

        return value;
    }

    public static string EscapeQuotedContent(string? value)
    {
        var sanitized = SanitizeFormula(value);
        return sanitized.Replace("\"", "\"\"", StringComparison.Ordinal);
    }
}
