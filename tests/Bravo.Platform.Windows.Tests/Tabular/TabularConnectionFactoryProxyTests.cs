using System;
using System.Diagnostics;
using System.Net;
using System.Threading;
using System.Threading.Tasks;
using Bravo.Core.Activation;
using Bravo.Core.Errors;
using Bravo.Core.PowerBIService;
using Bravo.Core.Settings;
using Bravo.Core.Tabular;
using Bravo.Desktop.Tests.Network;
using Bravo.Platform.Windows.Network;
using Bravo.Platform.Windows.Tabular;
using Bravo.Platform.Windows.Tests.Network;
using Bravo.Platform.Windows.Tests.PowerBIService;
using NSubstitute;
using Xunit;

namespace Bravo.Platform.Windows.Tests.Tabular;

// The Analysis Services client library takes neither a proxy nor an HttpClient from the application. It creates its
// own clients, which use the process default proxy and, while an activity is current, send its trace context in a
// traceparent header. The application sets both for the process with ApplicationProxy.ApplyToProcess.
//
// The library can keep a client for the life of the process, and a client keeps the proxy and the propagator that it
// finds. The tests in this class therefore share one test proxy, because with a proxy for each test, the second test
// would send its request to the first test's proxy, which is closed by then.
[Collection(nameof(ProcessNetworkDefaults))]
public sealed class TabularConnectionFactoryProxyTests(TabularConnectionFactoryProxyTests.ProxyFixture fixture)
    : IClassFixture<TabularConnectionFactoryProxyTests.ProxyFixture>, IDisposable
{
    private const string ModelId = "11111111-aaaa-bbbb-cccc-000000000001";

    private readonly TestProxy _proxy = fixture.Proxy;
    private readonly ProcessNetworkDefaultsScope _networkDefaults = new();

    public void Dispose()
    {
        _networkDefaults.Dispose();
    }

    // Only the test proxy responds for the address of the test server, which stands for an Analysis Services server
    // over HTTP that Power BI Desktop specified for a report with a live connection.
    [Fact]
    public async Task OpenConnectionAsync_ServerOverHttp_SendsItsRequestToTheConfiguredProxyWithoutATraceParent()
    {
        const string ServerName = "http://xmla.bravo.test/olap/msmdpump.dll";
        var activatedServers = new ActivatedServers();
        activatedServers.Add(new AppActivationArguments { ServerName = ServerName, DatabaseName = "Sales" });
        var factory = CreateFactory(activatedServers, Substitute.For<ISemanticModelSource>());

        // The test proxy responds with text that isn't a response of Analysis Services.
        var exception = await OpenThroughTheProxyAsync(
            () => factory.OpenConnectionAsync(ServerName, "Sales", TestContext.Current.CancellationToken));

        Assert.Equal(ErrorCode.ModelConnectionFailed, exception.Code);
        var request = Assert.Single(_proxy.Requests, request => request.Method == "POST" && request.Target == ServerName);
        Assert.Null(request.TraceParent);
    }

    // The library first sends a request to the Power BI service to find the model's workspace. The error has the code
    // that the application's own requests get when the proxy requires credentials, and it never contains the token.
    [Fact]
    public async Task OpenSemanticModelConnectionAsync_ProxyThatRequiresCredentials_ThrowsProxyAuthenticationRequiredWithoutTheToken()
    {
        var model = new SemanticModel
        {
            Id = ModelId,
            Name = "Sales",
            WorkspaceName = "Finance",
            Endorsement = SemanticModelEndorsement.None,
            Access = SemanticModelAccess.XmlaEndpoint,
        };
        var semanticModelSource = Substitute.For<ISemanticModelSource>();
        semanticModelSource.GetSemanticModelsAsync(Arg.Any<PowerBIProfile>(), Arg.Any<CancellationToken>()).Returns([model]);
        var factory = CreateFactory(new ActivatedServers(), semanticModelSource);

        var exception = await OpenThroughTheProxyAsync(
            () => factory.OpenSemanticModelConnectionAsync(ModelId, TestContext.Current.CancellationToken));

        Assert.Equal(ErrorCode.ProxyAuthenticationRequired, exception.Code);
        Assert.DoesNotContain("test-access-token", exception.ToString(), StringComparison.Ordinal);
        Assert.Contains(_proxy.Requests, request => request.Method == "CONNECT" && request.Target == "cluster.bravo.test:443");
    }

    private static TabularConnectionFactory CreateFactory(ActivatedServers activatedServers, ISemanticModelSource semanticModelSource)
    {
        var profile = TestPowerBIService.CreateProfile();

        return new TabularConnectionFactory(
            activatedServers,
            () => profile,
            semanticModelSource,
            () => [],
            static (server, connectionString) => server.Connect(connectionString));
    }

    /// <summary>
    /// Tries to open a connection with the test proxy as the application's configured proxy, and returns the error.
    /// No test in this class reaches an Analysis Services instance.
    /// </summary>
    private async Task<BravoException> OpenThroughTheProxyAsync(Func<Task<ITabularConnection>> open)
    {
        var settings = new ProxySettings { Type = ProxyType.Custom, Address = _proxy.Address.Authority };
        ApplicationProxy.Create(settings).ApplyToProcess(new CredentialCache());

        // A use case opens a connection during a request to the API, which has an activity.
        using var activity = new Activity("A request to the API").Start();

        return await Assert.ThrowsAsync<BravoException>(open);
    }

    /// <summary>
    /// Provides the test proxy that the tests of the class share. It responds to an <c>http</c> request itself, and
    /// refuses the tunnel of an <c>https</c> request the way a proxy that requires credentials does.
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
