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
using Bravo.Core.Policies;
using Bravo.Core.PowerBI.Desktop;
using Bravo.Tests.Shared;
using Microsoft.AnalysisServices.Tabular;
using Xunit;

namespace Bravo.Host.Tests.Features.ManageDates;

public sealed class ManageDatesApiTests : IAsyncLifetime
{
    private const string ConfigurationsPath = "/api/power-bi/desktop/reports/1000-50000/date-configurations";

    private readonly FakeDesktopEngineClient _engineClient = new();
    private BravoHostFixture _fixture = null!;

    public ManageDatesApiTests()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "The library can only load templates from Windows paths.");
    }

    public async ValueTask InitializeAsync()
    {
        _fixture = await StartHostAsync();
    }

    public async ValueTask DisposeAsync()
    {
        await _fixture.DisposeAsync();
    }

    [Fact]
    public async Task GetConfigurations_ReturnsTemplates()
    {
        var configurations = await GetConfigurationsAsync(_fixture);

        Assert.Equal(
            ["Config-01", "Config-02", "Config-03", "Config-04", "Config-05", "Config-06", "Config-07"],
            configurations.Select(configuration => (string?)configuration!["templateId"]));
        var weekly = configurations[6]!;
        // This one comes from the regional format of the user.
        weekly["options"]!["defaults"]!["firstDayOfWeek"] = "monday";
        var expected = JsonNode.Parse("""
            {
              "options": {
                "defaults": {
                  "firstFiscalMonth": 1,
                  "firstDayOfWeek": "monday",
                  "typeStartFiscalYear": "lastDayOfFiscalYear",
                  "quarterWeekType": "weekly445",
                  "weeklyType": "last"
                },
                "scanMode": "full",
                "scanColumns": [],
                "targetMeasures": [],
                "holidaysEnabled": false,
                "timeIntelligenceEnabled": true,
                "isoCountry": "US",
                "dateTableName": "Date",
                "dateReferenceTableName": "DateAutoTemplate",
                "holidaysTableName": "Holidays",
                "holidaysDefinitionTableName": "HolidaysDefinition"
              },
              "isCurrent": false,
              "holidaysAvailable": true,
              "timeIntelligenceAvailable": true,
              "isCustom": false,
              "templateId": "Config-07",
              "name": "Config-07"
            }
            """);
        Assert.True(JsonNode.DeepEquals(expected, weekly), weekly.ToJsonString());
    }

    [Fact]
    public async Task GetConfigurations_ReturnsOptionsOfReportFirst()
    {
        SampleDateModel.ApplyTo(_engineClient.TomDatabase.Model);
        SampleDateModel.SetConfiguration(_engineClient.TomDatabase.Model, """
            {
              "templateUri": "file:///C:/Company/Company.package.json",
              "isCustom": true,
              "name": "Company"
            }
            """);

        var configurations = await GetConfigurationsAsync(_fixture);

        Assert.Equal(8, configurations.Count);
        var current = configurations[0]!;
        Assert.True((bool)current["isCurrent"]!);
        Assert.Equal("Company", (string?)current["name"]);
        Assert.True((bool)current["isCustom"]!);
        // The table has this name now, whatever the options say.
        Assert.Equal("Date", (string?)current["options"]!["dateTableName"]);
        // The page never needs the address, which has the name of a Windows user.
        Assert.DoesNotContain("Company.package.json", configurations.ToJsonString());
    }

    [Fact]
    public async Task GetConfigurations_ReturnsReasonForOptionsThatCannotBeRead()
    {
        SampleDateModel.ApplyTo(_engineClient.TomDatabase.Model);
        SampleDateModel.SetConfiguration(_engineClient.TomDatabase.Model, """{"autoScan":"Full"}""");

        using var response = await _fixture.Client.GetAsync(
            ConfigurationsPath,
            TestContext.Current.CancellationToken);

        var problem = await response.ReadProblemAsync(HttpStatusCode.BadRequest);
        Assert.Equal("https://docs.sqlbi.com/bravo/problems/manage-dates/configuration-not-readable", problem.Type);
        Assert.Contains("$.autoScan", problem.Detail);
    }

    [Fact]
    public async Task GetConfigurations_ReturnsNoTemplatesIfPolicyTurnsThemOff()
    {
        var policies = new ApplicationPolicies
        {
            BuiltInTemplatesEnabled = false,
        };
        await using var fixture = await StartHostAsync(new FakePolicyReader(policies));

        Assert.Empty(await GetConfigurationsAsync(fixture));
    }

    [Fact]
    public async Task CheckTableNames_ReturnsStatusesInOrder()
    {
        var request = new JsonObject
        {
            ["names"] = new JsonArray("Date", "Sales", " "),
        };

        using var response = await PostAsync(_fixture.Client, "check-table-names", request);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var content = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.Equal("""["available","taken","invalid"]""", content);
    }

    [Fact]
    public async Task Apply_ChangesReportAndStoresOptions()
    {
        var request = CreateRequest();
        request["options"]!["dateTableName"] = "Calendar";

        using var response = await PostAsync(_fixture.Client, "apply", request);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.True(_engineClient.TomDatabase.Model.Tables.Contains("Calendar"));
        Assert.True(_engineClient.Measures.Contains("YTD Total Amount"));
        var current = (await GetConfigurationsAsync(_fixture))[0]!;
        Assert.True((bool)current["isCurrent"]!);
        Assert.Equal("Config-01", (string?)current["templateId"]);
        Assert.Equal("Calendar", (string?)current["options"]!["dateTableName"]);
        Assert.Equal("prefix", (string?)current["options"]!["autoNaming"]);
    }

    /// <summary>
    /// The user chooses a template in "(Browse...)", applies it, and then changes an option. In the meantime the author
    /// has changed a variable that the page doesn't show. As in Bravo 1.x, the value in the report wins.
    /// </summary>
    [Fact]
    public async Task Apply_WorksWithCustomTemplate()
    {
        using var folder = new TemporaryFolder();
        SavePackage("12");
        var filePicker = new FakeFilePicker();
        filePicker.Close(Path.Combine(folder.Path, "Contoso.package.json"));
        await using var fixture = await StartHostAsync(filePicker: filePicker);
        using var picked = await fixture.Client.PostAsync(
            "/api/custom-date-templates/pick",
            content: null,
            TestContext.Current.CancellationToken);
        var request = CreateRequest();
        request["templateId"] = (string?)(await picked.ReadJsonAsync())["templateId"];

        using var firstResponse = await PostAsync(fixture.Client, "apply", request);
        SavePackage("13");
        request["options"]!["isoCountry"] = "IT";
        using var secondResponse = await PostAsync(fixture.Client, "apply", request);

        Assert.Equal(HttpStatusCode.NoContent, firstResponse.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, secondResponse.StatusCode);
        var property = (JsonExtendedProperty)Assert.Single(_engineClient.TomDatabase.Model.ExtendedProperties);
        var stored = JsonNode.Parse(property.Value)!;
        Assert.True((bool)stored["isCustom"]!);
        Assert.Equal("Contoso", (string?)stored["name"]);
        Assert.EndsWith("/Contoso.package.json", (string?)stored["templateUri"]);
        Assert.Equal("IT", (string?)stored["isoCountry"]);
        Assert.Equal(12, (int?)stored["defaults"]!["monthsInYear"]);
        var configurations = await GetConfigurationsAsync(fixture);
        Assert.True((bool)configurations[0]!["isCurrent"]!);
        Assert.Equal("Contoso", (string?)configurations[0]!["name"]);

        void SavePackage(string months)
        {
            SampleDateTemplate.SavePackage(
                folder.Path,
                "Contoso",
                "Config-03",
                configuration => configuration["DefaultVariables"]!["__MonthsInYear"] = months);
        }
    }

    [Fact]
    public async Task Apply_ReturnsWhatEngineSays()
    {
        var exception = new InvalidOperationException("A circular dependency was detected.");
        _engineClient.UpdateFailure = DesktopReportErrors.UpdateFailed(exception);

        using var response = await PostAsync(_fixture.Client, "apply", CreateRequest());

        var problem = await response.ReadProblemAsync(HttpStatusCode.BadRequest);
        Assert.Equal("https://docs.sqlbi.com/bravo/problems/power-bi/desktop/update-failed", problem.Type);
        Assert.Equal("A circular dependency was detected.", problem.Detail);
        Assert.False(_engineClient.TomDatabase.Model.Tables.Contains("Date"));
    }

    [Fact]
    public async Task Apply_StopsWhenPageCancels()
    {
        _engineClient.IsRefreshing = true;
        using var cancellation = new CancellationTokenSource();
        var response = _fixture.Client.PostAsJsonAsync(
            $"{ConfigurationsPath}/apply",
            CreateRequest(),
            cancellation.Token);
        await _engineClient.UpdateStarted.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

        await cancellation.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => response);
        await _engineClient.UpdateCanceled.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task Preview_ReturnsChanges()
    {
        using var response = await PostAsync(_fixture.Client, "preview", CreateRequest());

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var changes = await response.ReadJsonAsync();
        Assert.Equal(["Date", "DateAutoTemplate", "Sales"], GetNames(changes["modifiedTables"]!));
        Assert.Equal(["Sales"], GetNames(changes["removedTables"]!));
        var date = changes["modifiedTables"]![0]!;
        Assert.False((bool)date["isHidden"]!);
        Assert.Equal("DateAutoTemplate", (string?)date["expression"]);
        Assert.Equal(20, date["sampleRows"]!.AsArray().Count);
        Assert.Equal("Year 1", (string?)date["sampleRows"]![0]!["Year"]);
        Assert.Contains(
            """{"name":"Date","isHidden":false,"dataType":"DateTime"}""",
            date["columns"]!.AsArray().Select(column => column!.ToJsonString()));
        Assert.Contains(
            """{"name":"Calendar","isHidden":false,"levels":["Year","Month","Date"]}""",
            date["hierarchies"]!.AsArray().Select(hierarchy => hierarchy!.ToJsonString()));
        var sales = changes["modifiedTables"]![2]!.AsObject();
        Assert.False(sales.ContainsKey("sampleRows"));
        var measure = sales["measures"]!.AsArray().Single(measure => (string?)measure!["name"] == "YTD Total Amount")!;
        Assert.False((bool)measure["isHidden"]!);
        Assert.Contains("[Total Amount]", (string?)measure["expression"]);
        Assert.Equal(@"Time intelligence\To-date total\Total Amount", (string?)measure["displayFolder"]);
    }

    [Fact]
    public async Task Sample_ReturnsRowsOfDateTable()
    {
        using var response = await PostAsync(_fixture.Client, "sample", CreateRequest());

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var rows = await response.Content.ReadFromJsonAsync<JsonArray>(TestContext.Current.CancellationToken);
        Assert.Equal(20, rows!.Count);
        Assert.Equal("Date 1", (string?)rows[0]!["Date"]);
    }

    [Theory]
    [InlineData("apply")]
    [InlineData("preview")]
    [InlineData("sample")]
    public async Task Post_ReturnsReasonForTemplateThatCannotBeApplied(string action)
    {
        // The measures look for the date table among the visible ones.
        SampleDateModel.ApplyTo(_engineClient.TomDatabase.Model);
        _engineClient.TomDatabase.Model.Tables["Date"].IsHidden = true;

        using var response = await PostAsync(_fixture.Client, action, CreateRequest());

        var problem = await response.ReadProblemAsync(HttpStatusCode.BadRequest);
        Assert.Equal("https://docs.sqlbi.com/bravo/problems/manage-dates/template-failed", problem.Type);
        Assert.Equal("No target tables found for attribute SQLBI_CalendarType=Calendar", problem.Detail);
        Assert.Contains("exception", problem.Extensions);
    }

    [Theory]
    [InlineData("preview")]
    [InlineData("sample")]
    public async Task PreviewAndSample_ReturnWhatEngineSays(string action)
    {
        var exception = new InvalidOperationException("There's not enough memory.");
        _engineClient.PreviewFailure = DesktopReportErrors.PreviewFailed(exception);

        using var response = await PostAsync(_fixture.Client, action, CreateRequest());

        var problem = await response.ReadProblemAsync(HttpStatusCode.BadRequest);
        Assert.Equal("https://docs.sqlbi.com/bravo/problems/power-bi/desktop/preview-failed", problem.Type);
        Assert.Equal("There's not enough memory.", problem.Detail);
    }

    [Theory]
    [InlineData("apply", null)]
    [InlineData("apply", "Company")]
    [InlineData("preview", null)]
    [InlineData("preview", "Company")]
    [InlineData("preview", "../Config-01")]
    [InlineData("sample", null)]
    [InlineData("sample", "Company")]
    public async Task Post_RefusesOtherTemplates(string action, string? templateId)
    {
        var request = CreateRequest();
        request["templateId"] = templateId;

        using var response = await PostAsync(_fixture.Client, action, request);

        var problem = await response.ReadProblemAsync(HttpStatusCode.BadRequest);
        Assert.Equal("https://docs.sqlbi.com/bravo/problems/manage-dates/template-not-found", problem.Type);
        Assert.False(_engineClient.PreviewStarted.IsCompleted);
        Assert.False(_engineClient.UpdateStarted.IsCompleted);
    }

    [Theory]
    [InlineData("apply", "templateUri")]
    [InlineData("apply", "exceptTablesColumns")]
    [InlineData("preview", "templateUri")]
    [InlineData("preview", "exceptTablesColumns")]
    public async Task Post_RefusesOptionsThatUserCannotChoose(string action, string name)
    {
        var request = CreateRequest();
        request["options"]![name] = "Something";

        using var response = await PostAsync(_fixture.Client, action, request);

        await response.ReadProblemAsync(HttpStatusCode.BadRequest);
        Assert.False(_engineClient.PreviewStarted.IsCompleted);
        Assert.False(_engineClient.UpdateStarted.IsCompleted);
    }

    [Theory]
    [InlineData("preview")]
    [InlineData("sample")]
    public async Task PreviewAndSample_StopWhenPageCancels(string action)
    {
        _engineClient.IsCalculating = true;
        using var cancellation = new CancellationTokenSource();
        var response = _fixture.Client.PostAsJsonAsync(
            $"{ConfigurationsPath}/{action}",
            CreateRequest(),
            cancellation.Token);
        await _engineClient.PreviewStarted.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

        await cancellation.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => response);
        await _engineClient.PreviewCanceled.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
    }

    [Theory]
    [InlineData("apply")]
    [InlineData("check-table-names")]
    [InlineData("preview")]
    [InlineData("sample")]
    public async Task Post_RefusesRequestWithoutApiKey(string action)
    {
        using var response = await PostAsync(_fixture.AnonymousClient, action, CreateRequest());

        await response.ReadProblemAsync(HttpStatusCode.Unauthorized);
    }

    /// <summary>
    /// Creates what the page sends for a new report.
    /// </summary>
    private static JsonObject CreateRequest()
    {
        return JsonNode.Parse("""
            {
              "templateId": "Config-01",
              "options": {
                "defaults": {
                  "firstDayOfWeek": "sunday"
                },
                "scanMode": "full",
                "scanColumns": [],
                "targetMeasures": [],
                "holidaysEnabled": false,
                "timeIntelligenceEnabled": true,
                "isoCountry": "US",
                "autoNaming": "prefix",
                "dateTableName": "Date",
                "dateReferenceTableName": "DateAutoTemplate",
                "holidaysTableName": "Holidays",
                "holidaysDefinitionTableName": "HolidaysDefinition"
              }
            }
            """)!.AsObject();
    }

    private static async Task<JsonArray> GetConfigurationsAsync(BravoHostFixture fixture)
    {
        var response = await fixture.Client.GetFromJsonAsync<JsonObject>(
            $"{ConfigurationsPath}?waitForAll=true",
            TestContext.Current.CancellationToken);
        Assert.True((bool)response!["isComplete"]!);

        return response["configurations"]!.AsArray();
    }

    private static string?[] GetNames(JsonNode tables)
    {
        return [.. tables.AsArray().Select(table => (string?)table!["name"])];
    }

    private static Task<HttpResponseMessage> PostAsync(HttpClient client, string action, JsonNode request)
    {
        return client.PostAsJsonAsync(
            $"{ConfigurationsPath}/{action}",
            request,
            TestContext.Current.CancellationToken);
    }

    private Task<BravoHostFixture> StartHostAsync(IPolicyReader? policyReader = null, IFilePicker? filePicker = null)
    {
        return BravoHostFixture.StartAsync(
            policyReader,
            new FakeDesktopInstanceDiscovery(new DesktopInstance(100, 1000, 50000, "Sales")),
            _engineClient,
            filePicker);
    }
}
