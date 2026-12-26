using System;
using System.IO;
using System.IO.Packaging;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Bravo.Core.PowerBI.Desktop;
using Bravo.Host.Features.AnalyzeModel;
using Bravo.Tests.Shared;
using Dax.Vpax.Tools;
using Xunit;

namespace Bravo.Host.Tests.Features.AnalyzeModel;

public sealed class AnalyzeModelApiTests(BravoHostFixture fixture)
{
    private const string InvalidVpaxFileType = "https://docs.sqlbi.com/bravo/problems/analyze-model/invalid-vpax-file";
    private const string ReportId = "1000-50000";

    private static readonly DesktopInstance s_sales = new(100, 1000, 50000, "Sales");

    private readonly BravoHostFixture _fixture = fixture;

    [Fact]
    public async Task AnalyzeDesktopReport_ReturnsModelOfReport()
    {
        await using var fixture = await StartHostWithReportAsync(new FakeDesktopEngineClient());

        using var response = await AnalyzeReportAsync(fixture);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        await AssertSampleModelAsync(response);
    }

    [Fact]
    public async Task AnalyzeDesktopReport_ReturnsProblemWithItsCause()
    {
        var engineClient = new FakeDesktopEngineClient
        {
            DaxModel = DesktopReportErrors.ReadFailed(new InvalidOperationException("The cause of the failure.")),
        };
        await using var fixture = await StartHostWithReportAsync(engineClient);

        using var response = await AnalyzeReportAsync(fixture);

        var problem = await response.ReadProblemAsync(HttpStatusCode.BadRequest);
        Assert.Equal("https://docs.sqlbi.com/bravo/problems/power-bi/desktop/read-failed", problem.Type);
        Assert.Equal("The cause of the failure.", problem.Detail);
        Assert.Contains("exception", problem.Extensions);
    }

    [Fact]
    public async Task AnalyzeDesktopReport_ReturnsProblemWithoutCause()
    {
        var engineClient = new FakeDesktopEngineClient
        {
            DaxModel = DesktopReportErrors.LiveConnection,
        };
        await using var fixture = await StartHostWithReportAsync(engineClient);

        using var response = await AnalyzeReportAsync(fixture);

        var problem = await response.ReadProblemAsync(HttpStatusCode.BadRequest);
        Assert.Equal("https://docs.sqlbi.com/bravo/problems/power-bi/desktop/live-connection", problem.Type);
        Assert.Null(problem.Detail);
        Assert.DoesNotContain("exception", problem.Extensions);
    }

    [Fact]
    public async Task AnalyzeDesktopReport_ReturnsProblemForClosedReport()
    {
        var engineClient = new FakeDesktopEngineClient();
        await using var fixture = await StartHostWithReportAsync(engineClient);

        using var response = await AnalyzeReportAsync(fixture, reportId: "1000-50001");

        var problem = await response.ReadProblemAsync(HttpStatusCode.BadRequest);
        Assert.Equal("https://docs.sqlbi.com/bravo/problems/power-bi/desktop/report-closed", problem.Type);
        Assert.False(engineClient.ExtractionStarted.IsCompleted);
    }

    [Fact]
    public async Task AnalyzeDesktopReport_StopsWhenRequestIsAborted()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var engineClient = new FakeDesktopEngineClient
        {
            FrozenInstances = [s_sales],
        };
        await using var fixture = await StartHostWithReportAsync(engineClient);
        using var requestCancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var response = AnalyzeReportAsync(fixture, cancellationToken: requestCancellation.Token);
        await engineClient.ExtractionStarted.WaitAsync(TimeSpan.FromSeconds(10), cancellationToken);

        await requestCancellation.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => response);
        await engineClient.ExtractionCanceled.WaitAsync(TimeSpan.FromSeconds(10), cancellationToken);
    }

    [Fact]
    public async Task AnalyzeDesktopReport_RefusesRequestWithoutApiKey()
    {
        var cancellationToken = TestContext.Current.CancellationToken;

        using var response = await _fixture.AnonymousClient.PostAsync(GetAnalyzePath(ReportId), null, cancellationToken);

        await response.ReadProblemAsync(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task AnalyzeVpax_ReturnsModelInFile()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var content = CreateContent(SampleVpaxFile.Create());

        using var response = await _fixture.Client.PostAsync("/api/vpax/analyze", content, cancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        // The web UI reads a response as JSON only when its content type starts with "application/json;".
        Assert.Equal("application/json; charset=utf-8", response.Content.Headers.ContentType?.ToString());
        await AssertSampleModelAsync(response);
    }

    [Fact]
    public async Task AnalyzeVpax_ReturnsProblemForFileThatIsNotVpax()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var bytes = Encoding.UTF8.GetBytes("This isn't a VPAX file.");
        using var content = CreateContent(bytes);

        using var response = await _fixture.Client.PostAsync("/api/vpax/analyze", content, cancellationToken);

        var problem = await response.ReadProblemAsync(HttpStatusCode.BadRequest);
        Assert.Equal(InvalidVpaxFileType, problem.Type);
        Assert.Equal("The file isn't a valid VPAX file.", problem.Title);
        Assert.Equal(GetLibraryMessage(bytes), problem.Detail);
        var exception = Assert.IsType<JsonElement>(problem.Extensions["exception"]);
        Assert.Equal(typeof(FileFormatException).ToString(), exception.GetProperty("type").GetString());
        Assert.Contains(nameof(VpaxTools.ImportVpax), exception.GetProperty("stackTrace").GetString());
    }

    [Fact]
    public async Task AnalyzeVpax_ReturnsProblemForFileTooShortToBeVpax()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        // The stream of an uploaded file fails in its own way when the ZIP reader looks for the end of a file this
        // short, so only a request can test it.
        using var content = CreateContent(Encoding.UTF8.GetBytes("Too short"));

        using var response = await _fixture.Client.PostAsync("/api/vpax/analyze", content, cancellationToken);

        var problem = await response.ReadProblemAsync(HttpStatusCode.BadRequest);
        Assert.Equal(InvalidVpaxFileType, problem.Type);
    }

    [Fact]
    public async Task AnalyzeVpax_ReturnsProblemForPackageWithoutModel()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var content = CreateContent(CreatePackageWithoutModel());

        using var response = await _fixture.Client.PostAsync("/api/vpax/analyze", content, cancellationToken);

        var problem = await response.ReadProblemAsync(HttpStatusCode.BadRequest);
        Assert.Equal(InvalidVpaxFileType, problem.Type);
        // No library exception is behind this problem, so the detail is Bravo's own message.
        Assert.Equal("The file doesn't contain a VertiPaq Analyzer model.", problem.Detail);
    }

    [Fact]
    public async Task AnalyzeVpax_ReturnsProblemForFormWithoutFile()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var content = new MultipartFormDataContent
        {
            { new StringContent("Model.vpax"), "name" },
        };

        using var response = await _fixture.Client.PostAsync("/api/vpax/analyze", content, cancellationToken);

        await response.ReadProblemAsync(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task AnalyzeVpax_ReturnsProblemForRequestThatIsNotForm()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var content = new StringContent("This isn't a form.");

        using var response = await _fixture.Client.PostAsync("/api/vpax/analyze", content, cancellationToken);

        await response.ReadProblemAsync(HttpStatusCode.UnsupportedMediaType);
    }

    [Fact]
    public async Task AnalyzeVpax_LetsFileOfMaxSizeThrough()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        // The file is larger than Kestrel's default limit for a request (30,000,000 bytes), and the form adds to it.
        using var content = CreateContent(new byte[AnalyzeModelEndpoints.MaxVpaxFileSize]);

        using var response = await _fixture.Client.PostAsync("/api/vpax/analyze", content, cancellationToken);

        var problem = await response.ReadProblemAsync(HttpStatusCode.BadRequest);
        Assert.Equal(InvalidVpaxFileType, problem.Type);
    }

    [Fact]
    public async Task AnalyzeVpax_ReturnsProblemForRequestOverSizeLimit()
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/vpax/analyze")
        {
            Content = CreateContent(new byte[AnalyzeModelEndpoints.MaxRequestSize + 1]),
        };
        // The host refuses the request as soon as it reads its length, so the client never sends the body.
        request.Headers.ExpectContinue = true;

        using var response = await _fixture.Client.SendAsync(request, TestContext.Current.CancellationToken);

        var problem = await response.ReadProblemAsync(HttpStatusCode.RequestEntityTooLarge);
        Assert.DoesNotContain("exception", problem.Extensions);
    }

    [Fact]
    public async Task AnalyzeVpax_RefusesRequestWithoutApiKey()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var content = CreateContent(SampleVpaxFile.Create());

        using var response = await _fixture.AnonymousClient.PostAsync("/api/vpax/analyze", content, cancellationToken);

        await response.ReadProblemAsync(HttpStatusCode.Unauthorized);
        Assert.Equal("Bearer", response.Headers.WwwAuthenticate.ToString());
    }

    private static Task<HttpResponseMessage> AnalyzeReportAsync(
        BravoHostFixture fixture,
        string reportId = ReportId,
        CancellationToken? cancellationToken = null)
    {
        return fixture.Client.PostAsync(
            GetAnalyzePath(reportId),
            content: null,
            cancellationToken ?? TestContext.Current.CancellationToken);
    }

    private static string GetAnalyzePath(string reportId)
    {
        return $"/api/power-bi/desktop/reports/{reportId}/analyze";
    }

    /// <summary>
    /// Starts a host that finds one open report, whose id is <see cref="ReportId"/>.
    /// </summary>
    private static Task<BravoHostFixture> StartHostWithReportAsync(FakeDesktopEngineClient engineClient)
    {
        var instanceDiscovery = new FakeDesktopInstanceDiscovery(s_sales);

        return BravoHostFixture.StartAsync(instanceDiscovery: instanceDiscovery, engineClient: engineClient);
    }

    private static async Task AssertSampleModelAsync(HttpResponseMessage response)
    {
        var content = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        var model = JsonNode.Parse(content);
        var expected = JsonNode.Parse("""
            {
              "totalSize": 4000,
              "columnCount": 2,
              "unreferencedColumnCount": 1,
              "tables": [
                {
                  "name": "Sales",
                  "rowCount": 1000,
                  "columns": [
                    {
                      "name": "Amount",
                      "dataType": "decimal",
                      "cardinality": 500,
                      "totalSize": 3000,
                      "weight": 0.75,
                      "isReferenced": true
                    },
                    {
                      "name": "Order Date",
                      "dataType": "dateTime",
                      "cardinality": 365,
                      "totalSize": 1000,
                      "weight": 0.25,
                      "isReferenced": false
                    }
                  ]
                }
              ]
            }
            """);
        Assert.True(JsonNode.DeepEquals(expected, model), content);
    }

    private static MultipartFormDataContent CreateContent(byte[] file)
    {
        return new MultipartFormDataContent
        {
            { new ByteArrayContent(file), "file", "Model.vpax" },
        };
    }

    private static byte[] CreatePackageWithoutModel()
    {
        using var stream = new MemoryStream();
        using (var package = Package.Open(stream, FileMode.Create))
        {
            package.CreatePart(new Uri("/Readme.txt", UriKind.Relative), "text/plain");
        }

        return stream.ToArray();
    }

    private static string GetLibraryMessage(byte[] file)
    {
        using var stream = new MemoryStream(file);
        var exception = Assert.Throws<FileFormatException>(() => VpaxTools.ImportVpax(stream, importDatabase: false));

        return exception.Message;
    }
}
