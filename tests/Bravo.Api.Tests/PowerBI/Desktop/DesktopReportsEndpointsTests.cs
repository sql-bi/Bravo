using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using Bravo.Core.Errors;
using Bravo.Core.PowerBI.Desktop;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using Xunit;

namespace Bravo.Api.Tests.PowerBI.Desktop;

public sealed class DesktopReportsEndpointsTests
{
    private const string Route = "/power-bi/desktop/reports";

    private const string OpenRoute = "/power-bi/desktop/reports/open";

    // A member that has no value is omitted from the JSON, never written as null, and the connection mode is
    // written as its name.
    [Fact]
    public async Task ListDesktopReports_ReportsInEveryConnectionMode_ReturnsEachWithTheMembersThatItHas()
    {
        await using var api = await TestApi.StartAsync();
        DesktopReport[] reports =
        [
            new()
            {
                ProcessId = 9188,
                Name = "Sales",
                ServerName = "localhost:51000",
                DatabaseName = "8f3c1d2e",
                ConnectionMode = DesktopReportConnectionMode.Supported,
            },
            new() { ProcessId = 4242, ConnectionMode = DesktopReportConnectionMode.UnsupportedProcessNotReady },
            new()
            {
                ProcessId = 5000,
                Name = "NoEngine",
                ConnectionMode = DesktopReportConnectionMode.UnsupportedAnalysisServicesProcessNotFound,
            },
            new()
            {
                ProcessId = 6000,
                Name = "Starting",
                ConnectionMode = DesktopReportConnectionMode.UnsupportedAnalysisServicesConnectionNotFound,
            },
            new() { ProcessId = 7000, Name = "Other", ConnectionMode = DesktopReportConnectionMode.UnsupportedAnalysisServicesCompatibilityMode },
            new() { ProcessId = 7001, Name = "Live", ConnectionMode = DesktopReportConnectionMode.UnsupportedDatabaseCollectionEmpty },
            new() { ProcessId = 7002, Name = "Two", ConnectionMode = DesktopReportConnectionMode.UnsupportedDatabaseCollectionUnexpectedCount },
            new() { ProcessId = 7003, Name = "Failed", ConnectionMode = DesktopReportConnectionMode.UnsupportedConnectionException },
        ];
        api.DesktopReports.GetReports().Returns(reports);

        using var response = await api.Client.GetAsync(Route, TestContext.Current.CancellationToken);

        var expected = """
            [
              {
                "id": 9188,
                "reportName": "Sales",
                "serverName": "localhost:51000",
                "databaseName": "8f3c1d2e",
                "connectionMode": "Supported"
              },
              { "id": 4242, "connectionMode": "UnsupportedProcessNotReady" },
              { "id": 5000, "reportName": "NoEngine", "connectionMode": "UnsupportedAnalysisServicesProcessNotFound" },
              { "id": 6000, "reportName": "Starting", "connectionMode": "UnsupportedAnalysisServicesConnectionNotFound" },
              { "id": 7000, "reportName": "Other", "connectionMode": "UnsupportedAnalysisServicesCompatibilityMode" },
              { "id": 7001, "reportName": "Live", "connectionMode": "UnsupportedDatabaseCollectionEmpty" },
              { "id": 7002, "reportName": "Two", "connectionMode": "UnsupportedDatabaseCollectionUnexpectedCount" },
              { "id": 7003, "reportName": "Failed", "connectionMode": "UnsupportedConnectionException" }
            ]
            """;
        var actual = await response.ReadJsonAsync();
        using var expectedDocument = JsonDocument.Parse(expected);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(JsonElement.DeepEquals(expectedDocument.RootElement, actual), actual.GetRawText());
    }

    [Fact]
    public async Task ListDesktopReports_PowerBIDesktopNotRunning_ReturnsAnEmptyList()
    {
        await using var api = await TestApi.StartAsync();
        api.DesktopReports.GetReports().Returns([]);

        using var response = await api.Client.GetAsync(Route, TestContext.Current.CancellationToken);

        var actual = await response.ReadJsonAsync();
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("[]", actual.GetRawText());
    }

    [Fact]
    public async Task ListDesktopReports_ProcessesThatCannotBeListed_IsAnswered409WithItsCode()
    {
        await using var api = await TestApi.StartAsync();
        var failure = new BravoException(ErrorCode.DesktopReportsListFailed, "Windows did not list the processes.");
        api.DesktopReports.GetReports().Throws(failure);

        using var response = await api.Client.GetAsync(Route, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal(nameof(ErrorCode.DesktopReportsListFailed), await response.ReadProblemCodeAsync());
    }

    // Nothing is kept between two requests: a report that Power BI Desktop opened after the first one is in the
    // answer of the second.
    [Fact]
    public async Task ListDesktopReports_AskedTwice_ReadsTheReportsAgain()
    {
        await using var api = await TestApi.StartAsync();
        api.DesktopReports.GetReports().Returns([]);

        using var first = await api.Client.GetAsync(Route, TestContext.Current.CancellationToken);
        using var second = await api.Client.GetAsync(Route, TestContext.Current.CancellationToken);

        _ = api.DesktopReports.Received(2).GetReports();
    }

    [Fact]
    public async Task OpenDesktopReport_FileThatPowerBIDesktopLoads_OpensItAndAnswersItsReport()
    {
        await using var api = await TestApi.StartAsync();
        var path = Path.Join(Path.GetTempPath(), "Sales.pbix");
        var loaded = new DesktopReport
        {
            ProcessId = 9188,
            Name = "Sales",
            ServerName = "localhost:51000",
            DatabaseName = "8f3c1d2e",
            ConnectionMode = DesktopReportConnectionMode.Supported,
        };
        api.DesktopReports.GetReports().Returns([], [loaded]);

        using var response = await OpenWhileTheClockMovesAsync(api, new JsonObject { ["path"] = path });

        var expected = """
            {
              "report": {
                "id": 9188,
                "reportName": "Sales",
                "serverName": "localhost:51000",
                "databaseName": "8f3c1d2e",
                "connectionMode": "Supported"
              }
            }
            """;
        var actual = await response.ReadJsonAsync();
        using var expectedDocument = JsonDocument.Parse(expected);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(JsonElement.DeepEquals(expectedDocument.RootElement, actual), actual.GetRawText());
        api.DesktopFileLauncher.Received(1).Open(path);
    }

    // The user closed Power BI Desktop while it loaded the file: no error, and no report
    [Fact]
    public async Task OpenDesktopReport_PowerBIDesktopThatClosesBeforeTheReport_AnswersWithoutAReport()
    {
        await using var api = await TestApi.StartAsync();
        var path = Path.Join(Path.GetTempPath(), "Sales.pbix");
        var starting = new DesktopReport { ProcessId = 9188, ConnectionMode = DesktopReportConnectionMode.UnsupportedProcessNotReady };
        api.DesktopReports.GetReports().Returns([], [starting], []);

        using var response = await OpenWhileTheClockMovesAsync(api, new JsonObject { ["path"] = path });

        var actual = await response.ReadJsonAsync();
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("{}", actual.GetRawText());
    }

    [Fact]
    public async Task OpenDesktopReport_FileThatWindowsDoesNotOpen_IsAnswered409WithItsCode()
    {
        await using var api = await TestApi.StartAsync();
        var path = Path.Join(Path.GetTempPath(), "Sales.pbix");
        var failure = new BravoException(ErrorCode.DesktopReportOpenFailed, "The file does not exist.");
        api.DesktopReports.GetReports().Returns([]);
        api.DesktopFileLauncher.When(launcher => launcher.Open(path)).Do(_ => throw failure);

        using var response = await PostOpenAsync(api, new JsonObject { ["path"] = path });

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal(nameof(ErrorCode.DesktopReportOpenFailed), await response.ReadProblemCodeAsync());
    }

    [Theory]
    [MemberData(nameof(PathsThatAreNotTheFullPathOfAPowerBIDesktopFile))]
    public async Task OpenDesktopReport_PathThatIsNotTheFullPathOfAPowerBIDesktopFile_IsAnswered400AndOpensNothing(
        string path)
    {
        await using var api = await TestApi.StartAsync();

        using var response = await PostOpenAsync(api, new JsonObject { ["path"] = path });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        api.DesktopFileLauncher.DidNotReceiveWithAnyArgs().Open(default!);
    }

    public static TheoryData<string> PathsThatAreNotTheFullPathOfAPowerBIDesktopFile => new()
    {
        "Sales.pbix",
        Path.Join(Path.GetTempPath(), "Sales.xlsx"),
        Path.Join(Path.GetTempPath(), "Sales.pbix.exe"),
        string.Empty,
    };

    private static Task<HttpResponseMessage> PostOpenAsync(TestApi api, JsonObject body)
    {
        return api.Client.PostAsJsonAsync(OpenRoute, body, TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Sends the request and moves the clock of the host one second at a time until it is answered, so that the
    /// host reads the list of the reports again.
    /// </summary>
    private static async Task<HttpResponseMessage> OpenWhileTheClockMovesAsync(TestApi api, JsonObject body)
    {
        // The test server runs the request on another thread, and its wait may not have started yet when the clock
        // moves: the clock moves again until the answer comes.
        var sending = PostOpenAsync(api, body);
        while (!sending.IsCompleted)
        {
            api.Time.Advance(TimeSpan.FromSeconds(1));
            await Task.WhenAny(sending, Task.Delay(TimeSpan.FromMilliseconds(10), TestContext.Current.CancellationToken));
        }

        return await sending;
    }
}
