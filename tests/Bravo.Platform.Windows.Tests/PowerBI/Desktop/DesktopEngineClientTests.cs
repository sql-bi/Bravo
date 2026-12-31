using System;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using Bravo.Core;
using Bravo.Core.PowerBI.Desktop;
using Bravo.Platform.Windows.PowerBI.Desktop;
using Dax.Template;
using Xunit;

namespace Bravo.Platform.Windows.Tests.PowerBI.Desktop;

public sealed class DesktopEngineClientTests : IDisposable
{
    // Nothing can listen on port 0, so the connection fails at once.
    private static readonly DesktopInstance s_unreachableInstance =
        new(ProcessId: 100, EngineProcessId: 1000, EnginePort: 0, "Sales");

    private readonly DesktopEngineClient _engineClient;
    // Accepts connections but never answers. For the name localhost, the client library tries this address first. If
    // nothing listens on it, the library takes two seconds to move on to 127.0.0.1.
    private readonly TcpListener _frozenEngine = new(IPAddress.IPv6Loopback, port: 0);
    private readonly DesktopInstance _frozenInstance;
    private readonly ApplicationSession _session = new();

    public DesktopEngineClientTests()
    {
        _engineClient = new DesktopEngineClient(_session);
        _frozenEngine.Start();
        var port = ((IPEndPoint)_frozenEngine.LocalEndpoint).Port;
        _frozenInstance = new DesktopInstance(ProcessId: 100, EngineProcessId: 1000, port, "Sales");
    }

    public void Dispose()
    {
        _frozenEngine.Dispose();
    }

    [Fact]
    public async Task GetVpaxContentAsync_ReturnsErrorWhenConnectionFails()
    {
        var content = await _engineClient.GetVpaxContentAsync(
            s_unreachableInstance,
            TestContext.Current.CancellationToken);

        Assert.Equal("power-bi/desktop/connection-failed", content.Error?.Code);
        Assert.NotNull(content.Error?.Exception);
    }

    [Fact]
    public async Task GetVpaxContentAsync_StopsWaitingForEngineThatDoesNotAnswer()
    {
        var engineClient = new DesktopEngineClient(_session)
        {
            ExtractionTimeout = TimeSpan.FromMilliseconds(500),
        };

        var content = await engineClient
            .GetVpaxContentAsync(_frozenInstance, TestContext.Current.CancellationToken)
            .WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

        Assert.Equal("power-bi/desktop/not-responding", content.Error?.Code);
    }

    [Fact]
    public async Task GetVpaxContentAsync_ClosesConnectionWhenCanceled()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var cancellation = new CancellationTokenSource();
        var extraction = _engineClient.GetVpaxContentAsync(_frozenInstance, cancellation.Token);
        using var connection = await _frozenEngine.AcceptTcpClientAsync(cancellationToken);
        var buffer = new byte[4096];
        // Cancel only once the client library waits for the answer to its first message.
        await connection.GetStream().ReadAtLeastAsync(buffer, minimumBytes: 1, cancellationToken: cancellationToken);

        await cancellation.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => extraction);
        await WaitForCloseAsync(connection).WaitAsync(TimeSpan.FromSeconds(10), cancellationToken);
    }

    [Fact]
    public async Task GetVpaxContentWithStatisticsAsync_HasNoTimeLimit()
    {
        var engineClient = new DesktopEngineClient(_session)
        {
            ExtractionTimeout = TimeSpan.FromMilliseconds(100),
        };
        using var cancellation = new CancellationTokenSource();

        var extraction = engineClient.GetVpaxContentWithStatisticsAsync(_frozenInstance, cancellation.Token);
        // Longer than the time limits of the other methods.
        await Task.Delay(TimeSpan.FromSeconds(3), TestContext.Current.CancellationToken);

        Assert.False(extraction.IsCompleted);
        await cancellation.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => extraction);
    }

    [Fact]
    public async Task GetVpaxContentWithStatisticsAsync_ReturnsErrorWhenConnectionFails()
    {
        var content = await _engineClient.GetVpaxContentWithStatisticsAsync(
            s_unreachableInstance,
            TestContext.Current.CancellationToken);

        Assert.Equal("power-bi/desktop/connection-failed", content.Error?.Code);
    }

    [Fact]
    public async Task CheckModelAsync_ReturnsErrorForEngineThatDoesNotAnswer()
    {
        var model = await _engineClient
            .CheckModelAsync(_frozenInstance, TestContext.Current.CancellationToken)
            .WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

        Assert.Equal("power-bi/desktop/not-responding", model.Error?.Code);
    }

    [Fact]
    public async Task PreviewModelAsync_ReturnsErrorWhenConnectionFails()
    {
        var changes = await _engineClient.PreviewModelAsync(
            s_unreachableInstance,
            model => Engine.GetModelChanges(model),
            rowCount: 20,
            TestContext.Current.CancellationToken);

        Assert.Equal("power-bi/desktop/connection-failed", changes.Error?.Code);
    }

    [Fact]
    public async Task PreviewModelAsync_HasNoTimeLimitAndClosesConnectionWhenCanceled()
    {
        var engineClient = new DesktopEngineClient(_session)
        {
            ExtractionTimeout = TimeSpan.FromMilliseconds(100),
        };
        var cancellationToken = TestContext.Current.CancellationToken;
        using var cancellation = new CancellationTokenSource();

        var preview = engineClient.PreviewModelAsync(
            _frozenInstance,
            model => Engine.GetModelChanges(model),
            rowCount: 20,
            cancellation.Token);
        using var connection = await _frozenEngine.AcceptTcpClientAsync(cancellationToken);
        // Longer than the time limits of the other methods.
        await Task.Delay(TimeSpan.FromSeconds(3), cancellationToken);

        Assert.False(preview.IsCompleted);
        await cancellation.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => preview);
        await WaitForCloseAsync(connection).WaitAsync(TimeSpan.FromSeconds(10), cancellationToken);
    }

    [Fact]
    public async Task ReadModelAsync_ReturnsErrorWhenConnectionFails()
    {
        var name = await _engineClient.ReadModelAsync<string>(
            s_unreachableInstance,
            model => model.Name,
            TestContext.Current.CancellationToken);

        Assert.Equal("power-bi/desktop/connection-failed", name.Error?.Code);
    }

    [Fact]
    public async Task ReadModelAsync_StopsWaitingForEngineThatDoesNotAnswer()
    {
        var engineClient = new DesktopEngineClient(_session)
        {
            ExtractionTimeout = TimeSpan.FromMilliseconds(500),
        };

        var name = await engineClient
            .ReadModelAsync<string>(_frozenInstance, model => model.Name, TestContext.Current.CancellationToken)
            .WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

        Assert.Equal("power-bi/desktop/not-responding", name.Error?.Code);
    }

    [Fact]
    public async Task ReadTablesAsync_ReturnsErrorWhenConnectionFails()
    {
        var name = await _engineClient.ReadTablesAsync<string>(
            s_unreachableInstance,
            tables => tables.TableNames[0],
            TestContext.Current.CancellationToken);

        Assert.Equal("power-bi/desktop/connection-failed", name.Error?.Code);
    }

    [Fact]
    public async Task ReadTablesAsync_HasNoTimeLimitAndClosesConnectionWhenCanceled()
    {
        var engineClient = new DesktopEngineClient(_session)
        {
            ExtractionTimeout = TimeSpan.FromMilliseconds(100),
        };
        var cancellationToken = TestContext.Current.CancellationToken;
        using var cancellation = new CancellationTokenSource();

        var reading = engineClient.ReadTablesAsync<string>(
            _frozenInstance,
            tables => tables.TableNames[0],
            cancellation.Token);
        using var connection = await _frozenEngine.AcceptTcpClientAsync(cancellationToken);
        // Longer than the time limits of the other methods.
        await Task.Delay(TimeSpan.FromSeconds(3), cancellationToken);

        Assert.False(reading.IsCompleted);
        await cancellation.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => reading);
        await WaitForCloseAsync(connection).WaitAsync(TimeSpan.FromSeconds(10), cancellationToken);
    }

    [Fact]
    public async Task UpdateModelAsync_ReturnsErrorWhenConnectionFails()
    {
        var name = await _engineClient.UpdateModelAsync<string>(
            s_unreachableInstance,
            model => model.Name,
            TestContext.Current.CancellationToken);

        Assert.Equal("power-bi/desktop/connection-failed", name.Error?.Code);
    }

    [Fact]
    public async Task UpdateModelAsync_HasNoTimeLimitAndClosesConnectionWhenCanceled()
    {
        var engineClient = new DesktopEngineClient(_session)
        {
            ExtractionTimeout = TimeSpan.FromMilliseconds(100),
        };
        var cancellationToken = TestContext.Current.CancellationToken;
        using var cancellation = new CancellationTokenSource();

        var update = engineClient.UpdateModelAsync<string>(_frozenInstance, model => model.Name, cancellation.Token);
        using var connection = await _frozenEngine.AcceptTcpClientAsync(cancellationToken);
        // Longer than the time limits of the other methods.
        await Task.Delay(TimeSpan.FromSeconds(3), cancellationToken);

        Assert.False(update.IsCompleted);
        await cancellation.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => update);
        // The update hasn't started yet, so closing the connection is enough.
        await WaitForCloseAsync(connection).WaitAsync(TimeSpan.FromSeconds(10), cancellationToken);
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
