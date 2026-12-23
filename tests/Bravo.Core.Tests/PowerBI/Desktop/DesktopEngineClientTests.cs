using System;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using Bravo.Core.PowerBI.Desktop;
using Xunit;

namespace Bravo.Core.Tests.PowerBI.Desktop;

public sealed class DesktopEngineClientTests
{
    private readonly DesktopEngineClient _engineClient = new();

    [Fact]
    public async Task GetDatabaseNamesAsync_ReturnsErrorWhenConnectionFails()
    {
        // Nothing can listen on port 0, so the connection fails at once.
        var databases = await _engineClient.GetDatabaseNamesAsync(
            "localhost:0",
            TestContext.Current.CancellationToken);

        AssertConnectionFailed(databases);
    }

    [Fact]
    public async Task GetDatabaseNamesAsync_StopsWaitingForEngineThatDoesNotAnswer()
    {
        using var listener = new TcpListener(IPAddress.Loopback, port: 0);
        listener.Start();

        var databases = await _engineClient
            .GetDatabaseNamesAsync(GetServer(listener), TestContext.Current.CancellationToken)
            .WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

        AssertConnectionFailed(databases);
    }

    [Fact]
    public async Task GetDatabaseNamesAsync_StopsWhenCanceled()
    {
        using var listener = new TcpListener(IPAddress.Loopback, port: 0);
        listener.Start();
        var canceled = new CancellationToken(canceled: true);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => _engineClient.GetDatabaseNamesAsync(GetServer(listener), canceled));
    }

    [Fact]
    public async Task GetDatabaseNamesAsync_WaitsForRequestThatIsStillRunning()
    {
        using var listener = new TcpListener(IPAddress.Loopback, port: 0);
        listener.Start();
        // By address, the client library connects at once. For the name, it tries ::1 first.
        var server = listener.LocalEndpoint.ToString()!;

        await Task.WhenAll(
            _engineClient.GetDatabaseNamesAsync(server, TestContext.Current.CancellationToken),
            _engineClient.GetDatabaseNamesAsync(server, TestContext.Current.CancellationToken));

        var connectionCount = 0;
        while (listener.Pending())
        {
            using var connection = await listener.AcceptTcpClientAsync(TestContext.Current.CancellationToken);
            connectionCount++;
        }

        // On Linux, the client library doesn't connect at all.
        Assert.Equal(OperatingSystem.IsWindows() ? 1 : 0, connectionCount);
    }

    private static string GetServer(TcpListener listener)
    {
        return $"localhost:{((IPEndPoint)listener.LocalEndpoint).Port}";
    }

    private static void AssertConnectionFailed(Result<string[], DesktopReportException> databases)
    {
        Assert.False(databases.IsSuccess);
        Assert.Equal(DesktopReportError.ConnectionFailed, databases.Error.Error);
        // The cause depends on the operating system: on Linux, the client library doesn't support these connections.
        Assert.NotNull(databases.Error.InnerException);
    }
}
