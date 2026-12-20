using IGoLibrary.Ex.Application.Configuration;

namespace IGoLibrary.Ex.Tests;

public sealed class NetworkProxySettingsTests
{
    [Theory]
    [InlineData("http://127.0.0.1:7897", "http://127.0.0.1:7897")]
    [InlineData("https://proxy.example:8443/", "https://proxy.example:8443")]
    public void TryNormalizeManualProxyUrl_AcceptsHttpAndHttps(string value, string expected)
    {
        Assert.True(NetworkRequestSettings.TryNormalizeManualProxyUrl(value, out var normalized));
        Assert.Equal(expected, normalized);
    }

    [Theory]
    [InlineData("")]
    [InlineData("socks5://127.0.0.1:7897")]
    [InlineData("http://user:password@127.0.0.1:7897")]
    [InlineData("http://127.0.0.1:7897/path")]
    public void Normalize_InvalidManualProxyFallsBackToDirect(string value)
    {
        var settings = NetworkRequestSettings.Normalize(new NetworkRequestSettings(
            5,
            3,
            NetworkProxyMode.Manual,
            value));

        Assert.Equal(NetworkProxyMode.Direct, settings.ProxyMode);
        Assert.Equal(string.Empty, settings.ManualProxyUrl);
    }
}
