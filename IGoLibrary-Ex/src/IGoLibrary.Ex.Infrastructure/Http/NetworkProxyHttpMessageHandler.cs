using System.Collections.Concurrent;
using System.Net;
using IGoLibrary.Ex.Application.Abstractions;
using IGoLibrary.Ex.Application.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace IGoLibrary.Ex.Infrastructure.Http;

/// <summary>
/// Forwards each request through a reusable invoker for the current proxy
/// configuration. This lets a saved proxy change take effect for new requests
/// without rebuilding the application's dependency injection container.
/// The invoker is used instead of a nested <see cref="HttpClient"/> because the
/// outer HttpClient has already marked the request message as sent; re-sending it
/// through another HttpClient throws, while HttpMessageInvoker forwards it as-is.
/// </summary>
internal sealed class NetworkProxyHttpMessageHandler(
    ISettingsService? settingsService,
    Func<SocketsHttpHandler> handlerFactory) : HttpMessageHandler
{
    // shortcut: invokers for old configurations linger until Dispose; proxy mode changes are rare.
    private readonly ConcurrentDictionary<ProxyConfiguration, HttpMessageInvoker> _invokers = new();

    protected override async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        var settings = settingsService is null
            ? NetworkRequestSettings.Default
            : NetworkRequestSettings.Normalize(
                (await settingsService.LoadAsync(cancellationToken)).Network);
        var configuration = ProxyConfiguration.From(settings);
        var invoker = _invokers.GetOrAdd(configuration, CreateInvoker);
        return await invoker.SendAsync(request, cancellationToken);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            foreach (var invoker in _invokers.Values)
            {
                invoker.Dispose();
            }

            _invokers.Clear();
        }

        base.Dispose(disposing);
    }

    private HttpMessageInvoker CreateInvoker(ProxyConfiguration configuration)
    {
        var handler = handlerFactory();
        var proxy = NetworkProxyResolver.Resolve(configuration);
        handler.UseProxy = proxy is not null;
        handler.Proxy = proxy;
        return new HttpMessageInvoker(handler, disposeHandler: true);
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
