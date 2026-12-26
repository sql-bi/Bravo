using System;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using Bravo.Core.PowerBI.Desktop;
using Bravo.Platform.Windows.PowerBI.Desktop;
using Xunit;

namespace Bravo.Platform.Windows.Tests.PowerBI.Desktop;

public sealed class DesktopEngineClientTests : IDisposable
{
    private readonly DesktopEngineClient _engineClient = new();
    // Accepts connections but never answers. For the name localhost, the client library tries this address first. If
    // nothing listens on it, the library takes two seconds to move on to 127.0.0.1.
    private readonly TcpListener _frozenEngine = new(IPAddress.IPv6Loopback, port: 0);
    private readonly DesktopInstance _frozenInstance;

    public DesktopEngineClientTests()
    {
        _frozenEngine.Start();
        var port = ((IPEndPoint)_frozenEngine.LocalEndpoint).Port;
        _frozenInstance = new DesktopInstance(ProcessId: 100, EngineProcessId: 1000, port, "Sales");
    }

    public void Dispose()
    {
        _frozenEngine.Dispose();
    }

    [Fact]
    public async Task GetDaxModelAsync_ReturnsErrorWhenConnectionFails()
    {
        // Nothing can listen on port 0, so the connection fails at once.
        var instance = new DesktopInstance(ProcessId: 100, EngineProcessId: 1000, EnginePort: 0, "Sales");

        var daxModel = await _engineClient.GetDaxModelAsync(instance, TestContext.Current.CancellationToken);

        Assert.Equal("power-bi/desktop/connection-failed", daxModel.Error?.Code);
        Assert.NotNull(daxModel.Error?.Exception);
    }

    [Fact]
    public async Task GetDaxModelAsync_StopsWaitingForEngineThatDoesNotAnswer()
    {
        var engineClient = new DesktopEngineClient
        {
            ExtractionTimeout = TimeSpan.FromMilliseconds(500),
        };

        var daxModel = await engineClient
            .GetDaxModelAsync(_frozenInstance, TestContext.Current.CancellationToken)
            .WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

        Assert.Equal("power-bi/desktop/not-responding", daxModel.Error?.Code);
    }

    [Fact]
    public async Task GetDaxModelAsync_ClosesConnectionWhenCanceled()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var cancellation = new CancellationTokenSource();
        var extraction = _engineClient.GetDaxModelAsync(_frozenInstance, cancellation.Token);
        using var connection = await _frozenEngine.AcceptTcpClientAsync(cancellationToken);
        var buffer = new byte[4096];
        // Cancel only once the client library waits for the answer to its first message.
        await connection.GetStream().ReadAtLeastAsync(buffer, minimumBytes: 1, cancellationToken: cancellationToken);

        await cancellation.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => extraction);
        await WaitForCloseAsync(connection).WaitAsync(TimeSpan.FromSeconds(10), cancellationToken);
    }

    [Fact]
    public async Task HasModelAsync_ReturnsFalseForEngineThatDoesNotAnswer()
    {
        var hasModel = await _engineClient
            .HasModelAsync(_frozenInstance, TestContext.Current.CancellationToken)
            .WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

        Assert.False(hasModel);
    }

    private static async Task WaitForCloseAsync(TcpClient connection)
    {
        try
        {
            await connection.GetStream().CopyToAsync(Stream.Null);
        }
        catch (IOException)
        {
            // The client reset the connection, which closes it too.
        }
    }
}
