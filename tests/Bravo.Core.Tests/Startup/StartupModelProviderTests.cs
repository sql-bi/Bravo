using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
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
        _provider = new StartupModelProvider(_startups, reportProvider);
    }

    private static CancellationToken CancellationToken => TestContext.Current.CancellationToken;

    [Fact]
    public async Task GetNextAsync_ReturnsNothingWithoutArguments()
    {
        _startups.Enqueue(CommandLineArguments.None);

        var result = await _provider.GetNextAsync(CancellationToken);

        Assert.Equal(new StartupResult(), result);
    }

    [Fact]
    public async Task GetNextAsync_ReturnsReportAndErrorOfArguments()
    {
        _startups.Enqueue(new CommandLineArguments(s_instance.Server, "Sales", s_argumentsError));

        var result = await _provider.GetNextAsync(CancellationToken);

        Assert.Equal("1000-50000", result.Report?.Id);
        Assert.Same(s_argumentsError, result.Error);
    }

    [Fact]
    public async Task GetNextAsync_PrefersErrorOfReport()
    {
        _startups.Enqueue(new CommandLineArguments("localhost:50001", "Sales", s_argumentsError));

        var result = await _provider.GetNextAsync(CancellationToken);

        Assert.Null(result.Report);
        Assert.Same(DesktopReportErrors.ReportClosed, result.Error);
    }

    [Theory]
    [InlineData("pbiazure://api.powerbi.com")]
    [InlineData("PBIAZURE://api.powerbi.com/")]
    public async Task GetNextAsync_ReturnsIdOfSemanticModel(string server)
    {
        _startups.Enqueue(new CommandLineArguments(server, "11111111-0000-0000-0000-000000000000", s_argumentsError));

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
        _startups.Enqueue(new CommandLineArguments(Server, "Sales", s_argumentsError));

        var result = await _provider.GetNextAsync(CancellationToken);

        var expected = new StartupResult
        {
            SemanticModelName = new ServiceSemanticModelName("myorg", "Finance Team", "Sales"),
            Error = s_argumentsError,
        };
        Assert.Equal(expected, result);
    }

    [Theory]
    [InlineData("asazure://westeurope.asazure.windows.net/server")]
    [InlineData("powerbi://api.powerbi.com")]
    [InlineData(@"SERVER\TABULAR")]
    [InlineData("localhost")]
    [InlineData("127.0.0.1:50000")]
    public async Task GetNextAsync_RejectsOtherServer(string server)
    {
        _startups.Enqueue(new CommandLineArguments(server, "Sales", s_argumentsError));

        var result = await _provider.GetNextAsync(CancellationToken);

        Assert.Equal(new StartupResult { Error = StartupErrors.UnsupportedServer }, result);
    }

    [Fact]
    public async Task GetNextAsync_KeepsArgumentsWhenCanceled()
    {
        using var cancellation = new CancellationTokenSource();
        var instanceDiscovery = new CancelingInstanceDiscovery(cancellation, s_instance);
        var reportProvider = new DesktopReportProvider(new FakeDesktopEngineClient(), instanceDiscovery);
        var provider = new StartupModelProvider(_startups, reportProvider);
        _startups.Enqueue(new CommandLineArguments(s_instance.Server, "Sales"));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => provider.GetNextAsync(cancellation.Token));
        var result = await provider.GetNextAsync(CancellationToken);

        Assert.Equal("1000-50000", result.Report?.Id);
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
