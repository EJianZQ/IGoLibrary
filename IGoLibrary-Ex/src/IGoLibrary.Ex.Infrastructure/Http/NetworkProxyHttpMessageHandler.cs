using System.Collections.Concurrent;
using System.Net;
using IGoLibrary.Ex.Application.Abstractions;
using IGoLibrary.Ex.Application.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace IGoLibrary.Ex.Infrastructure.Http;

/// <summary>
/// Creates a reusable HTTP client for each selected proxy configuration. This
/// lets a saved proxy change take effect for new requests without rebuilding
/// the application's dependency injection container.
/// </summary>
internal sealed class NetworkProxyHttpMessageHandler(
    ISettingsService? settingsService,
    Func<SocketsHttpHandler> handlerFactory) : HttpMessageHandler
{
    private readonly ConcurrentDictionary<ProxyConfiguration, HttpClient> _clients = new();

    protected override async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        var settings = settingsService is null
            ? NetworkRequestSettings.Default
            : NetworkRequestSettings.Normalize(
                (await settingsService.LoadAsync(cancellationToken)).Network);
        var configuration = ProxyConfiguration.From(settings);
        var client = _clients.GetOrAdd(configuration, CreateClient);
        return await client.SendAsync(
            request,
            HttpCompletionOption.ResponseHeadersRead,
            cancellationToken);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            foreach (var client in _clients.Values)
            {
                client.Dispose();
            }

            _clients.Clear();
        }

        base.Dispose(disposing);
    }

    private HttpClient CreateClient(ProxyConfiguration configuration)
    {
        var handler = handlerFactory();
        var proxy = NetworkProxyResolver.Resolve(configuration);
        handler.UseProxy = proxy is not null;
        handler.Proxy = proxy;
        return new HttpClient(handler, disposeHandler: true)
        {
            Timeout = Timeout.InfiniteTimeSpan
        };
    }
}

internal readonly record struct ProxyConfiguration(NetworkProxyMode Mode, string ManualProxyUrl)
{
    public static ProxyConfiguration From(NetworkRequestSettings settings)
    {
        return new(
            NetworkRequestSettings.NormalizeProxyMode(settings.ProxyMode),
            settings.ProxyMode == NetworkProxyMode.Manual
                ? settings.ManualProxyUrl
                : string.Empty);
    }
}

internal static class NetworkProxyResolver
{
    public static IWebProxy? Resolve(NetworkRequestSettings settings)
    {
        return Resolve(ProxyConfiguration.From(NetworkRequestSettings.Normalize(settings)));
    }

    public static IWebProxy? Resolve(ProxyConfiguration configuration)
    {
        return configuration.Mode switch
        {
            NetworkProxyMode.System => GetSystemProxy(),
            NetworkProxyMode.Manual when Uri.TryCreate(
                configuration.ManualProxyUrl,
                UriKind.Absolute,
                out var uri) => new WebProxy(uri),
            _ => null
        };
    }

    private static IWebProxy? GetSystemProxy()
    {
        try
        {
            return WebRequest.DefaultWebProxy;
        }
        catch (PlatformNotSupportedException)
        {
            return null;
        }
    }
}

public static class NetworkProxyHttpClientBuilderExtensions
{
    public static IHttpClientBuilder UseConfiguredNetworkProxy(
        this IHttpClientBuilder builder,
        Func<SocketsHttpHandler>? handlerFactory = null)
    {
        return builder.ConfigurePrimaryHttpMessageHandler(serviceProvider =>
            new NetworkProxyHttpMessageHandler(
                serviceProvider.GetService<ISettingsService>(),
                handlerFactory ?? (() => new SocketsHttpHandler())));
    }
}
