using System.Security.Cryptography;
using System.Text;

namespace Billing.Application.Common;

public static class SubscriptionRenewalTokenHelper
{
    private static string GetSigningKey() =>
        Environment.GetEnvironmentVariable("IBMS_SUBSCRIPTION_RENEWAL_KEY")
        ?? Environment.GetEnvironmentVariable("JWT_KEY")
        ?? "IBMS_Subscription_Renewal_Signing_Key_2026_Secure";

    public static string GenerateToken(int subscriptionId, int tenantId, int customerId, DateTime? expiresAtUtc = null)
    {
        var exp = new DateTimeOffset(expiresAtUtc ?? DateTime.UtcNow.AddDays(14)).ToUnixTimeSeconds();
        var payload = $"{subscriptionId}|{tenantId}|{customerId}|{exp}";
        var payloadB64 = Base64UrlEncode(Encoding.UTF8.GetBytes(payload));
        var sigB64 = Base64UrlEncode(ComputeHmac(payloadB64));
        return $"{payloadB64}.{sigB64}";
    }

    public static bool TryValidateToken(
        string token,
        out int subscriptionId,
        out int tenantId,
        out int customerId,
        out string error)
    {
        subscriptionId = 0;
        tenantId = 0;
        customerId = 0;
        error = string.Empty;

        if (string.IsNullOrWhiteSpace(token))
        {
            error = "Renewal token is required.";
            return false;
        }

        var parts = token.Split('.');
        if (parts.Length != 2)
        {
            error = "Invalid renewal link.";
            return false;
        }

        var expectedSig = ComputeHmac(parts[0]);
        byte[] actualSig;
        try
        {
            actualSig = Base64UrlDecode(parts[1]);
        }
        catch
        {
            error = "Invalid renewal link.";
            return false;
        }

        if (!CryptographicOperations.FixedTimeEquals(expectedSig, actualSig))
        {
            error = "Invalid or tampered renewal link.";
            return false;
        }

        try
        {
            var payload = Encoding.UTF8.GetString(Base64UrlDecode(parts[0]));
            var fields = payload.Split('|');
            if (fields.Length != 4 ||
                !int.TryParse(fields[0], out subscriptionId) ||
                !int.TryParse(fields[1], out tenantId) ||
                !int.TryParse(fields[2], out customerId) ||
                !long.TryParse(fields[3], out var expUnix))
            {
                error = "Malformed renewal token.";
                return false;
            }

            if (DateTimeOffset.FromUnixTimeSeconds(expUnix) < DateTimeOffset.UtcNow)
            {
                error = "This renewal link has expired. Please request a new renewal invoice from your administrator.";
                return false;
            }

            return true;
        }
        catch
        {
            error = "Malformed renewal token.";
            return false;
        }
    }

    private static byte[] ComputeHmac(string payloadB64)
    {
        using var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(GetSigningKey()));
        return hmac.ComputeHash(Encoding.UTF8.GetBytes(payloadB64));
    }

    private static string Base64UrlEncode(byte[] data) =>
        Convert.ToBase64String(data).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    private static byte[] Base64UrlDecode(string input)
    {
        var padded = input.Replace('-', '+').Replace('_', '/');
        switch (padded.Length % 4)
        {
            case 2: padded += "=="; break;
            case 3: padded += "="; break;
        }
        return Convert.FromBase64String(padded);
    }
}
