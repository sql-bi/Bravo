using System;
using System.Diagnostics;
using System.Net;
using System.Net.Http;
using System.Threading.Tasks;
using Bravo.Core.Activation;
using Bravo.Core.Errors;
using Bravo.Core.PowerBI.Desktop;
using Bravo.Core.PowerBI.Service;
using Bravo.Core.PowerBI.Tabular;
using Bravo.Core.Settings;
using Bravo.Platform.Windows.Network;
using Bravo.Platform.Windows.PowerBI.Tabular;
using Bravo.Platform.Windows.Tests.Network;
using Bravo.Platform.Windows.Tests.PowerBI.Service;
using Xunit;

namespace Bravo.Platform.Windows.Tests.PowerBI.Tabular;

// The Analysis Services client library takes neither a proxy nor an HttpClient from the application. It creates
// its own clients, which use the process-wide default proxy and, while an Activity is current, send its trace
// context in a traceparent header. The application sets both for the process at startup, with
// ProxySelection.ApplyToProcess.
//
// The library can keep a client for the lifetime of the process, and a client captures its proxy and its trace
// propagation when it is created. The tests in this class therefore share one test proxy: with a proxy per
// test, the second test would send its request to the first test's proxy, which is closed by then.
[Collection(nameof(DefaultProxyOfTheProcess))]
public sealed class TabularSessionFactoryProxyTests(TabularSessionFactoryProxyTests.ProxyFixture fixture)
    : IClassFixture<TabularSessionFactoryProxyTests.ProxyFixture>
{
    private const string ModelId = "11111111-aaaa-bbbb-cccc-000000000001";

    private readonly TestProxy _proxy = fixture.Proxy;

    // Only the test proxy responds for the address of the test server, which stands for a server that Power BI
    // Desktop named for a report with a live connection.
    [Fact]
    public async Task OpenAsync_ServerOverHttp_SendsItsRequestToTheProxyOfTheSettingsWithoutTheTraceOfTheHost()
    {
        const string Server = "http://xmla.bravo.test/olap/msmdpump.dll";
        var activatedServers = new ActivatedServers();
        activatedServers.Add(new ActivationRequest { ServerName = Server, DatabaseName = "Sales" });
        var factory = CreateFactory(activatedServers, new ServiceSessionStore());
        var target = new DesktopReportTarget { ServerName = Server, DatabaseName = "Sales" };

        // The test proxy responds with text that is not an Analysis Services response.
        var exception = await OpenThroughProxyAsync(factory, target);

        Assert.Equal(ErrorCode.ModelConnectionFailed, exception.Code);
        var request = Assert.Single(_proxy.Requests, request => request.Method == "POST" && request.Target == Server);
        Assert.Null(request.TraceParent);
    }

    // The library first sends a request to the Power BI service in the data source, to find the model's
    // workspace. Here the configured proxy requires credentials. The error has that cause's code, as it does for
    // the requests that the host sends itself, and its text never contains the account's access token.
    [Fact]
    public async Task OpenAsync_SemanticModelWhenProxyRequiresCredentials_ThrowsProxyAuthenticationRequired()
    {
        var sessions = new ServiceSessionStore();
        new FakeServiceCredential().SignInTo(sessions);
        var model = FakeSemanticModelSource.CreateModel(ModelId, SemanticModelAccess.XmlaEndpoint);
        var factory = CreateFactory(new ActivatedServers(), sessions, model);

        var exception = await OpenThroughProxyAsync(factory, new SemanticModelTarget { SemanticModelId = ModelId });

        Assert.Equal(ErrorCode.ProxyAuthenticationRequired, exception.Code);
        Assert.DoesNotContain(FakeServiceCredential.AccessToken, exception.ToString(), StringComparison.Ordinal);
        Assert.Contains(_proxy.Requests, request => request.Method == "CONNECT" && request.Target == "cluster.bravo.test:443");
    }

    private static TabularSessionFactory CreateFactory(
        ActivatedServers activatedServers,
        ServiceSessionStore sessions,
        params SemanticModel[] listedModels)
    {
        var catalog = new SemanticModelCatalog(new FakeSemanticModelSource(listedModels));

        return new TabularSessionFactory(activatedServers, sessions, catalog, () => []);
    }

    /// <summary>
    /// Tries to open a session with the test proxy as the application's configured proxy, and returns the error.
    /// No test in this class reaches an engine.
    /// </summary>
    private async Task<BravoException> OpenThroughProxyAsync(TabularSessionFactory factory, TabularSessionTarget target)
    {
        var settings = new ProxySettings { Type = ProxyType.Custom, Address = _proxy.Address.Authority };
        var defaultProxy = HttpClient.DefaultProxy;
        var propagator = DistributedContextPropagator.Current;
        try
        {
            ProxySelection.For(settings).ApplyToProcess(new CredentialCache());

            // A use case opens a session during a request to the API, which has an Activity.
            using var activity = new Activity("A request to the API").Start();

            return await Assert.ThrowsAsync<BravoException>(
                () => factory.OpenAsync(target, TestContext.Current.CancellationToken));
        }
        finally
        {
            HttpClient.DefaultProxy = defaultProxy;
            DistributedContextPropagator.Current = propagator;
        }
    }

    /// <summary>
    /// The test proxy that the tests of the class share. It responds to an <c>http</c> request itself, and
    /// rejects the tunnel of an <c>https</c> request the way a proxy that requires credentials does.
    /// </summary>
    public sealed class ProxyFixture : IAsyncDisposable
    {
        internal TestProxy Proxy { get; } = new() { TunnelStatus = HttpStatusCode.ProxyAuthenticationRequired };

        public ValueTask DisposeAsync()
        {
            return Proxy.DisposeAsync();
        }
    }
}
