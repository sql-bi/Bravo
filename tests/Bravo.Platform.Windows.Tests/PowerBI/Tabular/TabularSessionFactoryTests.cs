using System;
using System.Collections.Immutable;
using System.ComponentModel;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using Bravo.Core.Activation;
using Bravo.Core.Errors;
using Bravo.Core.PowerBI.Desktop;
using Bravo.Core.PowerBI.Service;
using Bravo.Platform.Windows.PowerBI.Tabular;
using Bravo.Platform.Windows.PowerBIDesktop;
using Bravo.Platform.Windows.Tests.Network;
using Bravo.Platform.Windows.Tests.PowerBI.Service;
using Xunit;

namespace Bravo.Platform.Windows.Tests.PowerBI.Tabular;

// No test connects to an Analysis Services engine: the ports of these tests are loopback ports that the test
// itself opened, or closed.
public sealed class TabularSessionFactoryTests
{
    private const string SalesId = "11111111-aaaa-bbbb-cccc-000000000001";

    private static readonly SemanticModelTarget s_salesTarget = new() { SemanticModelId = SalesId };

    private readonly ActivatedServers _activatedServers = new();
    private readonly ServiceSessionStore _sessions = new();
    private readonly FakeServiceCredential _credential = new();

    [Fact]
    public async Task OpenAsync_ServerThatTheHostDoesNotConnectTo_IsRefused()
    {
        var factory = CreateFactory(() => []);
        var target = new DesktopReportTarget { ServerName = "server01", DatabaseName = "db" };

        var exception = await Assert.ThrowsAsync<BravoException>(
            () => factory.OpenAsync(target, TestContext.Current.CancellationToken));

        Assert.Equal(ErrorCode.ModelServerNotAllowed, exception.Code);
    }

    // The engine of a report that Power BI Desktop closes ends before the next list of the instances says so.
    [Fact]
    public async Task OpenAsync_EngineWhosePortNothingListensOn_SaysThatTheConnectionFailed()
    {
        var port = TestProxy.ClosedAddress().Port;
        var factory = CreateFactory(() => [InstanceWithEngineOn(port)]);
        var target = new DesktopReportTarget { ServerName = $"localhost:{port}", DatabaseName = "db" };

        var exception = await Assert.ThrowsAsync<BravoException>(
            () => factory.OpenAsync(target, TestContext.Current.CancellationToken));

        Assert.Equal(ErrorCode.ModelConnectionFailed, exception.Code);
        Assert.IsType<SocketException>(exception.InnerException?.InnerException);
    }

    [Fact]
    public async Task OpenAsync_WindowsDoesNotListTheProcesses_SaysThatTheConnectionFailed()
    {
        var factory = CreateFactory(() => throw new Win32Exception(5));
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
        var factory = CreateFactory(() => [InstanceWithEngineOn(port)]);
        var target = new DesktopReportTarget { ServerName = $"localhost:{port}", DatabaseName = "db" };
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);

        var opening = factory.OpenAsync(target, cancellation.Token);
        await cancellation.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => opening);
    }

    [Fact]
    public async Task OpenAsync_TokenAlreadyCanceled_DoesNotLookForTheServer()
    {
        var factory = CreateFactory(() => throw new InvalidOperationException("The instances were read."));
        var target = new DesktopReportTarget { ServerName = "localhost:51000", DatabaseName = "db" };

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => factory.OpenAsync(target, new CancellationToken(canceled: true)));
    }

    [Fact]
    public async Task OpenAsync_SemanticModelWithoutSignedInAccount_ThrowsSignInRequired()
    {
        var factory = CreateFactory(() => []);

        var exception = await Assert.ThrowsAsync<BravoException>(
            () => factory.OpenAsync(s_salesTarget, TestContext.Current.CancellationToken));

        Assert.Equal(ErrorCode.SignInRequired, exception.Code);
    }

    // The model ID from the request is only looked up in the list that the service returns. A model that isn't
    // in the list gets no connection.
    [Fact]
    public async Task OpenAsync_SemanticModelNotListedForAccount_ThrowsSemanticModelNotFound()
    {
        _credential.SignInTo(_sessions);
        var factory = CreateFactory(() => [], FakeSemanticModelSource.CreateModel("22222222-aaaa-bbbb-cccc-000000000002", SemanticModelAccess.XmlaEndpoint));

        var exception = await Assert.ThrowsAsync<BravoException>(
            () => factory.OpenAsync(s_salesTarget, TestContext.Current.CancellationToken));

        Assert.Equal(ErrorCode.SemanticModelNotFound, exception.Code);
    }

    [Theory]
    [InlineData(SemanticModelAccess.AzureAnalysisServices)]
    [InlineData(SemanticModelAccess.ServiceOnly)]
    public async Task OpenAsync_AzureAnalysisServicesOrServiceOnlyModel_ThrowsSemanticModelConnectionNotSupported(
        SemanticModelAccess access)
    {
        _credential.SignInTo(_sessions);
        var factory = CreateFactory(() => [], FakeSemanticModelSource.CreateModel(SalesId, access));

        var exception = await Assert.ThrowsAsync<BravoException>(
            () => factory.OpenAsync(s_salesTarget, TestContext.Current.CancellationToken));

        Assert.Equal(ErrorCode.SemanticModelConnectionNotSupported, exception.Code);
    }

    // The access token is requested before the connection is opened. An account that must sign in again gets
    // that error, and the library never connects.
    [Fact]
    public async Task OpenAsync_SemanticModelTokenRequiresSignIn_ThrowsSignInRequired()
    {
        _credential.SignInTo(_sessions);
        _credential.TokenException = new BravoException(ErrorCode.SignInRequired, "The account must sign in again.");
        var factory = CreateFactory(() => [], FakeSemanticModelSource.CreateModel(SalesId, SemanticModelAccess.XmlaEndpoint));

        var exception = await Assert.ThrowsAsync<BravoException>(
            () => factory.OpenAsync(s_salesTarget, TestContext.Current.CancellationToken));

        Assert.Same(_credential.TokenException, exception);
    }

    private TabularSessionFactory CreateFactory(
        Func<ImmutableArray<PowerBIDesktopInstance>> findInstances,
        params SemanticModel[] listedModels)
    {
        var catalog = new SemanticModelCatalog(new FakeSemanticModelSource(listedModels));

        return new TabularSessionFactory(_activatedServers, _sessions, catalog, findInstances);
    }

    private static PowerBIDesktopInstance InstanceWithEngineOn(int port)
    {
        return new PowerBIDesktopInstance { ProcessId = 9188, ReportName = "Sales", EngineProcessId = 35600, Port = port };
    }
}
