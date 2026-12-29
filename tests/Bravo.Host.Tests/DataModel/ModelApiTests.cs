using System;
using System.IO;
using System.IO.Packaging;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;
using Bravo.Core.PowerBI.Desktop;
using Bravo.Host.DataModel;
using Bravo.Tests.Shared;
using Dax.Vpax.Tools;
using Xunit;

namespace Bravo.Host.Tests.DataModel;

public sealed class ModelApiTests(BravoHostFixture fixture)
{
    private const string InvalidVpaxFileType = "https://docs.sqlbi.com/bravo/problems/vpax/invalid-file";
    private const string ReportId = "1000-50000";

    private static readonly DesktopInstance s_sales = new(100, 1000, 50000, "Sales");

    private readonly BravoHostFixture _fixture = fixture;

    [Fact]
    public async Task AnalyzeDesktopReport_ReturnsModelOfReport()
    {
        await using var fixture = await StartHostWithReportAsync(new FakeDesktopEngineClient());

        using var response = await AnalyzeReportAsync(fixture);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        await AssertSampleModelAsync(response, isReport: true);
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
    public async Task AnalyzeVpax_ReportsThatFileIsObfuscated()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var content = CreateContent(SampleVpaxFile.CreateObfuscated().File);

        using var response = await _fixture.Client.PostAsync("/api/vpax/analyze", content, cancellationToken);

        var model = await response.ReadJsonAsync();
        Assert.True((bool)model["isObfuscated"]!);
        Assert.NotEqual("Sales", (string)model["tables"]![0]!["name"]!);
    }

    [Fact]
    public async Task AnalyzeVpax_ReturnsRealNamesWithDictionary()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var (file, dictionary) = SampleVpaxFile.CreateObfuscated();
        using var content = CreateContent(file, dictionary);

        using var response = await _fixture.Client.PostAsync("/api/vpax/analyze", content, cancellationToken);

        await AssertSampleModelAsync(response);
    }

    [Fact]
    public async Task AnalyzeVpax_ReturnsProblemForWrongDictionary()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var file = SampleVpaxFile.CreateObfuscated().File;
        var otherDictionary = SampleVpaxFile.CreateObfuscated().Dictionary;
        using var content = CreateContent(file, otherDictionary);

        using var response = await _fixture.Client.PostAsync("/api/vpax/analyze", content, cancellationToken);

        var problem = await response.ReadProblemAsync(HttpStatusCode.BadRequest);
        Assert.Equal("https://docs.sqlbi.com/bravo/problems/vpax/deobfuscation-failed", problem.Type);
        Assert.Equal("The model has not been obfuscated with the specified dictionary.", problem.Detail);
    }

    [Fact]
    public async Task AnalyzeVpax_WritesNoTemporaryFile()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var (file, dictionary) = SampleVpaxFile.CreateObfuscated();
        // ASP.NET Core writes files over 64 KB to disk by default.
        using var content = CreateContent(file, AddSpaces(dictionary, size: 200_000));
        var createdFiles = Channel.CreateUnbounded<string?>();
        using var watcher = new FileSystemWatcher(Path.GetTempPath(), "ASPNETCORE_*");
        watcher.Created += (_, e) => createdFiles.Writer.TryWrite(e.Name);
        watcher.EnableRaisingEvents = true;

        using var response = await _fixture.Client.PostAsync("/api/vpax/analyze", content, cancellationToken);

        await AssertSampleModelAsync(response);
        // The watcher reports files in order, so any file that the host wrote would come before this one.
        var lastFile = $"ASPNETCORE_{Guid.NewGuid()}.tmp";
        var lastPath = Path.Combine(Path.GetTempPath(), lastFile);
        File.WriteAllText(lastPath, "");
        var firstFile = await createdFiles.Reader.ReadAsync(cancellationToken);
        File.Delete(lastPath);
        Assert.Equal(lastFile, firstFile);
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
    public async Task AnalyzeVpax_LetsFilesOfMaxSizeThrough()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        // The files are larger than Kestrel's default limit for a request (30,000,000 bytes), and the form adds to them.
        var (file, dictionary) = SampleVpaxFile.CreateObfuscated();
        var emptyPartSize = AddPart(file, size: 0).Length;
        var largestFile = AddPart(file, ModelEndpoints.MaxFileSize - emptyPartSize);
        Assert.Equal(ModelEndpoints.MaxFileSize, largestFile.Length);
        var largestDictionary = AddSpaces(dictionary, ModelEndpoints.MaxFileSize);
        using var content = CreateContent(largestFile, largestDictionary);

        using var response = await _fixture.Client.PostAsync("/api/vpax/analyze", content, cancellationToken);

        await AssertSampleModelAsync(response);
    }

    [Fact]
    public async Task AnalyzeVpax_ReturnsProblemForRequestOverSizeLimit()
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/vpax/analyze")
        {
            Content = CreateContent(new byte[ModelEndpoints.MaxRequestSize + 1]),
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

    /// <summary>
    /// Adds a part that Bravo ignores to a package, without compressing it.
    /// </summary>
    private static byte[] AddPart(byte[] file, int size)
    {
        using var stream = new MemoryStream();
        stream.Write(file);
        using (var package = Package.Open(stream, FileMode.Open))
        {
            var part = package.CreatePart(
                new Uri("/Ignored.bin", UriKind.Relative),
                "application/octet-stream",
                CompressionOption.NotCompressed);
            using var partStream = part.GetStream();
            partStream.Write(new byte[size]);
        }

        return stream.ToArray();
    }

    /// <summary>
    /// Pads a dictionary to the given size with spaces, which JSON ignores.
    /// </summary>
    private static byte[] AddSpaces(byte[] dictionary, int size)
    {
        var content = new byte[size];
        Array.Fill(content, (byte)' ');
        dictionary.CopyTo(content, 0);

        return content;
    }

    private static async Task AssertSampleModelAsync(HttpResponseMessage response, bool isReport = false)
    {
        var content = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        var model = JsonNode.Parse(content);
        // A VPAX file doesn't say which measures Manage Dates created.
        var expected = JsonNode.Parse($$"""
            {
              "totalSize": 4000,
              "columnCount": 2,
              "unreferencedColumnCount": 1,
              "culture": "en-US",
              "hasAutoDateTables": false,
              "isReadOnly": false,
              "isForReportServer": false,
              "isObfuscated": false,
              "tables": [
                {
                  "name": "Sales",
                  "rowCount": 1000,
                  "totalSize": 4000,
                  "isHidden": false,
                  "isDateTable": false,
                  "isCreatedByManageDates": false,
                  "isQueryable": true,
                  "columns": [
                    {
                      "name": "Amount",
                      "dataType": "decimal",
                      "cardinality": 500,
                      "totalSize": 3000,
                      "weight": 0.75,
                      "isHidden": false,
                      "isReferenced": true
                    },
                    {
                      "name": "Order Date",
                      "dataType": "dateTime",
                      "cardinality": 365,
                      "totalSize": 1000,
                      "weight": 0.25,
                      "isHidden": false,
                      "isReferenced": false
                    }
                  ]
                }
              ],
              "measures": [
                {
                  "name": "Total Amount",
                  "tableName": "Sales",
                  "expression": "SUM(Sales[Amount])",
                  "displayFolder": "Totals",
                  "isHidden": false,
                  "isCreatedByManageDates": false
                },
                {
                  "name": "Average Amount",
                  "tableName": "Sales",
                  "expression": "AVERAGE ( Sales[Amount] )",
                  "displayFolder": "",
                  "isHidden": true,
                  "isCreatedByManageDates": false
                },
                {
                  "name": "YTD Amount",
                  "tableName": "Sales",
                  "expression": "TOTALYTD([Total Amount],Sales[Order Date])",
                  "displayFolder": "",
                  "isHidden": false,
                  "isCreatedByManageDates": {{(isReport ? "true" : "false")}}
                }
              ],
              "source": {
                "compatibilityLevel": 1600,
                "serverName": "localhost:50000",
                "databaseName": "Contoso"
              }
            }
            """);
        Assert.True(JsonNode.DeepEquals(expected, model), content);
    }

    private static MultipartFormDataContent CreateContent(byte[] file, byte[]? dictionary = null)
    {
        var content = new MultipartFormDataContent
        {
            { new ByteArrayContent(file), "file", "Model.vpax" },
        };
        if (dictionary is not null)
        {
            content.Add(new ByteArrayContent(dictionary), "dictionary", "Model.dict");
        }

        return content;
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
