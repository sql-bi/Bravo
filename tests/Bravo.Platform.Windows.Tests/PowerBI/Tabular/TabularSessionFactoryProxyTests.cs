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
    // The Analysis Services client library takes no proxy from the application: it creates its own HTTP client,
    // which uses the default proxy of the process. The application sets that proxy from the settings when it
    // starts, with ProxySelection.ApplyToProcess. The server of the test has an address that only the test proxy
    // answers, as a server that Power BI Desktop named for a report with a live connection.
    [Fact]
    public async Task OpenAsync_ServerOverHttpWithTheProxyOfTheSettings_SendsItsRequestToThatProxy()
    {
        const string Server = "http://xmla.bravo.test/olap/msmdpump.dll";
        await using var proxy = new TestProxy();
        var settings = new ProxySettings { Type = ProxyType.Custom, Address = proxy.Address.Authority };
        var activatedServers = new ActivatedServers();
        activatedServers.Add(new ActivationRequest { ServerName = Server, DatabaseName = "Sales" });
        var factory = new TabularSessionFactory(activatedServers, () => []);
        var target = new DesktopReportTarget { ServerName = Server, DatabaseName = "Sales" };

        var defaultProxy = HttpClient.DefaultProxy;
        try
        {
            ProxySelection.For(settings).ApplyToProcess(new CredentialCache());

            // The test proxy answers with a text that is no answer of an Analysis Services engine.
            var exception = await Assert.ThrowsAsync<BravoException>(
                () => factory.OpenAsync(target, TestContext.Current.CancellationToken));
            Assert.Equal(ErrorCode.ModelConnectionFailed, exception.Code);
        }
        finally
        {
            HttpClient.DefaultProxy = defaultProxy;
        }

        Assert.Contains(new TestProxyRequest("POST", Server, AuthorizationScheme: null), proxy.Requests);
    }
}
