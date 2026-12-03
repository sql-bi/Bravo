using System;
using System.ComponentModel;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using Bravo.Core.Activation;
using Bravo.Core.Errors;
using Bravo.Core.PowerBI.Desktop;
using Bravo.Platform.Windows.PowerBI.Tabular;
using Bravo.Platform.Windows.PowerBIDesktop;
using Xunit;

namespace Bravo.Platform.Windows.Tests.PowerBI.Tabular;

// No test connects to an Analysis Services engine: the ports of these tests are loopback ports that the test
// itself opened, or closed.
public sealed class TabularSessionFactoryTests
{
    private readonly ActivatedServers _activatedServers = new();

    [Fact]
    public async Task OpenAsync_ServerThatTheHostDoesNotConnectTo_IsRefused()
    {
        var factory = new TabularSessionFactory(_activatedServers, () => []);
        var target = new DesktopReportTarget { ServerName = "server01", DatabaseName = "db" };

        var exception = await Assert.ThrowsAsync<BravoException>(
            () => factory.OpenAsync(target, TestContext.Current.CancellationToken));

        Assert.Equal(ErrorCode.ModelServerNotAllowed, exception.Code);
    }

    // The engine of a report that Power BI Desktop closes ends before the next list of the instances says so.
    [Fact]
    public async Task OpenAsync_EngineWhosePortNothingListensOn_SaysThatTheConnectionFailed()
    {
        var port = ClosedPort();
        var factory = new TabularSessionFactory(_activatedServers, () => [InstanceWithEngineOn(port)]);
        var target = new DesktopReportTarget { ServerName = $"localhost:{port}", DatabaseName = "db" };

        var exception = await Assert.ThrowsAsync<BravoException>(
            () => factory.OpenAsync(target, TestContext.Current.CancellationToken));

        Assert.Equal(ErrorCode.ModelConnectionFailed, exception.Code);
        Assert.IsType<SocketException>(exception.InnerException?.InnerException);
    }

    [Fact]
    public async Task OpenAsync_WindowsDoesNotListTheProcesses_SaysThatTheConnectionFailed()
    {
        var factory = new TabularSessionFactory(_activatedServers, () => throw new Win32Exception(5));
        var target = new DesktopReportTarget { ServerName = "localhost:51000", DatabaseName = "db" };

        var exception = await Assert.ThrowsAsync<BravoException>(
            () => factory.OpenAsync(target, TestContext.Current.CancellationToken));

        Assert.Equal(ErrorCode.ModelConnectionFailed, exception.Code);
    }

    // The client library cannot cancel a connection attempt: the caller stops waiting for it.
    [Fact]
    public async Task OpenAsync_CanceledWhileTheServerDoesNotAnswer_EndsAtOnce()
    {
        using var silent = new TcpListener(IPAddress.Loopback, 0);
        silent.Start();
        var port = ((IPEndPoint)silent.LocalEndpoint).Port;
        var factory = new TabularSessionFactory(_activatedServers, () => [InstanceWithEngineOn(port)]);
        var target = new DesktopReportTarget { ServerName = $"localhost:{port}", DatabaseName = "db" };
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);

        var opening = factory.OpenAsync(target, cancellation.Token);
        await cancellation.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => opening);
    }

    [Fact]
    public async Task OpenAsync_TokenAlreadyCanceled_DoesNotLookForTheServer()
    {
        var factory = new TabularSessionFactory(_activatedServers, () => throw new InvalidOperationException("The instances were read."));
        var target = new DesktopReportTarget { ServerName = "localhost:51000", DatabaseName = "db" };

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => factory.OpenAsync(target, new CancellationToken(canceled: true)));
    }

    private static PowerBIDesktopInstance InstanceWithEngineOn(int port)
    {
        return new PowerBIDesktopInstance { ProcessId = 9188, ReportName = "Sales", EngineProcessId = 35600, Port = port };
    }

    private static int ClosedPort()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();

        return port;
    }
}
