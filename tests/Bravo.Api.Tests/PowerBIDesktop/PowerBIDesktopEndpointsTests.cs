using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Bravo.Core.Errors;
using Bravo.Core.PowerBIDesktop;
using NSubstitute;
using Xunit;

namespace Bravo.Api.Tests.PowerBIDesktop;

public sealed class PowerBIDesktopEndpointsTests
{
    private const string Route = "/power-bi/desktop/reports";
    private const string OpenRoute = "/power-bi/desktop/reports/open";

    // A fully qualified path on Windows and on Linux. On Linux, the backslash in C:\Reports\Sales.pbix isn't a
    // separator.
    private static readonly string s_filePath = Path.Join(Path.GetTempPath(), "Sales.pbix");

    private static readonly PowerBIDesktopReport s_loaded = new()
    {
        ProcessId = 9188,
        Name = "Sales",
        ServerName = "localhost:51000",
        DatabaseName = "8f3c1d2e",
        ConnectionMode = DesktopReportConnectionMode.Supported,
    };

    // A member without a value is omitted, never written as null, and the connection mode is written as its name.
    [Fact]
    public async Task ListDesktopReports_ReportsInEveryConnectionMode_ReturnsEachWithTheMembersItHas()
    {
        await using var api = await TestApi.StartAsync();
        PowerBIDesktopReport[] reports =
        [
            s_loaded,
            new() { ProcessId = 4242, ConnectionMode = DesktopReportConnectionMode.UnsupportedProcessNotReady },
            new() { ProcessId = 5000, Name = "Starting", ConnectionMode = DesktopReportConnectionMode.UnsupportedAnalysisServicesProcessNotFound },
            new() { ProcessId = 6000, Name = "Listening", ConnectionMode = DesktopReportConnectionMode.UnsupportedAnalysisServicesConnectionNotFound },
            new() { ProcessId = 7000, Name = "Other", ConnectionMode = DesktopReportConnectionMode.UnsupportedAnalysisServicesCompatibilityMode },
            new() { ProcessId = 7001, Name = "Live", ConnectionMode = DesktopReportConnectionMode.UnsupportedDatabaseCollectionEmpty },
            new() { ProcessId = 7002, Name = "Two", ConnectionMode = DesktopReportConnectionMode.UnsupportedDatabaseCollectionUnexpectedCount },
            new() { ProcessId = 7003, Name = "Failed", ConnectionMode = DesktopReportConnectionMode.UnsupportedConnectionException },
        ];
        api.PowerBIDesktopReportSource.GetReports().Returns(reports);

        using var response = await api.Client.GetAsync(Route, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        JsonAssert.Equal(
            """
            [
              {
                "id": 9188,
                "reportName": "Sales",
                "serverName": "localhost:51000",
                "databaseName": "8f3c1d2e",
                "connectionMode": "Supported"
              },
              { "id": 4242, "connectionMode": "UnsupportedProcessNotReady" },
              { "id": 5000, "reportName": "Starting", "connectionMode": "UnsupportedAnalysisServicesProcessNotFound" },
              { "id": 6000, "reportName": "Listening", "connectionMode": "UnsupportedAnalysisServicesConnectionNotFound" },
              { "id": 7000, "reportName": "Other", "connectionMode": "UnsupportedAnalysisServicesCompatibilityMode" },
              { "id": 7001, "reportName": "Live", "connectionMode": "UnsupportedDatabaseCollectionEmpty" },
              { "id": 7002, "reportName": "Two", "connectionMode": "UnsupportedDatabaseCollectionUnexpectedCount" },
              { "id": 7003, "reportName": "Failed", "connectionMode": "UnsupportedConnectionException" }
            ]
            """,
            await response.ReadJsonAsync());
    }

    [Fact]
    public async Task ListDesktopReports_PowerBIDesktopNotRunning_ReturnsAnEmptyArray()
    {
        await using var api = await TestApi.StartAsync();
        api.PowerBIDesktopReportSource.GetReports().Returns([]);

        using var response = await api.Client.GetAsync(Route, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        JsonAssert.Equal("[]", await response.ReadJsonAsync());
    }

    // The web UI reads the list every 10 seconds, so the failure must not send a telemetry item every time.
    [Fact]
    public async Task ListDesktopReports_ReportsCannotBeListed_Returns409WithItsCodeAndSendsNoTelemetry()
    {
        await using var api = await TestApi.StartAsync();
        var failure = new BravoException(ErrorCode.DesktopReportsListFailed, "Windows couldn't list the processes.");
        api.PowerBIDesktopReportSource.GetReports().Returns(_ => throw failure);

        using var response = await api.Client.GetAsync(Route, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal(nameof(ErrorCode.DesktopReportsListFailed), await response.ReadProblemCodeAsync());
        api.Telemetry.DidNotReceiveWithAnyArgs().TrackException(default!);
    }

    // Nothing is kept between requests, so the second response includes a report that was opened after the first.
    [Fact]
    public async Task ListDesktopReports_RequestedTwice_ReadsTheReportsAgain()
    {
        await using var api = await TestApi.StartAsync();
        api.PowerBIDesktopReportSource.GetReports().Returns([]);

        using var first = await api.Client.GetAsync(Route, TestContext.Current.CancellationToken);
        using var second = await api.Client.GetAsync(Route, TestContext.Current.CancellationToken);

        _ = api.PowerBIDesktopReportSource.Received(2).GetReports();
    }

    [Fact]
    public async Task OpenDesktopReport_FileThatPowerBIDesktopLoads_ReturnsItsReport()
    {
        await using var api = await TestApi.StartAsync();
        api.PowerBIDesktopLauncher.OpenFileAsync(s_filePath, Arg.Any<CancellationToken>()).Returns(s_loaded);

        using var response = await PostAsync(api, s_filePath);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        JsonAssert.Equal(
            """
            {
              "report": {
                "id": 9188,
                "reportName": "Sales",
                "serverName": "localhost:51000",
                "databaseName": "8f3c1d2e",
                "connectionMode": "Supported"
              }
            }
            """,
            await response.ReadJsonAsync());
    }

    [Fact]
    public async Task OpenDesktopReport_PowerBIDesktopClosesBeforeTheReport_ReturnsNoReport()
    {
        await using var api = await TestApi.StartAsync();
        api.PowerBIDesktopLauncher.OpenFileAsync(s_filePath, Arg.Any<CancellationToken>()).Returns((PowerBIDesktopReport?)null);

        using var response = await PostAsync(api, s_filePath);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        JsonAssert.Equal("{}", await response.ReadJsonAsync());
    }

    [Fact]
    public async Task OpenDesktopReport_FileThatCannotBeOpened_Returns409WithItsCode()
    {
        await using var api = await TestApi.StartAsync();
        var failure = new BravoException(ErrorCode.DesktopReportOpenFailed, "The file doesn't exist.");
        api.PowerBIDesktopLauncher.OpenFileAsync(s_filePath, Arg.Any<CancellationToken>()).Returns<PowerBIDesktopReport?>(_ => throw failure);

        using var response = await PostAsync(api, s_filePath);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal(nameof(ErrorCode.DesktopReportOpenFailed), await response.ReadProblemCodeAsync());
    }

    [Theory]
    [MemberData(nameof(PathsThatAreNotFullyQualifiedPbixPaths))]
    public async Task OpenDesktopReport_PathThatIsNotAFullyQualifiedPbixPath_Returns400AndOpensNothing(string path)
    {
        await using var api = await TestApi.StartAsync();

        using var response = await PostAsync(api, path);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        await api.PowerBIDesktopLauncher.DidNotReceiveWithAnyArgs().OpenFileAsync(default!, TestContext.Current.CancellationToken);
    }

    public static TheoryData<string> PathsThatAreNotFullyQualifiedPbixPaths =>
    [
        "Sales.pbix",
        Path.Join(Path.GetTempPath(), "Sales.xlsx"),
        Path.Join(Path.GetTempPath(), "Sales.pbix.exe"),
        string.Empty,
    ];

    private static Task<HttpResponseMessage> PostAsync(TestApi api, string path)
    {
        return api.Client.PostAsJsonAsync(OpenRoute, new JsonObject { ["path"] = path }, TestContext.Current.CancellationToken);
    }
}
