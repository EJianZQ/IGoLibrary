namespace IGoLibrary.Ex.Application.Configuration;

public enum NetworkProxyMode
{
    Direct = 0,
    System = 1,
    Manual = 2
}

public sealed record NetworkRequestSettings
{
    public int TimeoutSeconds { get; init; } = 5;

    public int MaxRetries { get; init; } = 3;

    public NetworkProxyMode ProxyMode { get; init; } = NetworkProxyMode.Direct;

    public string ManualProxyUrl { get; init; } = string.Empty;

    public NetworkRequestSettings()
    {
    }

    public NetworkRequestSettings(
        int timeoutSeconds,
        int maxRetries,
        NetworkProxyMode proxyMode = NetworkProxyMode.Direct,
        string manualProxyUrl = "")
    {
        TimeoutSeconds = timeoutSeconds;
        MaxRetries = maxRetries;
        ProxyMode = proxyMode;
        ManualProxyUrl = manualProxyUrl;
    }

    public static NetworkRequestSettings Default { get; } = new();

    public static NetworkProxyMode NormalizeProxyMode(NetworkProxyMode mode)
    {
        return mode is >= NetworkProxyMode.Direct and <= NetworkProxyMode.Manual
            ? mode
            : NetworkProxyMode.Direct;
    }

    public static bool TryNormalizeManualProxyUrl(string? value, out string normalized)
    {
        normalized = string.Empty;
        if (!Uri.TryCreate(value?.Trim(), UriKind.Absolute, out var uri) ||
            !string.Equals(uri.Scheme, Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase) &&
            !string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase) ||
            string.IsNullOrWhiteSpace(uri.Host) ||
            !string.IsNullOrEmpty(uri.UserInfo) ||
            uri.AbsolutePath != "/" ||
            !string.IsNullOrEmpty(uri.Query) ||
            !string.IsNullOrEmpty(uri.Fragment))
        {
            return false;
        }

        normalized = uri.GetLeftPart(UriPartial.Authority);
        return true;
    }

    public static NetworkRequestSettings Normalize(NetworkRequestSettings? settings)
    {
        var current = settings ?? Default;
        var mode = NormalizeProxyMode(current.ProxyMode);
        var hasValidManualUrl = TryNormalizeManualProxyUrl(current.ManualProxyUrl, out var manualProxyUrl);
        if (mode == NetworkProxyMode.Manual && !hasValidManualUrl)
        {
            mode = NetworkProxyMode.Direct;
        }

        return new NetworkRequestSettings(
            Math.Clamp(current.TimeoutSeconds, 1, 60),
            Math.Clamp(current.MaxRetries, 0, 10),
            mode,
            hasValidManualUrl ? manualProxyUrl : string.Empty);
    }
}
