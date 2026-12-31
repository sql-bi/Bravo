using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Bravo.Core.AnalysisServices;
using Bravo.Core.PowerBI.Desktop;
using Bravo.Core.PowerBI.Service;
using Bravo.Core.Startup;
using Bravo.Tests.Shared;
using Xunit;

namespace Bravo.Core.Tests.Startup;

public sealed class StartupModelProviderTests
{
    private static readonly DesktopInstance s_instance = new(100, 1000, 50000, "Sales");
    private static readonly Error s_argumentsError = StartupErrors.InvalidArguments(["A mistake."]);

    private readonly StartupModelProvider _provider;
    private readonly StartupQueue _startups = new();

    public StartupModelProviderTests()
    {
        var reportProvider = new DesktopReportProvider(
            new FakeDesktopEngineClient(),
            new FakeDesktopInstanceDiscovery(s_instance));
        _provider = new StartupModelProvider(_startups, reportProvider, CreateServerModelProvider());
    }

    private static CancellationToken CancellationToken => TestContext.Current.CancellationToken;

    [Fact]
    public async Task GetNextAsync_ReturnsNothingWithoutArguments()
    {
        _startups.Enqueue(new StartupRequest(CommandLineArguments.None));

        var result = await _provider.GetNextAsync(CancellationToken);

        Assert.Equal(new StartupResult(), result);
    }

    [Theory]
    [InlineData("localhost:50000")]
    [InlineData("LOCALHOST:50000")]
    [InlineData("127.0.0.1:50000")]
    [InlineData("[::1]:50000")]
    public async Task GetNextAsync_ReturnsReportAndErrorOfArguments(string server)
    {
        Start(server, error: s_argumentsError);

        var result = await _provider.GetNextAsync(CancellationToken);

        Assert.Equal("1000-50000", result.Report?.Id);
        Assert.Null(result.ServerModel);
        Assert.Same(s_argumentsError, result.Error);
    }

    [Theory]
    [InlineData("pbiazure://api.powerbi.com")]
    [InlineData("PBIAZURE://api.powerbi.com/")]
    public async Task GetNextAsync_ReturnsIdOfSemanticModel(string server)
    {
        Start(server, database: "11111111-0000-0000-0000-000000000000", error: s_argumentsError);

        var result = await _provider.GetNextAsync(CancellationToken);

        var expected = new StartupResult
        {
            SemanticModelId = "11111111-0000-0000-0000-000000000000",
            Error = s_argumentsError,
        };
        Assert.Equal(expected, result);
    }

    [Fact]
    public async Task GetNextAsync_ReturnsNameOfSemanticModel()
    {
        const string Server = "powerbi://api.powerbi.com/v1.0/myorg/Finance%20Team";
        Start(Server, error: s_argumentsError);

        var result = await _provider.GetNextAsync(CancellationToken);

        var expected = new StartupResult
        {
            SemanticModelName = new ServiceSemanticModelName("myorg", "Finance Team", "Sales"),
            Error = s_argumentsError,
        };
        Assert.Equal(expected, result);
    }

    [Theory]
    [InlineData("asazure://westeurope.asazure.windows.net/server:rw")]
    [InlineData("link://contoso.com/server")]
    [InlineData("http://server/olap/msmdpump.dll")]
    [InlineData("server")]
    [InlineData("server:2383")]
    [InlineData(@"SERVER\TABULAR")]
    [InlineData(@"localhost\TABULAR")]
    [InlineData("localhost")]
    // Another engine on this computer, or a report that was closed.
    [InlineData("localhost:50001")]
    // Another computer can use the same port as a report.
    [InlineData("server:50000")]
    public async Task GetNextAsync_ReturnsModelOfServer(string server)
    {
        Start(server, reportName: "Report", error: s_argumentsError);

        var result = await _provider.GetNextAsync(CancellationToken);

        Assert.Null(result.Report);
        Assert.Equal("Report", result.ServerModel?.Name);
        Assert.StartsWith($"Data Source={server};", result.ServerModel?.ConnectionString);
        Assert.Same(s_argumentsError, result.Error);
    }

    [Theory]
    [InlineData("powerbi://api.powerbi.com")]
    [InlineData("POWERBI://api.powerbi.com/v2.0/myorg/Finance")]
    [InlineData("powerbi://api.powerbi.com/v1.0/myorg/Finance#1")]
    public async Task GetNextAsync_NeverTakesInvalidWorkspaceForServer(string server)
    {
        Start(server, error: s_argumentsError);

        var result = await _provider.GetNextAsync(CancellationToken);

        Assert.Equal(new StartupResult { Error = StartupErrors.InvalidWorkspaceAddress }, result);
    }

    [Fact]
    public async Task GetNextAsync_KeepsArgumentsWhenCanceled()
    {
        using var cancellation = new CancellationTokenSource();
        var instanceDiscovery = new CancelingInstanceDiscovery(cancellation, s_instance);
        var reportProvider = new DesktopReportProvider(new FakeDesktopEngineClient(), instanceDiscovery);
        var provider = new StartupModelProvider(_startups, reportProvider, CreateServerModelProvider());
        Start(s_instance.Server);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => provider.GetNextAsync(cancellation.Token));
        var result = await provider.GetNextAsync(CancellationToken);

        Assert.Equal("1000-50000", result.Report?.Id);
    }

    private void Start(string server, string database = "Sales", string? reportName = null, Error? error = null)
    {
        _startups.Enqueue(new StartupRequest(new CommandLineArguments(server, database, error), reportName));
    }

    private static AnalysisServicesModelProvider CreateServerModelProvider()
    {
        return new AnalysisServicesModelProvider(new FakeAnalysisServicesEngineClient(), new ApplicationSession());
    }

    /// <summary>
    /// Cancels the call that is looking for a report, as if the page reloaded in the meantime.
    /// </summary>
    private sealed class CancelingInstanceDiscovery(CancellationTokenSource cancellation, DesktopInstance instance)
        : IDesktopInstanceDiscovery
    {
        private readonly CancellationTokenSource _cancellation = cancellation;
        private readonly DesktopInstance _instance = instance;

        public IReadOnlyList<DesktopInstance> GetInstances()
        {
            _cancellation.Cancel();

            return [_instance];
        }

        public IReadOnlyList<int> GetProcessIds()
        {
            throw new NotSupportedException();
        }
    }
}
