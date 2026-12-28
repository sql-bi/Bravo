using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Bravo.Core.Files;
using Bravo.Core.PowerBI.Desktop;
using Bravo.Tests.Shared;
using Xunit;

namespace Bravo.Host.Tests.Features.ExportData;

public sealed class ExportApiTests : IAsyncLifetime
{
    private const string CreatePath = "/api/power-bi/desktop/reports/1000-50000/exports";

    private static readonly DesktopInstance s_sales = new(100, 1000, 50000, "Sales");

    private readonly FakeDesktopEngineClient _engineClient = new();
    private readonly FakeFilePicker _filePicker = new();
    private readonly TemporaryFolder _folder = new();
    private readonly FakeFolderLauncher _folderLauncher = new();
    private readonly FakeDesktopInstanceDiscovery _instanceDiscovery = new(s_sales);
    private BravoHostFixture _fixture = null!;

    public async ValueTask InitializeAsync()
    {
        _engineClient.Tables = [SampleTable.Create("A/B", rowCount: 1), SampleTable.Create("Sales", rowCount: 2)];
        _fixture = await BravoHostFixture.StartAsync(
            instanceDiscovery: _instanceDiscovery,
            engineClient: _engineClient,
            filePicker: _filePicker,
            folderLauncher: _folderLauncher);
    }

    public async ValueTask DisposeAsync()
    {
        await _fixture.DisposeAsync();
        _folder.Dispose();
    }

    [Fact]
    public async Task Export_WritesFilesToFolderThatUserPicked()
    {
        var export = await CreateExportAsync("Sales", "A/B");
        Assert.Equal(["id"], export.Select(member => member.Key));
        Assert.Equal(["Sales.csv", "A_B.csv"], _filePicker.FileNames);

        using var response = await PostAsync($"/api/exports/{export["id"]}/run");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var tables = await response.Content.ReadFromJsonAsync<JsonArray>(TestContext.Current.CancellationToken);
        Assert.Equal(
            """[{"name":"Sales","rowCount":2},{"name":"A/B","rowCount":1}]""",
            tables!.ToJsonString());
        Assert.Equal(["A_B.csv", "Sales.csv"], _folder.GetFileNames());
        Assert.StartsWith("Amount|Order Date\r\n1|2024-01-02", _folder.ReadFile("Sales.csv"), StringComparison.Ordinal);
    }

    [Fact]
    public async Task CreateExport_ReturnsNoContentWhenUserCancels()
    {
        _filePicker.Close(null);

        using var response = await PostExportAsync("Sales");

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
    }

    [Fact]
    public async Task CreateExport_ShowsNoDialogForClosedReport()
    {
        _instanceDiscovery.Instances = [];

        using var response = await PostExportAsync("Sales");

        var problem = await response.ReadProblemAsync(HttpStatusCode.BadRequest);
        Assert.Equal("https://docs.sqlbi.com/bravo/problems/power-bi/desktop/report-closed", problem.Type);
        Assert.Equal(0, _filePicker.Count);
    }

    [Fact]
    public async Task CreateExport_ShowsNoDialogForTableThatIsGone()
    {
        using var response = await PostExportAsync("Sales", "Old");

        var problem = await response.ReadProblemAsync(HttpStatusCode.BadRequest);
        Assert.Equal("https://docs.sqlbi.com/bravo/problems/export-data/tables-not-found", problem.Type);
        Assert.Equal("'Old'", problem.Detail);
        Assert.Equal(0, _filePicker.Count);
    }

    [Theory]
    [InlineData("\"")]
    [InlineData(" ")]
    [InlineData("\n")]
    public async Task CreateExport_RefusesInvalidDelimiter(string delimiter)
    {
        using var response = await PostExportAsync(["Sales"], delimiter);

        await response.ReadProblemAsync(HttpStatusCode.BadRequest);
        Assert.Equal(0, _filePicker.Count);
    }

    [Fact]
    public async Task RunExport_RunsOnlyOnce()
    {
        var export = await CreateExportAsync("Sales");

        using var response = await PostAsync($"/api/exports/{export["id"]}/run");
        using var secondResponse = await PostAsync($"/api/exports/{export["id"]}/run");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, secondResponse.StatusCode);
    }

    [Fact]
    public async Task RunExport_ReportsProgressAndStopsWhenRequestIsAborted()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var export = await CreateExportAsync("Sales");
        _engineClient.SlowTables = ["Sales"];
        using var requestCancellation = new CancellationTokenSource();
        var response = _fixture.Client.PostAsync(
            $"/api/exports/{export["id"]}/run",
            content: null,
            requestCancellation.Token);
        await _engineClient.TableReadStarted.WaitAsync(TimeSpan.FromSeconds(10), cancellationToken);

        using var progressResponse = await _fixture.Client.GetAsync($"/api/exports/{export["id"]}", cancellationToken);
        var progress = await progressResponse.ReadJsonAsync();
        Assert.Equal("""{"name":"Sales","rowCount":2}""", progress.ToJsonString());
        Assert.Single(_folder.GetFileNames());

        await requestCancellation.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => response);
        await _engineClient.TableReadCanceled.WaitAsync(TimeSpan.FromSeconds(10), cancellationToken);
        // The host ends the request, and with it the export, before it stops.
        await _fixture.StopAsync();
        Assert.Empty(_folder.GetFileNames());
    }

    [Fact]
    public async Task OpenFolder_ShowsFolderOfExport()
    {
        var export = await CreateExportAsync("Sales");
        using var earlyResponse = await PostAsync($"/api/exports/{export["id"]}/open-folder");
        using var runResponse = await PostAsync($"/api/exports/{export["id"]}/run");

        using var response = await PostAsync($"/api/exports/{export["id"]}/open-folder");

        Assert.Equal(HttpStatusCode.NotFound, earlyResponse.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal([_folder.Path], _folderLauncher.Paths);
    }

    [Fact]
    public async Task OpenFolder_ReturnsProblemIfFolderIsGone()
    {
        var export = await CreateExportAsync("Sales");
        using var runResponse = await PostAsync($"/api/exports/{export["id"]}/run");
        _folderLauncher.Result = FileErrors.FolderNotFound;

        using var response = await PostAsync($"/api/exports/{export["id"]}/open-folder");

        var problem = await response.ReadProblemAsync(HttpStatusCode.BadRequest);
        Assert.Equal("https://docs.sqlbi.com/bravo/problems/files/folder-not-found", problem.Type);
    }

    [Theory]
    [InlineData("run")]
    [InlineData("open-folder")]
    public async Task Export_ReturnsNotFoundForUnknownId(string action)
    {
        using var response = await PostAsync($"/api/exports/{Guid.NewGuid()}/{action}");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Empty(_folderLauncher.Paths);
    }

    private async Task<JsonObject> CreateExportAsync(params string[] tableNames)
    {
        _filePicker.Close(_folder.Path);
        using var response = await PostExportAsync(tableNames);

        return await response.ReadJsonAsync();
    }

    private Task<HttpResponseMessage> PostAsync(string path)
    {
        return _fixture.Client.PostAsync(path, content: null, TestContext.Current.CancellationToken);
    }

    private Task<HttpResponseMessage> PostExportAsync(params string[] tableNames)
    {
        return PostExportAsync(tableNames, delimiter: "|");
    }

    private Task<HttpResponseMessage> PostExportAsync(string[] tableNames, string delimiter)
    {
        var request = new
        {
            tableNames,
            options = new
            {
                encoding = "utf8",
                delimiter,
                quoteText = false,
            },
        };

        return _fixture.Client.PostAsJsonAsync(CreatePath, request, TestContext.Current.CancellationToken);
    }
}
