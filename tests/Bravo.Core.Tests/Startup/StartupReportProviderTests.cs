using System;
using System.Threading;
using System.Threading.Tasks;
using Bravo.Core.PowerBI.Desktop;
using Bravo.Core.Startup;
using Bravo.Tests.Shared;
using Xunit;

namespace Bravo.Core.Tests.Startup;

public sealed class StartupReportProviderTests
{
    // With this title, the search for the report has to ask the engine.
    private static readonly DesktopInstance s_instance = new(100, 1000, 50000, "Untitled - Power BI Desktop");
    private static readonly Error s_argumentsError = StartupErrors.InvalidArguments(["A mistake."]);

    private readonly FakeDesktopEngineClient _engineClient = new();
    private readonly StartupReportProvider _provider;
    private readonly StartupQueue _startups = new();

    public StartupReportProviderTests()
    {
        var reportProvider = new DesktopReportProvider(_engineClient, new FakeDesktopInstanceDiscovery(s_instance));
        _provider = new StartupReportProvider(_startups, reportProvider);
    }

    private static CancellationToken CancellationToken => TestContext.Current.CancellationToken;

    [Fact]
    public async Task GetNextAsync_ReturnsNothingWithoutArguments()
    {
        _startups.Enqueue(CommandLineArguments.None);

        var result = await _provider.GetNextAsync(CancellationToken);

        Assert.Equal(new StartupResult(Report: null, Error: null), result);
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

    [Fact]
    public async Task GetNextAsync_KeepsArgumentsWhenCanceled()
    {
        _engineClient.FrozenInstances = [s_instance];
        _startups.Enqueue(new CommandLineArguments(s_instance.Server, "Sales"));
        using var cancellation = new CancellationTokenSource(TimeSpan.FromMilliseconds(100));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => _provider.GetNextAsync(cancellation.Token));
        _engineClient.FrozenInstances = [];
        var result = await _provider.GetNextAsync(CancellationToken);

        Assert.Equal("1000-50000", result.Report?.Id);
    }
}
