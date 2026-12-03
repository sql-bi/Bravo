using System.Diagnostics;
using System.Net;
using System.Net.Http;
using System.Threading.Tasks;
using Bravo.Core.Activation;
using Bravo.Core.Errors;
using Bravo.Core.PowerBI.Desktop;
using Bravo.Core.Settings;
using Bravo.Platform.Windows.Network;
using Bravo.Platform.Windows.PowerBI.Tabular;
using Bravo.Platform.Windows.Tests.Network;
using Xunit;

namespace Bravo.Platform.Windows.Tests.PowerBI.Tabular;

[Collection(nameof(DefaultProxyOfTheProcess))]
public sealed class TabularSessionFactoryProxyTests
{
    // The Analysis Services client library takes neither a proxy nor an HTTP client from the application: it
    // creates its own client, which uses the default proxy of the process and, while an Activity is current,
    // sends its trace in a traceparent header. The application sets both for the process when it starts, with
    // ProxySelection.ApplyToProcess. The server of the test has an address that only the test proxy answers, as a
    // server that Power BI Desktop named for a report with a live connection.
    //
    // One test for both: the library can keep its client for the life of the process, and a client takes the
    // propagation of the trace when it is created.
    [Fact]
    public async Task OpenAsync_ServerOverHttp_SendsItsRequestToTheProxyOfTheSettingsWithoutTheTraceOfTheHost()
    {
        const string Server = "http://xmla.bravo.test/olap/msmdpump.dll";
        await using var proxy = new TestProxy();
        var settings = new ProxySettings { Type = ProxyType.Custom, Address = proxy.Address.Authority };
        var activatedServers = new ActivatedServers();
        activatedServers.Add(new ActivationRequest { ServerName = Server, DatabaseName = "Sales" });
        var factory = new TabularSessionFactory(activatedServers, () => []);
        var target = new DesktopReportTarget { ServerName = Server, DatabaseName = "Sales" };

        var defaultProxy = HttpClient.DefaultProxy;
        var propagator = DistributedContextPropagator.Current;
        try
        {
            ProxySelection.For(settings).ApplyToProcess(new CredentialCache());

            // A use case opens a session during a request to the API, which has an Activity.
            using var activity = new Activity("A request to the API").Start();

            // The test proxy answers with a text that is no answer of an Analysis Services engine.
            var exception = await Assert.ThrowsAsync<BravoException>(
                () => factory.OpenAsync(target, TestContext.Current.CancellationToken));
            Assert.Equal(ErrorCode.ModelConnectionFailed, exception.Code);
        }
        finally
        {
            HttpClient.DefaultProxy = defaultProxy;
            DistributedContextPropagator.Current = propagator;
        }

        var request = Assert.Single(proxy.Requests, request => request.Method == "POST" && request.Target == Server);
        Assert.Null(request.TraceParent);
    }
}
