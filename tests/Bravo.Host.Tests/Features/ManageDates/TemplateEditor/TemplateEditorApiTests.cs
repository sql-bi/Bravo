using System;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Bravo.Core.PowerBI.Desktop;
using Bravo.Tests.Shared;
using Microsoft.AspNetCore.Mvc;
using Xunit;

namespace Bravo.Host.Tests.Features.ManageDates.TemplateEditor;

/// <summary>
/// Calls the host as version 1.0.1 of the Visual Studio Code extension does. Users already have that version, so the
/// routes, the names and the status codes here must never change.
/// </summary>
public sealed class TemplateEditorApiTests : IAsyncLifetime
{
    // What Bravo 1.0.14 sent to the extension.
    private const string ReportOfBravo1 = """
        {
          "id": 100,
          "reportName": "Sales",
          "serverName": "localhost:50000",
          "databaseName": "7b1c3f0a-3a54-4d1e-9a55-0f4a8f5c2d11",
          "compatibilityMode": 2,
          "connectionMode": 1
        }
        """;

    private readonly FakeDesktopEngineClient _engineClient = new();
    private readonly FakeFilePicker _filePicker = new();
    private readonly TemporaryFolder _folder = new();
    private readonly FakeDesktopInstanceDiscovery _instanceDiscovery =
        new(new DesktopInstance(100, 1000, 50000, "Sales"), new DesktopInstance(101, 1001, 50001, "Budget"));
    private readonly FakeDesktopLauncher _launcher = new(new DesktopLaunch(ProcessId: 100));
    private BravoHostFixture _fixture = null!;
    private JsonObject _connection = null!;

    private string PackagePath => Path.Combine(_folder.Path, "Calendar", "dist", "Calendar.package.json");

    public async ValueTask InitializeAsync()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "The library can only load templates from Windows paths.");

        _fixture = await BravoHostFixture.StartAsync(
            instanceDiscovery: _instanceDiscovery,
            engineClient: _engineClient,
            filePicker: _filePicker,
            launcher: _launcher);
        _filePicker.Close(_folder.Path);
        using var response = await _fixture.Client.PostAsJsonAsync(
            "/api/date-template-workspaces",
            new { name = "Calendar", baseTemplateId = "Config-01" },
            CancellationToken);
        response.EnsureSuccessStatusCode();
        var path = Path.Combine(_folder.Path, "Calendar", "bravo-config.json");
        _connection = JsonNode.Parse(File.ReadAllText(path))!.AsObject();
    }

    public async ValueTask DisposeAsync()
    {
        if (_fixture is not null)
        {
            await _fixture.DisposeAsync();
        }

        _folder.Dispose();
    }

    private static CancellationToken CancellationToken => TestContext.Current.CancellationToken;

    private string Key => (string)_connection["token"]!;

    [Fact]
    public async Task GetReports_ReturnsOpenReports()
    {
        using var response = await SendAsync(HttpMethod.Get, "GetReports");

        // The extension reads any other content type as text.
        Assert.StartsWith("application/json", response.Content.Headers.ContentType?.ToString());
        var expected = """[{"id":100,"reportName":"Sales"},{"id":101,"reportName":"Budget"}]""";
        Assert.Equal(expected, await response.Content.ReadAsStringAsync(CancellationToken));
    }

    /// <summary>
    /// Without a model, the extension doesn't open the sample rows of a table.
    /// </summary>
    [Fact]
    public async Task GetModel_ReturnsObject()
    {
        using var response = await SendAsync(HttpMethod.Post, "GetModel", ReportOfBravo1);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("{}", await response.Content.ReadAsStringAsync(CancellationToken));
    }

    [Theory]
    [InlineData("""{"id":100,"reportName":"Sales"}""")]
    // Visual Studio Code was open while the user upgraded from Bravo 1.x.
    [InlineData(ReportOfBravo1)]
    public async Task GetPreviewChanges_ReturnsChangesOfPackage(string report)
    {
        using var response = await PreviewAsync(PackagePath, report: report);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var tables = (await response.ReadJsonAsync())["modifiedObjects"]!.AsArray();
        // The package is applied as it is, so it also creates the holidays tables, which are optional on the Manage
        // Dates page.
        Assert.Equal(
            ["Date", "DateAutoTemplate", "Holidays", "HolidaysDefinition", "Sales"],
            tables.Select(table => (string?)table!["name"]));
        var date = tables[0]!;
        Assert.False((bool)date["isHidden"]!);
        Assert.Equal("DateAutoTemplate", (string?)date["expression"]);
        Assert.Equal(100, date["preview"]!.AsArray().Count);
        Assert.Equal("Year 1", (string?)date["preview"]![0]!["Year"]);
        AssertContains("""{"name":"Date","isHidden":false,"dataType":"DateTime"}""", date["columns"]);
        AssertContains(
            """{"name":"Calendar","isHidden":false,"levels":["Year","Month","Date"]}""",
            date["hierarchies"]);
        var measure = tables[4]!["measures"]!.AsArray()
            .Single(measure => (string?)measure!["name"] == "YTD Total Amount")!
            .AsObject();
        Assert.Equal(["name", "isHidden", "expression", "displayFolder"], measure.Select(member => member.Key));
        // The report stays as it is.
        Assert.Empty(_engineClient.TomDatabase.Model.ExtendedProperties);
    }

    /// <summary>
    /// The user can change the number of rows in the settings of Visual Studio Code.
    /// </summary>
    [Fact]
    public async Task GetPreviewChanges_LeavesOutRowsIfUserWantsNone()
    {
        using var response = await PreviewAsync(PackagePath, rowCount: 0);

        var tables = (await response.ReadJsonAsync())["modifiedObjects"]!.AsArray();
        Assert.Equal(5, tables.Count);
        Assert.All(tables, table => Assert.False(table!.AsObject().ContainsKey("preview")));
    }

    [Fact]
    public async Task GetPreviewChanges_ReturnsReasonForTemplateThatCannotBeApplied()
    {
        File.WriteAllText(PackagePath, File.ReadAllText(PackagePath).Replace("\"DateTemplate-01.json\"", "null"));

        using var response = await PreviewAsync(PackagePath);

        var problem = await ReadProblemAsync(response);
        Assert.Equal("Bravo can't apply the date template.", problem.Title);
        Assert.Equal("Undefined Template in class CustomDateTable configuration", problem.Detail);
    }

    [Fact]
    public async Task GetPreviewChanges_ReturnsReasonIfReportOrPackageIsGone()
    {
        using var fileResponse = await PreviewAsync(Path.Combine(_folder.Path, "Gone.package.json"));
        var problem = await ReadProblemAsync(fileResponse);
        Assert.Contains("Gone.package.json", problem.Detail);

        using var reportResponse = await PreviewAsync(PackagePath, report: """{"id":102,"reportName":"Gone"}""");
        problem = await ReadProblemAsync(reportResponse);
        Assert.Equal("The report was closed in Power BI Desktop.", problem.Title);
    }

    [Fact]
    public async Task OpenReport_ReturnsReport()
    {
        using var response = await SendAsync(HttpMethod.Get, GetOpenAction(@"C:\My reports\Sales.pbix"));

        Assert.Equal(@"C:\My reports\Sales.pbix", _launcher.Path);
        Assert.Equal(
            """{"id":100,"reportName":"Sales"}""",
            await response.Content.ReadAsStringAsync(CancellationToken));
    }

    [Fact]
    public async Task OpenReport_ReturnsReasonOfFailure()
    {
        _launcher.Result = DesktopReportErrors.OpenFailed(new Win32Exception(2));

        using var response = await SendAsync(HttpMethod.Get, GetOpenAction(@"C:\Gone.pbix"));

        var problem = await ReadProblemAsync(response);
        Assert.Equal("Windows can't open the file.", problem.Title);
        Assert.Equal(new Win32Exception(2).Message, problem.Detail);
    }

    [Fact]
    public async Task OpenReport_RefusesOtherFiles()
    {
        using var response = await SendAsync(HttpMethod.Get, GetOpenAction(@"C:\Windows\notepad.exe"));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Null(_launcher.Path);
    }

    [Theory]
    [InlineData("GetReports", "GET")]
    [InlineData("GetModel", "POST")]
    [InlineData("GetPreviewChanges", "POST")]
    [InlineData("PBIDesktopOpenPBIX?path=C:/Sales.pbix", "GET")]
    public async Task Routes_RequireKeyOfExtension(string action, string method)
    {
        string?[] otherKeys =
            [null, "", "null", $"Bearer {Key}", Key.ToUpperInvariant(), _fixture.ApiKey, $"Bearer {_fixture.ApiKey}"];

        foreach (var key in otherKeys)
        {
            using var response = await SendAsync(new HttpMethod(method), action, ReportOfBravo1, key);

            // For a 401, the extension explains how to connect it to Bravo again.
            await response.ReadProblemAsync(HttpStatusCode.Unauthorized);
        }

        Assert.Null(_launcher.Path);
    }

    /// <summary>
    /// The key is saved in a file that other programs, and other users of a shared folder, may be able to read.
    /// </summary>
    [Theory]
    [InlineData("{0}")]
    [InlineData("Bearer {0}")]
    public async Task Key_OpensNoOtherRoute(string format)
    {
        string[] paths =
        [
            "/api/application",
            "/api/custom-date-templates",
            "/api/date-templates",
            "/api/power-bi/desktop/reports",
            "/api/settings",
        ];

        foreach (var path in paths)
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, path);
            request.Headers.TryAddWithoutValidation("Authorization", string.Format(format, Key));
            using var response = await _fixture.AnonymousClient.SendAsync(request, CancellationToken);

            Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        }
    }

    private static void AssertContains(string expected, JsonNode? items)
    {
        Assert.Contains(expected, items!.AsArray().Select(item => item!.ToJsonString()));
    }

    private static string GetOpenAction(string path)
    {
        return $"PBIDesktopOpenPBIX?path={WebUtility.UrlEncode(path)}&waitForStarted=true";
    }

    /// <summary>
    /// Checks that the response has a status for which the extension shows the title and the detail, and that it has no
    /// stack trace.
    /// </summary>
    private static async Task<ProblemDetails> ReadProblemAsync(HttpResponseMessage response)
    {
        var problem = await response.ReadProblemAsync(HttpStatusCode.UnprocessableEntity);
        Assert.DoesNotContain("exception", problem.Extensions);

        return problem;
    }

    private Task<HttpResponseMessage> PreviewAsync(
        string packagePath,
        int rowCount = 100,
        string report = """{"id":100,"reportName":"Sales"}""")
    {
        var request = new JsonObject
        {
            ["report"] = JsonNode.Parse(report),
            ["settings"] = new JsonObject
            {
                ["customPackagePath"] = packagePath,
                ["previewRows"] = rowCount,
            },
        };

        return SendAsync(HttpMethod.Post, "GetPreviewChanges", request.ToJsonString());
    }

    private Task<HttpResponseMessage> SendAsync(HttpMethod method, string action, string? content = null)
    {
        return SendAsync(method, action, content, Key);
    }

    /// <summary>
    /// Sends a request with the same headers as the extension, which sends the key without a scheme.
    /// </summary>
    private async Task<HttpResponseMessage> SendAsync(
        HttpMethod method,
        string action,
        string? content,
        string? key)
    {
        using var request = new HttpRequestMessage(
            method,
            $"{(string?)_connection["address"]}/TemplateDevelopment/{action}");
        request.Content = new StringContent(method == HttpMethod.Post ? content ?? "" : "");
        request.Content.Headers.Remove("Content-Type");
        request.Content.Headers.TryAddWithoutValidation("Content-Type", "application/json");
        request.Headers.TryAddWithoutValidation("Access-Control-Allow-Origin", "*");
        if (key is not null)
        {
            request.Headers.TryAddWithoutValidation("Authorization", key);
        }

        return await _fixture.AnonymousClient.SendAsync(request, CancellationToken);
    }
}
