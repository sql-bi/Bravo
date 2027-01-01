using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Threading;
using System.Threading.Tasks;
using Bravo.Core.AnalysisServices;
using Bravo.Core.Startup;
using Bravo.Core.Vpax;
using Bravo.Tests.Shared;
using Xunit;

namespace Bravo.Host.Tests.AnalysisServices;

/// <summary>
/// Tests the API on the model of a server. The tests of each feature cover what it does with any model.
/// </summary>
public sealed class AnalysisServicesModelApiTests : IAsyncLifetime
{
    private const string ProblemAddress = "https://docs.sqlbi.com/bravo/problems/analysis-services/";

    private readonly FakeAnalysisServicesEngineClient _engineClient = new();
    private readonly FakeFilePicker _filePicker = new();
    private readonly TemporaryFolder _folder = new();
    private BravoHostFixture _fixture = null!;
    private string _modelPath = null!;

    private static CancellationToken CancellationToken => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        _fixture = await BravoHostFixture.StartAsync(
            analysisServicesEngineClient: _engineClient,
            filePicker: _filePicker);
        // Handle the start without arguments first.
        using var ignored = await PostAsync("/api/startup/wait");
        _fixture.Start(new CommandLineArguments("secret-server", "Sales"), "Report");
        using var response = await PostAsync("/api/startup/wait");
        var startup = await response.ReadJsonAsync();
        _modelPath = $"/api/analysis-services/models/{startup["serverModel"]!["id"]}";
    }

    public async ValueTask DisposeAsync()
    {
        await _fixture.DisposeAsync();
        _folder.Dispose();
    }

    [Fact]
    public async Task Analyze_ReturnsModel()
    {
        using var response = await PostAsync($"{_modelPath}/analyze");

        var content = await response.ReadJsonAsync();
        Assert.Equal("Sales", (string?)content["model"]!["tables"]![0]!["name"]);
        Assert.Empty(content["tables"]!.AsArray());
    }

    [Fact]
    public async Task Analyze_ReturnsTablesToUserWhoCanOnlyQuery()
    {
        _engineClient.Content = FakeAnalysisServicesEngineClient.CreateTablesOnlyContent();

        using var response = await PostAsync($"{_modelPath}/analyze");

        var content = await response.ReadJsonAsync();
        Assert.False(content.ContainsKey("model"));
        Assert.Equal(
            """[{"name":"Sales","rowCount":2,"isDateTable":false,"hasColumns":true}]""",
            content["tables"]!.ToJsonString());
    }

    [Fact]
    public async Task Analyze_ReturnsReasonOfFailure()
    {
        var exception = new InvalidOperationException("The cause.");
        _engineClient.Content = AnalysisServicesErrors.DatabaseNotFound(exception);

        using var response = await PostAsync($"{_modelPath}/analyze");

        var problem = await response.ReadProblemAsync(HttpStatusCode.BadRequest);
        Assert.Equal($"{ProblemAddress}database-not-found", problem.Type);
        Assert.Equal("The cause.", problem.Detail);
    }

    [Fact]
    public async Task VpaxFile_SavesModelWithNameOfReport()
    {
        var path = Path.Combine(_folder.Path, "Report.vpax");
        _filePicker.Close(path);
        using var pick = await PostAsync($"{_modelPath}/vpax-files/pick");
        var file = await pick.ReadJsonAsync();

        using var response = await PostAsync($"{_modelPath}/vpax-files/{file["id"]}/save");

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal("Report", _filePicker.SuggestedName);
        using var stream = File.OpenRead(path);
        Assert.True(VpaxFile.Read(stream).IsSuccess);
    }

    [Fact]
    public async Task CsvExport_ExportsTable()
    {
        _filePicker.Close(_folder.Path);
        var options = new
        {
            encoding = "utf8",
            delimiter = "|",
            quoteText = false,
        };
        using var creation = await _fixture.Client.PostAsJsonAsync(
            $"{_modelPath}/csv-exports",
            new { tableNames = new[] { "Sales" }, options },
            CancellationToken);
        var export = await creation.ReadJsonAsync();

        using var response = await PostAsync($"/api/exports/{export["id"]}/run");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(["Sales.csv"], _folder.GetFileNames());
    }

    [Fact]
    public async Task UpdateMeasures_WritesExpressions()
    {
        var measure = new
        {
            tableName = "Sales",
            name = "Total Amount",
            expression = "SUM(Sales[Amount])",
            formattedExpression = "SUM ( Sales[Amount] )",
        };

        using var response = await _fixture.Client.PatchAsJsonAsync(
            $"{_modelPath}/measures",
            new { id = Guid.NewGuid(), measures = new[] { measure }, lineBreakStyle = "sameLine" },
            CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("SUM ( Sales[Amount] )", _engineClient.Measures["Total Amount"].Expression);
        Assert.StartsWith(
            "Data Source=secret-server;",
            _engineClient.Models.Single().CreateConnectionString("Bravo-1"));
    }

    [Fact]
    public async Task Api_RequiresApiKey()
    {
        using var response = await _fixture.AnonymousClient.PostAsync(
            $"{_modelPath}/analyze",
            content: null,
            CancellationToken);

        await response.ReadProblemAsync(HttpStatusCode.Unauthorized);
        Assert.Empty(_engineClient.Models);
    }

    private Task<HttpResponseMessage> PostAsync(string path)
    {
        return _fixture.Client.PostAsync(path, content: null, CancellationToken);
    }
}
