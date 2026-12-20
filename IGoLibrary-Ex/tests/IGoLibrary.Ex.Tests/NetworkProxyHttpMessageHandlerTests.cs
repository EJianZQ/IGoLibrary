using System.Net;
using System.Net.Sockets;
using System.Text;
using IGoLibrary.Ex.Application.Abstractions;
using IGoLibrary.Ex.Application.Configuration;
using IGoLibrary.Ex.Infrastructure.Http;
using Microsoft.Extensions.DependencyInjection;

namespace IGoLibrary.Ex.Tests;

public sealed class NetworkProxyHttpMessageHandlerTests
{
    [Fact]
    public async Task ConfiguredHttpClientPipeline_DirectMode_SendsRequest()
    {
        using var server = new LoopbackHttpServer();
        var settings = new StubSettingsService();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<ISettingsService>(settings);
        services.AddHttpClient("test").UseConfiguredNetworkProxy();
        await using var provider = services.BuildServiceProvider();
        using var client = provider.GetRequiredService<IHttpClientFactory>().CreateClient("test");

        using var response = await client.GetAsync(server.Url);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("OK", await response.Content.ReadAsStringAsync());
        Assert.Single(server.RequestLines);
    }

    [Fact]
    public async Task SwitchingProxyMode_AppliesToNextRequestWithoutRebuildingClient()
    {
        using var directServer = new LoopbackHttpServer();
        using var proxyServer = new LoopbackHttpServer();
        var settings = new StubSettingsService();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<ISettingsService>(settings);
        services.AddHttpClient("test").UseConfiguredNetworkProxy();
        await using var provider = services.BuildServiceProvider();
        using var client = provider.GetRequiredService<IHttpClientFactory>().CreateClient("test");

        using (var first = await client.GetAsync(directServer.Url))
        {
            Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        }
        Assert.Single(directServer.RequestLines);
        Assert.Empty(proxyServer.RequestLines);

        settings.Current = new AppSettings
        {
            Network = new NetworkRequestSettings(
                5,
                3,
                NetworkProxyMode.Manual,
                proxyServer.Url)
        };

        using (var second = await client.GetAsync(directServer.Url))
        {
            Assert.Equal(HttpStatusCode.OK, second.StatusCode);
        }
        Assert.Single(directServer.RequestLines);
        var proxyRequestLine = Assert.Single(proxyServer.RequestLines);
        Assert.StartsWith($"GET {directServer.Url}", proxyRequestLine, StringComparison.Ordinal);
    }

    private sealed class StubSettingsService : ISettingsService
    {
        public AppSettings Current { get; set; } = new();

        public Task<AppSettings> LoadAsync(CancellationToken cancellationToken = default)
            => Task.FromResult(Current);

        public Task SaveAsync(AppSettings settings, CancellationToken cancellationToken = default)
        {
            Current = settings;
            return Task.CompletedTask;
        }

        public Task<AppSettings> UpdateAsync(
            Func<AppSettings, AppSettings> update,
            CancellationToken cancellationToken = default)
        {
            Current = update(Current);
            return Task.FromResult(Current);
        }
    }

    private sealed class LoopbackHttpServer : IDisposable
    {
        private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
        private readonly CancellationTokenSource _cancellation = new();
        private readonly Task _acceptLoop;

        public LoopbackHttpServer()
        {
            _listener.Start();
            Url = $"http://127.0.0.1:{((IPEndPoint)_listener.LocalEndpoint).Port}/";
            _acceptLoop = AcceptLoopAsync();
        }

        public string Url { get; }

        public List<string> RequestLines { get; } = [];

        private async Task AcceptLoopAsync()
        {
            while (!_cancellation.IsCancellationRequested)
            {
                TcpClient client;
                try
                {
                    client = await _listener.AcceptTcpClientAsync(_cancellation.Token);
                }
                catch (Exception ex) when (ex is OperationCanceledException or SocketException or ObjectDisposedException)
                {
                    return;
                }

                _ = Task.Run(() => HandleAsync(client));
            }
        }

        private async Task HandleAsync(TcpClient client)
        {
            using (client)
            using (var stream = client.GetStream())
            using (var reader = new StreamReader(stream, Encoding.ASCII, leaveOpen: true))
            {
                var requestLine = await reader.ReadLineAsync();
                if (requestLine is null)
                {
                    return;
                }

                lock (RequestLines)
                {
                    RequestLines.Add(requestLine);
                }

                string? line;
                while (!string.IsNullOrEmpty(line = await reader.ReadLineAsync()))
                {
                }

                var response = Encoding.ASCII.GetBytes(
                    "HTTP/1.1 200 OK\r\nContent-Length: 2\r\nConnection: close\r\n\r\nOK");
                await stream.WriteAsync(response);
                await stream.FlushAsync();
            }
        }

        public void Dispose()
        {
            _cancellation.Cancel();
            _listener.Stop();
            try
            {
                _acceptLoop.Wait(TimeSpan.FromSeconds(2));
            }
            catch
            {
            }
            _cancellation.Dispose();
        }
    }
}
