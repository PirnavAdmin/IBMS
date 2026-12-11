using System.Text.RegularExpressions;

namespace Billing.Application.Services;

public static class CustomerIdentityNumberValidator
{
    public static bool IsValid(string? country, string? value)
    {
        if (string.IsNullOrWhiteSpace(country) || string.IsNullOrWhiteSpace(value)) return false;
        var id = Regex.Replace(value.Trim().ToUpperInvariant(), @"[\s.\-]", string.Empty);
        var countryKey = country.Trim().ToLowerInvariant();
        return countryKey switch
        {
            "algeria" => Regex.IsMatch(id, @"^\d{18}$"),
            "united kingdom" => Regex.IsMatch(id, @"^(?!BG|GB|NK|KN|TN|NT|ZZ)[A-CEGHJ-PR-TW-Z]{2}\d{6}[A-D]$"),
            "united states" => IsValidUsSsn(id),
            "canada" => id.Length == 9 && id.All(char.IsDigit) && IsLuhnValid(id),
            "australia" => IsValidAustralianTfn(id),
            "new zealand" => Regex.IsMatch(id, @"^\d{8,9}$"),
            "ireland" => Regex.IsMatch(id, @"^\d{7}[A-W](?:[A-IW])?$"),
            "germany" => Regex.IsMatch(id, @"^\d{11}$"),
            "austria" => Regex.IsMatch(id, @"^\d{9}$"),
            "france" => Regex.IsMatch(id, @"^\d{13}$"),
            "italy" => Regex.IsMatch(id, @"^(?:[A-Z]{6}[0-9LMNPQRSTUV]{2}[ABCDEHLMPRST][0-9LMNPQRSTUV]{2}[A-Z][0-9LMNPQRSTUV]{3}[A-Z]|\d{11})$"),
            "spain" => IsValidSpanishId(id),
            "netherlands" => IsValidDutchBsn(id),
            "belgium" => Regex.IsMatch(id, @"^\d{11}$"),
            "sweden" => Regex.IsMatch(id, @"^(?:\d{10}|\d{12})$"),
            "norway" => Regex.IsMatch(id, @"^\d{11}$"),
            "denmark" => Regex.IsMatch(id, @"^\d{10}$"),
            "finland" => Regex.IsMatch(id, @"^\d{6}[+\-ABCDEFUVWXY]\d{3}[0-9A-Y]$"),
            "portugal" => IsValidPortugueseNif(id),
            "poland" => IsValidPolishId(id),
            "greece" => Regex.IsMatch(id, @"^\d{9}$"),
            "switzerland" => Regex.IsMatch(id, @"^756\d{10}$"),
            "japan" => Regex.IsMatch(id, @"^\d{12}$"),
            "singapore" => Regex.IsMatch(id, @"^[STFGM]\d{7}[A-Z]$"),
            "israel" => id.Length == 9 && id.All(char.IsDigit) && IsLuhnValid(id),
            _ => Regex.IsMatch(id, @"^[A-Z0-9][A-Z0-9/]{3,63}$") && id.Any(char.IsDigit),
        };
    }

    private static bool IsValidUsSsn(string value) =>
        value.Length == 9 && value.All(char.IsDigit) &&
        !value.StartsWith("000", StringComparison.Ordinal) &&
        !value.StartsWith("666", StringComparison.Ordinal) &&
        value[0] != '9' && value.Substring(3, 2) != "00" && value.Substring(5, 4) != "0000";

    private static bool IsLuhnValid(string value)
    {
        var sum = 0;
        var doubleDigit = false;
        for (var index = value.Length - 1; index >= 0; index--)
        {
            var digit = value[index] - '0';
            if (doubleDigit)
            {
                digit *= 2;
                if (digit > 9) digit -= 9;
            }
            sum += digit;
            doubleDigit = !doubleDigit;
        }
        return sum % 10 == 0;
    }

    private static bool IsValidAustralianTfn(string value)
    {
        if (!value.All(char.IsDigit) || value.Length is not (8 or 9)) return false;
        var weights = value.Length == 8
            ? new[] { 10, 7, 8, 4, 6, 3, 5, 1 }
            : new[] { 1, 4, 3, 7, 5, 8, 6, 9, 10 };
        var sum = value.Select((digit, index) => (digit - '0') * weights[index]).Sum();
        return sum % 11 == 0;
    }

    private static bool IsValidSpanishId(string value)
    {
        const string letters = "TRWAGMYFPDXBNJZSQVHLCKE";
        var dni = Regex.Match(value, @"^(\d{8})([A-Z])$");
        var nie = Regex.Match(value, @"^([XYZ])(\d{7})([A-Z])$");
        if (dni.Success) return dni.Groups[2].Value[0] == letters[int.Parse(dni.Groups[1].Value) % 23];
        if (!nie.Success) return false;
        var prefix = nie.Groups[1].Value[0] switch { 'X' => '0', 'Y' => '1', _ => '2' };
        return nie.Groups[3].Value[0] == letters[int.Parse(prefix + nie.Groups[2].Value) % 23];
    }

    private static bool IsValidDutchBsn(string value)
    {
        if (!Regex.IsMatch(value, @"^\d{8,9}$")) return false;
        var padded = value.PadLeft(9, '0');
        var sum = Enumerable.Range(0, 8).Sum(index => (padded[index] - '0') * (9 - index)) - (padded[8] - '0');
        return sum % 11 == 0;
    }

    private static bool IsValidPortugueseNif(string value)
    {
        if (!Regex.IsMatch(value, @"^\d{9}$")) return false;
        var sum = Enumerable.Range(0, 8).Sum(index => (value[index] - '0') * (9 - index));
        var checkDigit = 11 - sum % 11;
        return value[8] - '0' == (checkDigit >= 10 ? 0 : checkDigit);
    }

    private static bool IsValidPolishId(string value)
    {
        if (Regex.IsMatch(value, @"^\d{11}$"))
        {
            var weights = new[] { 1, 3, 7, 9, 1, 3, 7, 9, 1, 3 };
            var check = weights.Select((weight, index) => weight * (value[index] - '0')).Sum() % 10;
            return (10 - check) % 10 == value[10] - '0';
        }
        if (Regex.IsMatch(value, @"^\d{10}$"))
        {
            var weights = new[] { 6, 5, 7, 2, 3, 4, 5, 6, 7 };
            return weights.Select((weight, index) => weight * (value[index] - '0')).Sum() % 11 == value[9] - '0';
        }
        return false;
    }
}
