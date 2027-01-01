using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using Xunit;

namespace Bravo.Host.Tests.Settings;

public sealed class SettingsApiTests : IAsyncLifetime
{
    private const string ProblemTypes = "https://docs.sqlbi.com/bravo/problems/settings/";

    private const string CustomSettings =
        """
        {
          "telemetryEnabled": false,
          "diagnosticLevel": "verbose",
          "updateCheckEnabled": false,
          "theme": "dark",
          "proxy": {
            "type": "custom",
            "useDefaultCredentials": false,
            "bypassOnLocal": false,
            "address": "http://proxy.contoso.com:8080",
            "bypassList": "192\\.168\\..*"
          },
          "useSystemBrowserForAuthentication": true,
          "customTemplatesEnabled": false,
          "customOptions": { "locale": "it", "editor": { "zoom": 1.1 } }
        }
        """;

    private const string DefaultSettings =
        """
        {
          "telemetryEnabled": true,
          "diagnosticLevel": "none",
          "updateCheckEnabled": true,
          "theme": "auto",
          "proxy": { "type": "system", "useDefaultCredentials": true, "bypassOnLocal": true },
          "useSystemBrowserForAuthentication": false,
          "customTemplatesEnabled": true
        }
        """;

    // Not the fixture that the other tests share, because these tests change the settings file.
    private readonly BravoHostFixture _fixture = new();

    public ValueTask InitializeAsync()
    {
        return _fixture.InitializeAsync();
    }

    public ValueTask DisposeAsync()
    {
        return _fixture.DisposeAsync();
    }

    [Fact]
    public async Task GetSettings_ReturnsDefaultsWithoutFile()
    {
        var response = await GetSettingsAsync();

        AssertJson(DefaultSettings, response["settings"]);
        AssertJson("{}", response["policies"]);
        Assert.DoesNotContain("problem", response);
        Assert.False(File.Exists(_fixture.SettingsPath));
    }

    [Fact]
    public async Task GetSettings_ReturnsSettingsThatWereSaved()
    {
        await SaveSettingsAsync(CustomSettings);

        var response = await GetSettingsAsync();

        AssertJson(CustomSettings, response["settings"]);
        Assert.DoesNotContain("problem", response);
    }

    [Theory]
    [InlineData("""{ "theme": "dark" }""", "invalid-values", "Some settings aren't valid.")]
    [InlineData("This isn't JSON.", "invalid-file", "The settings file isn't valid.")]
    public async Task GetSettings_ReturnsDefaultsWithProblem(string content, string problemType, string title)
    {
        File.WriteAllText(_fixture.SettingsPath, content);

        var response = await GetSettingsAsync();

        AssertJson(DefaultSettings, response["settings"]);
        var problem = response["problem"]!;
        Assert.Equal(ProblemTypes + problemType, (string?)problem["type"]);
        Assert.Equal(title, (string?)problem["title"]);
        Assert.False(string.IsNullOrEmpty((string?)problem["detail"]));
        Assert.Contains("System.Text.Json", (string?)problem["exception"]!["stackTrace"]);
    }

    [Fact]
    public async Task GetSettings_ReturnsProblemForFileThatCannotBeOpened()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Linux doesn't lock an open file.");
        File.WriteAllText(_fixture.SettingsPath, "{}");
        await using var stream = File.Open(_fixture.SettingsPath, FileMode.Open, FileAccess.ReadWrite, FileShare.None);

        var response = await GetSettingsAsync();

        var problem = response["problem"]!;
        Assert.Equal(ProblemTypes + "read-failed", (string?)problem["type"]);
        Assert.Equal("The settings file can't be opened.", (string?)problem["title"]);
    }

    /// <summary>
    /// The list of the user's date templates is among the page's options in the file, where Bravo 1.x saved it. If the
    /// page could change it, it could make Bravo read any file.
    /// </summary>
    [Fact]
    public async Task SaveSettings_KeepsDateTemplatesThatPageDoesNotKnow()
    {
        const string Templates = """[{"type":0,"path":"C:\\Templates\\Sales.package.json","name":"Sales"}]""";
        File.WriteAllText(
            _fixture.SettingsPath,
            $$"""{ "customOptions": { "locale": "de", "templates": {{Templates}} } }""");

        var response = await GetSettingsAsync();

        AssertJson("""{ "locale": "de" }""", response["settings"]!["customOptions"]);

        var settings = JsonNode.Parse(CustomSettings)!;
        settings["customOptions"]!["templates"] = new JsonArray("Something else");
        await SaveSettingsAsync(settings.ToJsonString());

        var file = JsonNode.Parse(File.ReadAllText(_fixture.SettingsPath))!;
        Assert.Equal("it", (string?)file["customOptions"]!["locale"]);
        Assert.Equal(Templates, file["customOptions"]!["templates"]!.ToJsonString());
    }

    [Fact]
    public async Task SaveSettings_ReturnsProblemWhenFileCannotBeReplaced()
    {
        // A folder with the same name as the file makes the save fail on any operating system.
        Directory.CreateDirectory(_fixture.SettingsPath);

        using var response = await PutSettingsAsync(DefaultSettings);

        var problem = await response.ReadProblemAsync(HttpStatusCode.BadRequest);
        Assert.Equal(ProblemTypes + "save-failed", problem.Type);
        Assert.Equal("The settings file can't be saved.", problem.Title);
        var exception = Assert.IsType<JsonElement>(problem.Extensions["exception"]);
        // Windows and Linux report this case with different exceptions.
        string[] expectedTypes = ["System.UnauthorizedAccessException", "System.IO.IOException"];
        Assert.Contains(exception.GetProperty("type").GetString(), expectedTypes);
    }

    [Theory]
    [InlineData("theme", "\"blue\"")]
    [InlineData("theme", "2")]
    [InlineData("customOptions", "\"it\"")]
    [InlineData("policies", "{}")]
    [InlineData("updateChannel", "2")]
    public async Task SaveSettings_RefusesValueThatIsNotValid(string name, string value)
    {
        var settings = JsonNode.Parse(DefaultSettings)!;
        settings[name] = JsonNode.Parse(value);

        using var response = await PutSettingsAsync(settings.ToJsonString());

        await response.ReadProblemAsync(HttpStatusCode.BadRequest);
        Assert.False(File.Exists(_fixture.SettingsPath));
    }

    private static void AssertJson(string expected, JsonNode? actual)
    {
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(expected), actual), actual?.ToJsonString());
    }

    private async Task<JsonObject> GetSettingsAsync()
    {
        var json = await _fixture.Client.GetStringAsync("/api/settings", TestContext.Current.CancellationToken);

        return JsonNode.Parse(json)!.AsObject();
    }

    private async Task<HttpResponseMessage> PutSettingsAsync(string settings)
    {
        using var content = new StringContent(settings, Encoding.UTF8, "application/json");

        return await _fixture.Client.PutAsync("/api/settings", content, TestContext.Current.CancellationToken);
    }

    private async Task SaveSettingsAsync(string settings)
    {
        using var response = await PutSettingsAsync(settings);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
    }
}
