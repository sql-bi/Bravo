using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Bravo.Core.AnalysisServices;
using Bravo.Core.PowerBI.Desktop;
using Bravo.Tests.Shared;
using Dax.Template;
using Dax.Template.Model;
using Dax.Vpax.Tools;
using Microsoft.AnalysisServices.Tabular;
using Xunit;
using Model = Microsoft.AnalysisServices.Tabular.Model;

namespace Bravo.Core.Tests.PowerBI.Desktop;

public sealed class DesktopReportProviderTests
{
    private readonly FakeDesktopEngineClient _engineClient = new();
    private readonly FakeDesktopInstanceDiscovery _instanceDiscovery =
        new(new DesktopInstance(100, 1000, 50000, "Sales"));
    private readonly DesktopReportProvider _provider;

    public DesktopReportProviderTests()
    {
        _provider = new DesktopReportProvider(_engineClient, _instanceDiscovery);
    }

    [Fact]
    public void FindReport_ReturnsReportOfServer()
    {
        _instanceDiscovery.Instances =
        [
            new DesktopInstance(100, 1000, 50000, "Sales"),
            new DesktopInstance(101, 1001, 50001, "Budget"),
        ];

        var report = _provider.FindReport("localhost:50001");

        Assert.Equal(new DesktopReport("1001-50001", "Budget"), report);
    }

    [Theory]
    [InlineData("localhost:50001")]
    [InlineData("localhost:50000;Timeout=1")]
    [InlineData("localhost")]
    [InlineData("server:50000")]
    [InlineData("192.0.2.1:50000")]
    [InlineData("asazure://localhost:50000")]
    [InlineData("")]
    public void FindReport_ReturnsNullForOtherServer(string server)
    {
        Assert.Null(_provider.FindReport(server));
    }

    [Fact]
    public async Task GetModelAsync_RecognizesPowerBIDesktopForReportServer()
    {
        var model = await _provider.GetModelAsync("1000-50000", TestContext.Current.CancellationToken);
        // A server that isn't connected isn't in the mode of the regular Power BI Desktop.
        new Server().Databases.Add(_engineClient.TomDatabase);
        var otherModel = await _provider.GetModelAsync("1000-50000", TestContext.Current.CancellationToken);

        Assert.False(model.Value.IsForReportServer);
        Assert.True(otherModel.Value.IsForReportServer);
    }

    [Fact]
    public async Task GetModelAsync_ReturnsModelOfReport()
    {
        var model = await _provider.GetModelAsync("1000-50000", TestContext.Current.CancellationToken);

        Assert.Equal("Sales", Assert.Single(model.Value.Tables).Name);
        // Only the Tabular database says which measures Manage Dates created.
        Assert.Single(model.Value.Measures, measure => measure.IsCreatedByManageDates);
    }

    [Theory]
    [InlineData("1000-50001")]
    [InlineData("1001-50000")]
    [InlineData("localhost:50000")]
    public async Task GetModelAsync_ReturnsReportClosedForUnknownReport(string reportId)
    {
        var model = await _provider.GetModelAsync(reportId, TestContext.Current.CancellationToken);

        Assert.Same(DesktopReportErrors.ReportClosed, model.Error);
        Assert.False(_engineClient.ExtractionStarted.IsCompleted);
    }

    [Theory]
    [InlineData("Sales", "Sales")]
    [InlineData("Sales.2024", "Sales.2024")]
    [InlineData("Sales - Power BI Desktop", "Sales")]
    [InlineData("Sales [Read-Only] - Power BI Desktop", "Sales")]
    [InlineData("Untitled - Power BI Desktop", "Untitled")]
    [InlineData("", "")]
    public async Task GetFileNameAsync_ReturnsNameInTitle(string title, string expected)
    {
        _instanceDiscovery.Instances = [new DesktopInstance(100, 1000, 50000, title)];

        var fileName = await _provider.GetFileNameAsync("1000-50000", TestContext.Current.CancellationToken);

        Assert.Equal(expected, fileName.Value);
    }

    [Fact]
    public async Task GetFileNameAsync_ReturnsReportClosedForUnknownReport()
    {
        var fileName = await _provider.GetFileNameAsync("1000-50001", TestContext.Current.CancellationToken);

        Assert.Same(DesktopReportErrors.ReportClosed, fileName.Error);
    }

    [Fact]
    public async Task GetVpaxContentAsync_ReturnsContentOfReport()
    {
        var content = await _provider.GetVpaxContentAsync("1000-50000", TestContext.Current.CancellationToken);

        Assert.Same(_engineClient.VpaxContent.Value.TomDatabase, content.Value.TomDatabase);
    }

    [Fact]
    public async Task GetVpaxContentAsync_ReturnsErrorOfEngine()
    {
        var error = DesktopReportErrors.ReadFailed(new InvalidOperationException("A column has an error."));
        _engineClient.VpaxContent = error;

        var content = await _provider.GetVpaxContentAsync("1000-50000", TestContext.Current.CancellationToken);

        Assert.Same(error, content.Error);
    }

    [Fact]
    public async Task GetVpaxContentAsync_ReturnsReportClosedWhenReportClosesDuringRead()
    {
        _engineClient.IsReadingStatistics = true;
        _engineClient.VpaxContent = DesktopReportErrors.ConnectionFailed(new InvalidOperationException("Lost"));
        var reading = _provider.GetVpaxContentAsync("1000-50000", TestContext.Current.CancellationToken);

        _instanceDiscovery.Instances = [];
        _engineClient.IsReadingStatistics = false;

        Assert.Same(DesktopReportErrors.ReportClosed, (await reading).Error);
    }

    [Theory]
    [InlineData("Sales", true, "Sales", false)]
    [InlineData("Sales", false, "Sales", false)]
    [InlineData("Untitled - Power BI Desktop", true, "Untitled", false)]
    [InlineData("Untitled - Power BI Desktop", false, "Untitled", true)]
    [InlineData("Sales [Read-Only] - Power BI Desktop", false, "Sales [Read-Only]", false)]
    [InlineData("", false, "localhost:50000", true)]
    public async Task GetReportsAsync_ReturnsOpenReport(string title, bool hasModel, string name, bool isLoading)
    {
        _engineClient.ModelCheck = hasModel
            ? Result.Success
            : DesktopReportErrors.NotResponding(new TimeoutException());
        _instanceDiscovery.Instances = [new DesktopInstance(100, 1000, 50000, title)];

        var reports = await _provider.GetReportsAsync(TestContext.Current.CancellationToken);

        Assert.Equal([new DesktopReport("1000-50000", name) { IsLoading = isLoading }], reports);
    }

    [Fact]
    public async Task GetReportsAsync_RecognizesLiveConnection()
    {
        _engineClient.ModelCheck = DesktopReportErrors.LiveConnection;
        _instanceDiscovery.Instances = [new DesktopInstance(100, 1000, 50000, "Sales")];

        var reports = await _provider.GetReportsAsync(TestContext.Current.CancellationToken);

        Assert.Equal([new DesktopReport("1000-50000", "Sales") { HasLiveConnection = true }], reports);
    }

    [Fact]
    public async Task GetReportsAsync_AsksAllInstancesAtOnce()
    {
        var instances = Enumerable
            .Range(1, 3)
            .Select(number => new DesktopInstance(
                100 + number,
                1000 + number,
                50000 + number,
                $"Untitled {number} - Power BI Desktop"))
            .ToArray();
        var engineClient = new SlowDesktopEngineClient(expectedCalls: instances.Length);
        var provider = new DesktopReportProvider(engineClient, new FakeDesktopInstanceDiscovery(instances));

        var reports = await provider.GetReportsAsync(TestContext.Current.CancellationToken);

        Assert.Equal(["Untitled 1", "Untitled 2", "Untitled 3"], reports.Select(report => report.Name));
    }

    [Fact]
    public async Task PreviewModelAsync_ReturnsChangesWithRows()
    {
        var changes = await _provider.PreviewModelAsync(
            "1000-50000",
            AddTable,
            rowCount: 3,
            TestContext.Current.CancellationToken);

        var table = Assert.Single(changes.Value.ModifiedObjects);
        Assert.Equal("Date", table.Name);
        Assert.Equal(3, Assert.IsType<IReadOnlyList<object>>(table.Preview, exactMatch: false).Count);
    }

    [Fact]
    public async Task ReadModelAsync_ReadsModelOfReport()
    {
        var culture = await _provider.ReadModelAsync<string>(
            "1000-50000",
            model => model.Culture,
            TestContext.Current.CancellationToken);

        Assert.Equal("en-US", culture.Value);
    }

    [Fact]
    public async Task ReadTablesAsync_ReadsTablesOfReport()
    {
        var tableNames = await _provider.ReadTablesAsync<string[]>(
            "1000-50000",
            tables => tables.TableNames.ToArray(),
            TestContext.Current.CancellationToken);

        Assert.Equal(["Sales"], tableNames.Value);
    }

    [Fact]
    public async Task UpdateModelAsync_UpdatesModelOfReport()
    {
        var name = await _provider.UpdateModelAsync("1000-50000", Rename, TestContext.Current.CancellationToken);

        Assert.Equal("Renamed", name.Value);
        Assert.Equal("Renamed", _engineClient.TomDatabase.Model.Name);
    }

    [Fact]
    public async Task UpdateModelAsync_ReturnsReportClosedForUnknownReport()
    {
        var name = await _provider.UpdateModelAsync("1000-50001", Rename, TestContext.Current.CancellationToken);

        Assert.Same(DesktopReportErrors.ReportClosed, name.Error);
        Assert.False(_engineClient.UpdateStarted.IsCompleted);
    }

    [Fact]
    public async Task UpdateModelAsync_ReturnsReportClosedWhenReportClosesDuringUpdate()
    {
        _engineClient.IsRefreshing = true;
        _engineClient.UpdateFailure = DesktopReportErrors.ConnectionFailed(new InvalidOperationException("Lost"));
        var update = _provider.UpdateModelAsync("1000-50000", Rename, TestContext.Current.CancellationToken);

        _instanceDiscovery.Instances = [];
        _engineClient.IsRefreshing = false;

        Assert.Same(DesktopReportErrors.ReportClosed, (await update).Error);
    }

    private static Result<ModelChanges> AddTable(Model model)
    {
        model.Tables.Add(new Table
        {
            Name = "Date",
            Columns =
            {
                new CalculatedTableColumn
                {
                    Name = "Date",
                    DataType = DataType.DateTime,
                },
            },
        });

        return Engine.GetModelChanges(model);
    }

    private static Result<string> Rename(Model model)
    {
        model.Name = "Renamed";

        return model.Name;
    }

    /// <summary>
    /// Answers only once it has been asked about every instance, so a provider that waits for one answer before it asks
    /// for the next gets none.
    /// </summary>
    private sealed class SlowDesktopEngineClient(int expectedCalls) : IDesktopEngineClient
    {
        private readonly TaskCompletionSource _allCallsArrived = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly int _expectedCalls = expectedCalls;
        private int _calls;

        public Task<Result<VpaxTools.VpaxContent>> GetVpaxContentAsync(
            DesktopInstance instance,
            CancellationToken cancellationToken)
        {
            throw new NotSupportedException();
        }

        public Task<Result<VpaxTools.VpaxContent>> GetVpaxContentWithStatisticsAsync(
            DesktopInstance instance,
            CancellationToken cancellationToken)
        {
            throw new NotSupportedException();
        }

        public async Task<Result> CheckModelAsync(DesktopInstance instance, CancellationToken cancellationToken)
        {
            if (Interlocked.Increment(ref _calls) == _expectedCalls)
            {
                _allCallsArrived.SetResult();
            }

            await _allCallsArrived.Task.WaitAsync(TimeSpan.FromSeconds(10), cancellationToken);

            return Result.Success;
        }

        public Task<Result<ModelChanges>> PreviewModelAsync(
            DesktopInstance instance,
            Func<Model, Result<ModelChanges>> change,
            int rowCount,
            CancellationToken cancellationToken)
        {
            throw new NotSupportedException();
        }

        public Task<Result<T>> ReadModelAsync<T>(
            DesktopInstance instance,
            Func<Model, Result<T>> read,
            CancellationToken cancellationToken)
            where T : notnull
        {
            throw new NotSupportedException();
        }

        public Task<Result<T>> ReadTablesAsync<T>(
            DesktopInstance instance,
            Func<TableReader, Result<T>> read,
            CancellationToken cancellationToken)
            where T : notnull
        {
            throw new NotSupportedException();
        }

        public Task<Result<T>> UpdateModelAsync<T>(
            DesktopInstance instance,
            Func<Model, Result<T>> update,
            CancellationToken cancellationToken)
            where T : notnull
        {
            throw new NotSupportedException();
        }
    }
}
