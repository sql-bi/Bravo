using System;
using System.Diagnostics;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Threading.Tasks;
using Xunit;

namespace Bravo.Host.Tests;

public sealed class BravoHostTests
{
    [Fact]
    public async Task StartAsync_ListensOnLoopbackAtPortChosenBySystem()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var host = BravoHost.Create();

        await host.StartAsync(cancellationToken);

        var address = new Uri(Assert.Single(host.Urls));
        Assert.Equal(Uri.UriSchemeHttp, address.Scheme);
        Assert.Equal(IPAddress.Loopback.ToString(), address.Host);
        Assert.NotEqual(0, address.Port);
        await host.StopAsync(cancellationToken);
    }

    [Fact]
    public async Task StartAsync_ListensOnPortFromOptions()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var port = GetFreePort();
        await using var host = BravoHost.Create(new BravoHostOptions
        {
            Port = port,
        });

        await host.StartAsync(cancellationToken);

        var address = new Uri(Assert.Single(host.Urls));
        Assert.Equal(port, address.Port);
        await host.StopAsync(cancellationToken);
    }

    [Fact]
    public async Task StopAsync_ReleasesPort()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var host = BravoHost.Create();
        await host.StartAsync(cancellationToken);
        var port = new Uri(host.Urls.Single()).Port;

        await host.StopAsync(cancellationToken);

        using var listener = new TcpListener(IPAddress.Loopback, port);
        listener.Start();
    }

    [Fact]
    public async Task StopAsync_DoesNotWaitForIdleConnections()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var host = BravoHost.Create();
        await host.StartAsync(cancellationToken);
        using var client = new HttpClient
        {
            BaseAddress = new Uri(host.Urls.Single()),
        };
        // The connection stays open after the response, as a browser's does.
        using var response = await client.GetAsync("/", cancellationToken);

        var stopwatch = Stopwatch.StartNew();
        await host.StopAsync(cancellationToken);

        Assert.True(stopwatch.Elapsed < TimeSpan.FromSeconds(5), $"Stopping took {stopwatch.Elapsed}.");
    }

    private static int GetFreePort()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        return ((IPEndPoint)listener.LocalEndpoint).Port;
    }
}
