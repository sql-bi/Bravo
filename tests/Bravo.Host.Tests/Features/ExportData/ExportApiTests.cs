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
    private const string ReportPath = "/api/power-bi/desktop/reports/1000-50000";

    // The user can read the definition of the first one, and only query the second one.
    private const string SalesModelPath =
        "/api/power-bi/service/semantic-models/11111111-0000-0000-0000-000000000000";
    private const string BudgetModelPath =
        "/api/power-bi/service/semantic-models/22222222-0000-0000-0000-000000000000";

    private static readonly DesktopInstance s_sales = new(100, 1000, 50000, "Sales");

    private readonly FakeDesktopEngineClient _engineClient = new();
    private readonly FakeFileLauncher _fileLauncher = new();
    private readonly FakeFilePicker _filePicker = new();
    private readonly TemporaryFolder _folder = new();
    private readonly FakeDesktopInstanceDiscovery _instanceDiscovery = new(s_sales);
    private readonly FakeServiceEngineClient _serviceEngineClient = new();
    private BravoHostFixture _fixture = null!;
    private string _modelPath = ReportPath;

    private string WorkbookPath => Path.Combine(_folder.Path, "Report.xlsx");

    public async ValueTask InitializeAsync()
    {
        _engineClient.Tables = [SampleTable.Create("A/B", rowCount: 1), SampleTable.Create("Sales", rowCount: 2)];
        _fixture = await BravoHostFixture.StartAsync(
            instanceDiscovery: _instanceDiscovery,
            engineClient: _engineClient,
            filePicker: _filePicker,
            fileLauncher: _fileLauncher,
            serviceAuthenticator: new FakeServiceAuthenticator(),
            serviceEngineClient: _serviceEngineClient);
    }

    public async ValueTask DisposeAsync()
    {
        await _fixture.DisposeAsync();
        _folder.Dispose();
    }

    [Fact]
    public async Task CsvExport_WritesFilesToFolderThatUserPicked()
    {
        var export = await CreateCsvExportAsync("Sales", "A/B");
        Assert.Equal(["id"], export.Select(member => member.Key));
        Assert.Equal(["Sales.csv", "A_B.csv"], _filePicker.FileNames);

        using var response = await PostAsync($"/api/exports/{export["id"]}/run");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var tables = await response.Content.ReadFromJsonAsync<JsonArray>(TestContext.Current.CancellationToken);
        Assert.Equal(
            """[{"name":"Sales","rowCount":2,"rowsTruncated":false,"textTruncated":false},"""
                + """{"name":"A/B","rowCount":1,"rowsTruncated":false,"textTruncated":false}]""",
            tables!.ToJsonString());
        Assert.Equal(["A_B.csv", "Sales.csv"], _folder.GetFileNames());
        Assert.StartsWith("Amount|Order Date\r\n1|2024-01-02", _folder.ReadFile("Sales.csv"), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ExcelExport_WritesWorkbookThatUserPicked(bool includeSummary)
    {
        var export = await CreateExcelExportAsync(includeSummary, "Sales", "A/B");
        Assert.Equal(["id"], export.Select(member => member.Key));
        Assert.Equal([FileType.Xlsx], _filePicker.FileTypes);
        Assert.Equal("Sales", _filePicker.SuggestedName);

        using var response = await PostAsync($"/api/exports/{export["id"]}/run");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var tables = await response.Content.ReadFromJsonAsync<JsonArray>(TestContext.Current.CancellationToken);
        Assert.Equal(["Sales", "A/B"], tables!.Select(table => (string?)table!["name"]));
        Assert.Equal(["Report.xlsx"], _folder.GetFileNames());
        string[] sheetNames = includeSummary ? ["Sales", "A_B", "Bravo Export Summary"] : ["Sales", "A_B"];
        Assert.Equal(sheetNames, SavedWorkbook.Open(WorkbookPath).Sheets.Select(sheet => sheet.Name));
    }

    [Theory]
    [InlineData(true, HttpStatusCode.OK)]
    [InlineData(false, HttpStatusCode.BadRequest)]
    public async Task ExcelExport_ReplacesOnlyFileThatUserSaw(bool existsAtFirst, HttpStatusCode statusCode)
    {
        const string OldContent = "The old workbook";
        if (existsAtFirst)
        {
            File.WriteAllText(WorkbookPath, OldContent);
        }

        var export = await CreateExcelExportAsync(includeSummary: true, "Sales");
        File.WriteAllText(WorkbookPath, OldContent);

        using var response = await PostAsync($"/api/exports/{export["id"]}/run");

        Assert.Equal(statusCode, response.StatusCode);
        Assert.Equal(!existsAtFirst, _folder.ReadFile("Report.xlsx") == OldContent);
    }

    [Fact]
    public async Task CreateExcelExport_ChecksThatFileCanBeReplaced()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Only Windows locks an open file.");
        await CreateExcelExportAsync(includeSummary: true, "Sales");
        using var file = File.Create(WorkbookPath);

        var result = _filePicker.Validate!(WorkbookPath);

        Assert.Equal("export-data/file-not-replaceable", result.Error?.Code);
    }

    [Theory]
    [InlineData("csv-exports")]
    [InlineData("excel-exports")]
    public async Task CreateExport_ReturnsNoContentWhenUserCancels(string exports)
    {
        _filePicker.Close(null);

        using var response = await PostExportAsync(exports, "Sales");

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
    }

    [Theory]
    [InlineData("csv-exports")]
    [InlineData("excel-exports")]
    public async Task CreateExport_ShowsNoDialogForClosedReport(string exports)
    {
        _instanceDiscovery.Instances = [];

        using var response = await PostExportAsync(exports, "Sales");

        var problem = await response.ReadProblemAsync(HttpStatusCode.BadRequest);
        Assert.Equal("https://docs.sqlbi.com/bravo/problems/power-bi/desktop/report-closed", problem.Type);
        Assert.Equal(0, _filePicker.Count);
    }

    [Theory]
    [InlineData("csv-exports")]
    [InlineData("excel-exports")]
    public async Task CreateExport_ShowsNoDialogForTableThatIsGone(string exports)
    {
        using var response = await PostExportAsync(exports, "Sales", "Old");

        var problem = await response.ReadProblemAsync(HttpStatusCode.BadRequest);
        Assert.Equal("https://docs.sqlbi.com/bravo/problems/export-data/tables-not-found", problem.Type);
        Assert.Equal("'Old'", problem.Detail);
        Assert.Equal(0, _filePicker.Count);
    }

    [Theory]
    [InlineData(SalesModelPath, "Sales")]
    [InlineData(BudgetModelPath, "Budget")]
    public async Task ExcelExport_ExportsSemanticModel(string modelPath, string name)
    {
        await _fixture.SignInAsync();
        _modelPath = modelPath;

        var export = await CreateExcelExportAsync(includeSummary: false, "Sales");
        using var response = await PostAsync($"/api/exports/{export["id"]}/run");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(name, _filePicker.SuggestedName);
        Assert.Equal(["Sales"], SavedWorkbook.Open(WorkbookPath).Sheets.Select(sheet => sheet.Name));
    }

    [Fact]
    public async Task CsvExport_ExportsSemanticModel()
    {
        await _fixture.SignInAsync();
        _modelPath = BudgetModelPath;

        var export = await CreateCsvExportAsync("Sales");
        using var response = await PostAsync($"/api/exports/{export["id"]}/run");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.StartsWith("Amount|Order Date\r\n1|2024-01-02", _folder.ReadFile("Sales.csv"), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("csv-exports")]
    [InlineData("excel-exports")]
    public async Task CreateExport_ShowsNoDialogBeforeSignIn(string exports)
    {
        _modelPath = SalesModelPath;

        using var response = await PostExportAsync(exports, "Sales");

        var problem = await response.ReadProblemAsync(HttpStatusCode.BadRequest);
        Assert.Equal("https://docs.sqlbi.com/bravo/problems/power-bi/service/sign-in-required", problem.Type);
        Assert.Equal(0, _filePicker.Count);
    }

    [Theory]
    [InlineData("\"")]
    [InlineData(" ")]
    [InlineData("\n")]
    public async Task CreateCsvExport_RefusesInvalidDelimiter(string delimiter)
    {
        using var response = await PostCsvExportAsync(["Sales"], delimiter);

        await response.ReadProblemAsync(HttpStatusCode.BadRequest);
        Assert.Equal(0, _filePicker.Count);
    }

    [Fact]
    public async Task RunExport_RunsOnlyOnce()
    {
        var export = await CreateCsvExportAsync("Sales");

        using var response = await PostAsync($"/api/exports/{export["id"]}/run");
        using var secondResponse = await PostAsync($"/api/exports/{export["id"]}/run");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, secondResponse.StatusCode);
    }

    [Fact]
    public async Task RunExport_ReportsProgressAndStopsWhenRequestIsAborted()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var export = await CreateCsvExportAsync("Sales");
        _engineClient.SlowTables = ["Sales"];
        using var requestCancellation = new CancellationTokenSource();
        var response = _fixture.Client.PostAsync(
            $"/api/exports/{export["id"]}/run",
            content: null,
            requestCancellation.Token);
        await _engineClient.TableReadStarted.WaitAsync(TimeSpan.FromSeconds(10), cancellationToken);

        using var progressResponse = await _fixture.Client.GetAsync($"/api/exports/{export["id"]}", cancellationToken);
        var progress = await progressResponse.ReadJsonAsync();
        Assert.Equal("Sales", (string?)progress["name"]);
        Assert.Equal(2, (int?)progress["rowCount"]);
        Assert.Single(_folder.GetFileNames());

        await requestCancellation.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => response);
        await _engineClient.TableReadCanceled.WaitAsync(TimeSpan.FromSeconds(10), cancellationToken);
        // The host ends the request, and with it the export, before it stops.
        await _fixture.StopAsync();
        Assert.Empty(_folder.GetFileNames());
    }

    [Fact]
    public async Task OpenExport_ShowsFolderOfCsvExport()
    {
        var export = await CreateCsvExportAsync("Sales");
        using var earlyResponse = await PostAsync($"/api/exports/{export["id"]}/open");
        using var runResponse = await PostAsync($"/api/exports/{export["id"]}/run");

        using var response = await PostAsync($"/api/exports/{export["id"]}/open");

        Assert.Equal(HttpStatusCode.NotFound, earlyResponse.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal([_folder.Path], _fileLauncher.Folders);
    }

    [Fact]
    public async Task OpenExport_ShowsWorkbookOfExcelExport()
    {
        var export = await CreateExcelExportAsync(includeSummary: true, "Sales");
        using var runResponse = await PostAsync($"/api/exports/{export["id"]}/run");

        using var response = await PostAsync($"/api/exports/{export["id"]}/open");

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal([WorkbookPath], _fileLauncher.Files);
    }

    [Fact]
    public async Task OpenExport_ReturnsProblemIfFileIsGone()
    {
        var export = await CreateExcelExportAsync(includeSummary: true, "Sales");
        using var runResponse = await PostAsync($"/api/exports/{export["id"]}/run");
        _fileLauncher.Result = FileErrors.FileNotFound;

        using var response = await PostAsync($"/api/exports/{export["id"]}/open");

        var problem = await response.ReadProblemAsync(HttpStatusCode.BadRequest);
        Assert.Equal("https://docs.sqlbi.com/bravo/problems/files/file-not-found", problem.Type);
    }

    [Theory]
    [InlineData("run")]
    [InlineData("open")]
    public async Task Export_ReturnsNotFoundForUnknownId(string action)
    {
        using var response = await PostAsync($"/api/exports/{Guid.NewGuid()}/{action}");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Empty(_fileLauncher.Files);
        Assert.Empty(_fileLauncher.Folders);
    }

    private async Task<JsonObject> CreateCsvExportAsync(params string[] tableNames)
    {
        _filePicker.Close(_folder.Path);
        using var response = await PostExportAsync("csv-exports", tableNames);

        return await response.ReadJsonAsync();
    }

    private async Task<JsonObject> CreateExcelExportAsync(bool includeSummary, params string[] tableNames)
    {
        _filePicker.Close(WorkbookPath);
        using var response = await PostExcelExportAsync(tableNames, includeSummary);

        return await response.ReadJsonAsync();
    }

    private Task<HttpResponseMessage> PostAsync(string path)
    {
        return _fixture.Client.PostAsync(path, content: null, TestContext.Current.CancellationToken);
    }

    private Task<HttpResponseMessage> PostExportAsync(string exports, params string[] tableNames)
    {
        return exports == "csv-exports"
            ? PostCsvExportAsync(tableNames, delimiter: "|")
            : PostExcelExportAsync(tableNames, includeSummary: true);
    }

    private Task<HttpResponseMessage> PostCsvExportAsync(string[] tableNames, string delimiter)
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

        return _fixture.Client.PostAsJsonAsync(
            $"{_modelPath}/csv-exports",
            request,
            TestContext.Current.CancellationToken);
    }

    private Task<HttpResponseMessage> PostExcelExportAsync(string[] tableNames, bool includeSummary)
    {
        var request = new
        {
            tableNames,
            options = new
            {
                includeSummary,
            },
        };

        return _fixture.Client.PostAsJsonAsync(
            $"{_modelPath}/excel-exports",
            request,
            TestContext.Current.CancellationToken);
    }
}
