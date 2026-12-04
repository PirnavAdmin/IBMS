namespace Billing.Application.Common;

using System;
using System.Net;
using System.Net.Sockets;
using System.Threading;

/// <summary>
/// Resolves public / network reachable base URLs for the frontend portal and backend API.
/// Prefers active request/forwarded/tunnel origins so quotation decision links and Pay Online links
/// remain reachable for teammates and external customers, with LAN IP fallback for localhost.
/// </summary>
public static class AppUrlResolver
{
    private static string? _configuredFrontendUrl;
    private static string? _configuredApiUrl;
    private static volatile string? _observedPublicFrontendUrl;
    private static volatile string? _observedPublicApiUrl;
    private static readonly AsyncLocal<RequestUrlScope?> _requestUrls = new();

    private sealed record RequestUrlScope(string? FrontendUrl, string? ApiUrl);

    private sealed class ScopeHandle : IDisposable
    {
        private readonly RequestUrlScope? _previous;
        private bool _disposed;

        public ScopeHandle(RequestUrlScope? previous)
        {
            _previous = previous;
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _requestUrls.Value = _previous;
        }
    }

    public static void Configure(string? frontendUrl, string? apiUrl)
    {
        _configuredFrontendUrl = !string.IsNullOrWhiteSpace(frontendUrl) ? frontendUrl.TrimEnd('/') : null;
        _configuredApiUrl = !string.IsNullOrWhiteSpace(apiUrl) ? apiUrl.TrimEnd('/') : null;
    }

    public static IDisposable UseRequestUrls(string? frontendUrl, string? apiUrl)
    {
        var previous = _requestUrls.Value;
        _requestUrls.Value = new RequestUrlScope(
            NormalizeOrigin(frontendUrl),
            NormalizeOrigin(apiUrl));
        return new ScopeHandle(previous);
    }

    public static void RecordObservedPublicUrls(string? frontendUrl, string? apiUrl)
    {
        var normalizedFrontend = NormalizeOrigin(frontendUrl);
        if (!string.IsNullOrWhiteSpace(normalizedFrontend) && !IsLoopbackOrigin(normalizedFrontend))
        {
            _observedPublicFrontendUrl = normalizedFrontend;
        }

        var normalizedApi = NormalizeOrigin(apiUrl);
        if (!string.IsNullOrWhiteSpace(normalizedApi) && !IsLoopbackOrigin(normalizedApi))
        {
            _observedPublicApiUrl = normalizedApi;
        }
    }

    public static string? ExtractOrigin(string? urlOrHeaderValue)
    {
        if (string.IsNullOrWhiteSpace(urlOrHeaderValue)) return null;
        var candidate = urlOrHeaderValue.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)[0];
        if (!Uri.TryCreate(candidate, UriKind.Absolute, out var uri)) return null;
        if (!string.Equals(uri.Scheme, "http", StringComparison.OrdinalIgnoreCase) &&
            !string.Equals(uri.Scheme, "https", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }
        return uri.GetLeftPart(UriPartial.Authority).TrimEnd('/');
    }

    public static bool IsLoopbackHost(string? host)
    {
        if (string.IsNullOrWhiteSpace(host)) return true;
        var clean = host.Trim().Trim('[', ']');
        var colonIdx = clean.IndexOf(':');
        if (colonIdx > 0 && !clean.Contains("::"))
        {
            clean = clean[..colonIdx];
        }

        if (string.Equals(clean, "localhost", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(clean, "127.0.0.1", StringComparison.Ordinal) ||
            string.Equals(clean, "::1", StringComparison.Ordinal) ||
            string.Equals(clean, "0.0.0.0", StringComparison.Ordinal))
        {
            return true;
        }

        return IPAddress.TryParse(clean, out var ip) && IPAddress.IsLoopback(ip);
    }

    public static bool IsLoopbackOrigin(string? origin)
    {
        if (string.IsNullOrWhiteSpace(origin)) return true;
        return !Uri.TryCreate(origin, UriKind.Absolute, out var uri) || IsLoopbackHost(uri.Host);
    }

    private static string? NormalizeOrigin(string? url)
    {
        var origin = ExtractOrigin(url);
        return origin ?? (string.IsNullOrWhiteSpace(url) ? null : url.Trim().TrimEnd('/'));
    }

    public static string GetFrontendBaseUrl()
    {
        var scoped = _requestUrls.Value?.FrontendUrl;
        if (!string.IsNullOrWhiteSpace(scoped) && !IsLoopbackOrigin(scoped))
        {
            return scoped;
        }

        if (!string.IsNullOrWhiteSpace(_configuredFrontendUrl))
        {
            if (!_configuredFrontendUrl.Contains("localhost", StringComparison.OrdinalIgnoreCase) &&
                !_configuredFrontendUrl.Contains("127.0.0.1"))
            {
                return _configuredFrontendUrl;
            }
        }

        var env = Environment.GetEnvironmentVariable("APP_FRONTEND_URL");
        if (!string.IsNullOrWhiteSpace(env))
        {
            if (!env.Contains("localhost", StringComparison.OrdinalIgnoreCase) &&
                !env.Contains("127.0.0.1"))
            {
                return env.TrimEnd('/');
            }
        }

        var observed = _observedPublicFrontendUrl;
        if (!string.IsNullOrWhiteSpace(observed))
        {
            return observed;
        }

        if (!string.IsNullOrWhiteSpace(_configuredFrontendUrl))
        {
            return _configuredFrontendUrl
                .Replace("localhost", GetLocalLanIp(), StringComparison.OrdinalIgnoreCase)
                .Replace("127.0.0.1", GetLocalLanIp());
        }

        if (!string.IsNullOrWhiteSpace(env))
        {
            return env.TrimEnd('/')
                .Replace("localhost", GetLocalLanIp(), StringComparison.OrdinalIgnoreCase)
                .Replace("127.0.0.1", GetLocalLanIp());
        }

        return $"http://{GetLocalLanIp()}:3000";
    }

    public static string GetApiBaseUrl()
    {
        var scoped = _requestUrls.Value?.ApiUrl;
        if (!string.IsNullOrWhiteSpace(scoped) && !IsLoopbackOrigin(scoped))
        {
            return scoped;
        }

        if (!string.IsNullOrWhiteSpace(_configuredApiUrl))
        {
            if (!_configuredApiUrl.Contains("localhost", StringComparison.OrdinalIgnoreCase) &&
                !_configuredApiUrl.Contains("127.0.0.1"))
            {
                return _configuredApiUrl;
            }
        }

        var env = Environment.GetEnvironmentVariable("APP_API_URL");
        if (!string.IsNullOrWhiteSpace(env))
        {
            if (!env.Contains("localhost", StringComparison.OrdinalIgnoreCase) &&
                !env.Contains("127.0.0.1"))
            {
                return env.TrimEnd('/');
            }
        }

        var observed = _observedPublicApiUrl;
        if (!string.IsNullOrWhiteSpace(observed))
        {
            return observed;
        }

        if (!string.IsNullOrWhiteSpace(_configuredApiUrl))
        {
            return _configuredApiUrl
                .Replace("localhost", GetLocalLanIp(), StringComparison.OrdinalIgnoreCase)
                .Replace("127.0.0.1", GetLocalLanIp());
        }

        if (!string.IsNullOrWhiteSpace(env))
        {
            return env.TrimEnd('/')
                .Replace("localhost", GetLocalLanIp(), StringComparison.OrdinalIgnoreCase)
                .Replace("127.0.0.1", GetLocalLanIp());
        }

        return $"http://{GetLocalLanIp()}:5271";
    }

    public static string GetLocalLanIp()
    {
        try
        {
            using var socket = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, 0);
            socket.Connect("8.8.8.8", 65530);
            if (socket.LocalEndPoint is IPEndPoint endPoint)
            {
                var ip = endPoint.Address.ToString();
                if (!string.IsNullOrWhiteSpace(ip) && !ip.StartsWith("127."))
                {
                    return ip;
                }
            }
        }
        catch { }

        try
        {
            var host = Dns.GetHostEntry(Dns.GetHostName());
            foreach (var ip in host.AddressList)
            {
                if (ip.AddressFamily == AddressFamily.InterNetwork && !IPAddress.IsLoopback(ip))
                {
                    return ip.ToString();
                }
            }
        }
        catch { }

        return "localhost";
    }
}
