using System;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using Bravo.Core.Files;
using Bravo.Core.Policies;
using Bravo.Tests.Shared;
using Xunit;

namespace Bravo.Host.Tests.Features.ManageDates;

public sealed class CustomDateTemplateApiTests : IDisposable
{
    private const string TemplatesPath = "/api/custom-date-templates";

    private readonly FakeFileLauncher _fileLauncher = new();
    private readonly FakeFilePicker _filePicker = new();
    private readonly TemporaryFolder _folder = new();

    public CustomDateTemplateApiTests()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "The library can only load templates from Windows paths.");
    }

    public void Dispose()
    {
        _folder.Dispose();
    }

    [Fact]
    public async Task GetTemplates_ReturnsReasonForTemplatesThatCannotBeUsed()
    {
        var organizationFolder = Path.Combine(_folder.Path, "Organization");
        var companyPath = SampleDateTemplate.SavePackage(organizationFolder, "Contoso");
        await using var fixture = await StartHostAsync(organizationFolder);
        var salesPath = SampleDateTemplate.SaveWorkspace(_folder.Path, "My.Template", "My");
        var damagedPath = SampleDateTemplate.SaveFile(_folder.Path, "Damaged.package.json", "{");
        SaveList(fixture, (salesPath, "Old name"), (damagedPath, "R&amp;D"), (@"C:\Gone\Gone.package.json", "Gone"));
        var settings = File.ReadAllText(fixture.SettingsPath);

        var response = await GetTemplatesAsync(fixture);

        Assert.True((bool)response["isComplete"]!);
        Assert.False(response.ContainsKey("organizationProblem"));
        var templates = response["templates"]!.AsArray();
        Assert.Equal(["Contoso", "My", "R&D", "Gone"], templates.Select(template => (string?)template!["name"]));
        Assert.Equal(
            ["organization", "user", "user", "user"],
            templates.Select(template => (string?)template!["type"]));
        Assert.Equal(companyPath, (string?)templates[0]!["path"]);
        Assert.Equal(Path.Combine(_folder.Path, "My.Template"), (string?)templates[1]!["workspacePath"]);
        Assert.Equal(
            [null, null, "template-not-readable", "template-file-not-found"],
            templates.Select(template => ((string?)template!["problem"]?["type"])?.Split('/').Last()));
        // Opening the options never changes the list. In Bravo 1.x it removed the damaged template.
        Assert.Equal(settings, File.ReadAllText(fixture.SettingsPath));
    }

    [Fact]
    public async Task GetTemplates_ReturnsReasonForFolderOfOrganization()
    {
        await using var fixture = await StartHostAsync(Path.Combine(_folder.Path, "Missing"));
        SaveList(fixture, (SampleDateTemplate.SavePackage(_folder.Path, "Sales"), "Sales"));

        var response = await GetTemplatesAsync(fixture);

        Assert.Equal(
            "https://docs.sqlbi.com/bravo/problems/manage-dates/organization-templates-not-readable",
            (string?)response["organizationProblem"]!["type"]);
        Assert.Equal("Sales", (string?)Assert.Single(response["templates"]!.AsArray())!["name"]);
    }

    /// <summary>
    /// The list has to show the template, so that the user can remove it.
    /// </summary>
    [Fact]
    public async Task GetTemplates_ReturnsTemplateThatIsStillLoading()
    {
        using var slowFile = new SlowFile(".package.json");
        await using var fixture = await StartHostAsync();
        SaveList(fixture, (slowFile.Path, "Slow"));

        var response = await fixture.Client.GetFromJsonAsync<JsonObject>(
            TemplatesPath,
            TestContext.Current.CancellationToken);

        Assert.False((bool)response!["isComplete"]!);
        var template = Assert.Single(response["templates"]!.AsArray())!.AsObject();
        Assert.Equal("Slow", (string?)template["name"]);
        Assert.False(template.ContainsKey("problem"));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Add_AddsPickedTemplateToList(bool picksWorkspace)
    {
        var packagePath = SampleDateTemplate.SaveWorkspace(_folder.Path, "Sales", "Sales");
        var folder = Path.Combine(_folder.Path, "Sales");
        _filePicker.Close(picksWorkspace ? Path.Combine(folder, "Sales.code-workspace") : packagePath);
        await using var fixture = await StartHostAsync();

        using var response = await PostAsync(fixture, "");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal([FileType.DateTemplatePackage, FileType.CodeWorkspace], _filePicker.FileTypes);
        var entry = Assert.Single(ReadList(fixture));
        var expected = new JsonObject
        {
            ["type"] = 0,
            ["path"] = packagePath,
            ["name"] = "Sales",
            ["workspacePath"] = folder,
            ["workspaceName"] = "Sales",
            ["hasWorkspace"] = true,
            ["hasPackage"] = true,
        };
        Assert.True(JsonNode.DeepEquals(expected, entry), entry!.ToJsonString());
    }

    [Theory]
    [InlineData("Damaged.package.json", "template-not-readable")]
    [InlineData("Empty.code-workspace", "workspace-package-not-found")]
    public async Task Add_RefusesFileThatIsNotTemplate(string fileName, string expectedProblem)
    {
        _filePicker.Close(SampleDateTemplate.SaveFile(_folder.Path, fileName, "{}"));
        await using var fixture = await StartHostAsync();

        using var response = await PostAsync(fixture, "");

        var problem = await response.ReadProblemAsync(HttpStatusCode.BadRequest);
        Assert.Equal($"https://docs.sqlbi.com/bravo/problems/manage-dates/{expectedProblem}", problem.Type);
        Assert.False(File.Exists(fixture.SettingsPath));
    }

    [Theory]
    [InlineData("")]
    [InlineData("/pick")]
    public async Task AddAndPick_ReturnNothingIfUserCancels(string action)
    {
        _filePicker.Close(null);
        await using var fixture = await StartHostAsync();

        using var response = await PostAsync(fixture, action);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.False(File.Exists(fixture.SettingsPath));
    }

    [Fact]
    public async Task Pick_ReturnsTemplateWithoutAddingIt()
    {
        _filePicker.Close(SampleDateTemplate.SavePackage(_folder.Path, "Contoso", "Config-07"));
        await using var fixture = await StartHostAsync();

        using var response = await PostAsync(fixture, "/pick");

        Assert.Equal([FileType.DateTemplatePackage], _filePicker.FileTypes);
        var configuration = await response.ReadJsonAsync();
        Assert.Equal("Contoso", (string?)configuration["name"]);
        Assert.True((bool)configuration["isCustom"]!);
        Assert.False(configuration.ContainsKey("templateType"));
        Assert.Equal("weekly445", (string?)configuration["options"]!["defaults"]!["quarterWeekType"]);
        Assert.False(File.Exists(fixture.SettingsPath));
    }

    [Fact]
    public async Task Remove_RemovesOnlyThatTemplate()
    {
        await using var fixture = await StartHostAsync();
        var path = SampleDateTemplate.SavePackage(_folder.Path, "B");
        SaveList(fixture, (@"C:\Templates\A.package.json", "Same"), (path, "Same"));
        var templates = (await GetTemplatesAsync(fixture))["templates"]!.AsArray();

        using var response = await fixture.Client.DeleteAsync(
            $"{TemplatesPath}/{(string?)templates[1]!["id"]}",
            TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal(@"C:\Templates\A.package.json", (string?)Assert.Single(ReadList(fixture))!["path"]);
        Assert.True(File.Exists(path));
    }

    [Fact]
    public async Task OpenFolder_ShowsWorkspaceOrFolderOfPackage()
    {
        await using var fixture = await StartHostAsync();
        var workspacePackage = SampleDateTemplate.SaveWorkspace(_folder.Path, "Sales", "Sales");
        var package = SampleDateTemplate.SavePackage(_folder.Path, "Contoso");
        SaveList(fixture, (workspacePackage, "Sales"), (package, "Contoso"));
        var templates = (await GetTemplatesAsync(fixture))["templates"]!.AsArray();

        foreach (var template in templates)
        {
            using var response = await PostAsync(fixture, $"/{(string?)template!["id"]}/open-folder");
            Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        }

        Assert.Equal([Path.Combine(_folder.Path, "Sales"), _folder.Path], _fileLauncher.Folders);

        _fileLauncher.Result = FileErrors.FolderNotFound;
        using var failedResponse = await PostAsync(fixture, $"/{(string?)templates[0]!["id"]}/open-folder");
        var problem = await failedResponse.ReadProblemAsync(HttpStatusCode.BadRequest);
        Assert.Equal("https://docs.sqlbi.com/bravo/problems/files/folder-not-found", problem.Type);

        using var unknownResponse = await PostAsync(fixture, "/Unknown/open-folder");
        Assert.Equal(HttpStatusCode.NotFound, unknownResponse.StatusCode);
    }

    [Fact]
    public async Task GetBuiltInTemplates_ReturnsNamesUnlessPolicyHidesThem()
    {
        await using var fixture = await StartHostAsync();
        var templates = await fixture.Client.GetFromJsonAsync<JsonArray>(
            "/api/date-templates",
            TestContext.Current.CancellationToken);
        Assert.Equal(7, templates!.Count);
        Assert.Equal("""{"id":"Config-01","name":"Config-01"}""", templates[0]!.ToJsonString());

        var policies = new ApplicationPolicies
        {
            BuiltInTemplatesEnabled = false,
        };
        await using var managedFixture = await BravoHostFixture.StartAsync(new FakePolicyReader(policies));
        Assert.Equal(
            "[]",
            await managedFixture.Client.GetStringAsync("/api/date-templates", TestContext.Current.CancellationToken));
    }

    /// <summary>
    /// The entry must have all the members that Bravo 1.x reads.
    /// </summary>
    [Fact]
    public async Task CreateWorkspace_AddsTemplateToList()
    {
        _filePicker.Close(_folder.Path);
        await using var fixture = await StartHostAsync();

        using var response = await CreateWorkspaceAsync(fixture, "R&D", "Config-07");

        var template = await response.ReadJsonAsync();
        var folder = Path.Combine(_folder.Path, "R_D");
        Assert.Equal("R_D", (string?)template["name"]);
        Assert.Equal(folder, (string?)template["workspacePath"]);
        var expected = new JsonObject
        {
            ["type"] = 0,
            ["path"] = Path.Combine(folder, "dist", "R_D.package.json"),
            ["name"] = "R_D",
            ["workspacePath"] = folder,
            ["workspaceName"] = "R_D",
            ["hasWorkspace"] = true,
            ["hasPackage"] = true,
        };
        var entry = Assert.Single(ReadList(fixture));
        Assert.True(JsonNode.DeepEquals(expected, entry), entry!.ToJsonString());
        var listedTemplate = Assert.Single((await GetTemplatesAsync(fixture))["templates"]!.AsArray())!.AsObject();
        Assert.Equal((string?)template["id"], (string?)listedTemplate["id"]);
        Assert.False(listedTemplate.ContainsKey("problem"));
    }

    /// <summary>
    /// The key is saved in a file, so it must not be the API key that the page uses.
    /// </summary>
    [Fact]
    public async Task CreateWorkspace_SavesAddressAndKeyForEditor()
    {
        _filePicker.Close(_folder.Path);
        await using var fixture = await StartHostAsync();

        using var response = await CreateWorkspaceAsync(fixture, "Sales", "Config-01");

        var path = Path.Combine(_folder.Path, "Sales", "bravo-config.json");
        var connection = JsonNode.Parse(File.ReadAllText(path))!.AsObject();
        Assert.Equal(["address", "token"], connection.Select(member => member.Key));
        // The extension adds the slash.
        Assert.Equal(fixture.Client.BaseAddress!.ToString().TrimEnd('/'), (string?)connection["address"]);
        Assert.Equal(32, ((string?)connection["token"])?.Length);
        Assert.NotEqual(fixture.ApiKey, (string?)connection["token"]);
    }

    [Fact]
    public async Task CreateWorkspace_ReturnsNothingIfUserCancels()
    {
        _filePicker.Close(null);
        await using var fixture = await StartHostAsync();

        using var response = await CreateWorkspaceAsync(fixture, "Sales", "Config-01");

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Empty(Directory.GetFileSystemEntries(_folder.Path));
        Assert.False(File.Exists(fixture.SettingsPath));
    }

    [Fact]
    public async Task CreateWorkspace_ReturnsReasonOfFailure()
    {
        Directory.CreateDirectory(Path.Combine(_folder.Path, "Sales"));
        _filePicker.Close(_folder.Path);
        await using var fixture = await StartHostAsync();

        using var response = await CreateWorkspaceAsync(fixture, "Sales", "Config-01");

        var problem = await response.ReadProblemAsync(HttpStatusCode.BadRequest);
        Assert.Equal(
            "https://docs.sqlbi.com/bravo/problems/manage-dates/workspace-already-exists",
            problem.Type);
        Assert.False(File.Exists(fixture.SettingsPath));
    }

    [Theory]
    [InlineData(" ", "Config-01")]
    [InlineData("Sales", "Config-08")]
    [InlineData("Sales", "../Config-01")]
    public async Task CreateWorkspace_RefusesWhatPageNeverSends(string name, string baseTemplateId)
    {
        await using var fixture = await StartHostAsync();

        using var response = await CreateWorkspaceAsync(fixture, name, baseTemplateId);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(0, _filePicker.Count);
    }

    /// <summary>
    /// A colleague has sent the user the workspace without its package, which the extension builds later.
    /// </summary>
    [Fact]
    public async Task Add_AddsWorkspaceWithoutPackage()
    {
        var packagePath = SampleDateTemplate.SaveWorkspace(_folder.Path, "Sales", "Sales", sourceName: "Sales 2027");
        var folder = Path.Combine(_folder.Path, "Sales");
        var package = File.ReadAllText(packagePath);
        Directory.Delete(Path.Combine(folder, "dist"), recursive: true);
        _filePicker.Close(Path.Combine(folder, "Sales.code-workspace"));
        await using var fixture = await StartHostAsync();

        using var response = await PostAsync(fixture, "");

        var id = (string?)(await response.ReadJsonAsync())["id"];
        var template = Assert.Single((await GetTemplatesAsync(fixture))["templates"]!.AsArray())!;
        Assert.Equal("Sales 2027", (string?)template["name"]);
        Assert.Equal(folder, (string?)template["workspacePath"]);
        Assert.EndsWith("/workspace-package-not-found", (string?)template["problem"]!["type"]);

        using var openResponse = await PostAsync(fixture, $"/{id}/open-workspace");
        Assert.Equal(HttpStatusCode.NoContent, openResponse.StatusCode);
        Assert.Equal([Path.Combine(folder, "Sales.code-workspace")], _fileLauncher.Files);

        SampleDateTemplate.SaveFile(Path.Combine(folder, "dist"), "Sales 2027.package.json", package);
        template = Assert.Single((await GetTemplatesAsync(fixture))["templates"]!.AsArray())!;
        Assert.Null(template["problem"]);
    }

    [Fact]
    public async Task OpenWorkspace_OpensWorkspaceWhosePackageIsGone()
    {
        var packagePath = SampleDateTemplate.SaveWorkspace(_folder.Path, "My.Template", "My");
        var folder = Path.Combine(_folder.Path, "My.Template");
        File.Delete(packagePath);
        await using var fixture = await StartHostAsync();
        SaveList(fixture, (packagePath, "My"));
        var template = Assert.Single((await GetTemplatesAsync(fixture))["templates"]!.AsArray())!;
        Assert.Equal(folder, (string?)template["workspacePath"]);

        using var response = await PostAsync(fixture, $"/{(string?)template["id"]}/open-workspace");

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal([Path.Combine(folder, "My.code-workspace")], _fileLauncher.Files);
        Assert.True(File.Exists(Path.Combine(folder, "bravo-config.json")));
    }

    [Fact]
    public async Task OpenWorkspace_ReturnsReasonOfFailure()
    {
        var packagePath = SampleDateTemplate.SaveWorkspace(_folder.Path, "Sales", "Sales");
        await using var fixture = await StartHostAsync();
        SaveList(fixture, (packagePath, "Sales"));
        var template = Assert.Single((await GetTemplatesAsync(fixture))["templates"]!.AsArray())!;
        var action = $"/{(string?)template["id"]}/open-workspace";

        _fileLauncher.Result = FileErrors.FileOpenFailed(new Win32Exception(1155));
        using var launchResponse = await PostAsync(fixture, action);
        var problem = await launchResponse.ReadProblemAsync(HttpStatusCode.BadRequest);
        Assert.Equal("https://docs.sqlbi.com/bravo/problems/files/file-open-failed", problem.Type);

        Directory.Delete(Path.Combine(_folder.Path, "Sales"), recursive: true);
        using var folderResponse = await PostAsync(fixture, action);
        problem = await folderResponse.ReadProblemAsync(HttpStatusCode.BadRequest);
        Assert.Equal("https://docs.sqlbi.com/bravo/problems/files/folder-not-found", problem.Type);

        using var unknownResponse = await PostAsync(fixture, "/Unknown/open-workspace");
        Assert.Equal(HttpStatusCode.NotFound, unknownResponse.StatusCode);
    }

    private static Task<HttpResponseMessage> CreateWorkspaceAsync(
        BravoHostFixture fixture,
        string name,
        string baseTemplateId)
    {
        return fixture.Client.PostAsJsonAsync(
            "/api/date-template-workspaces",
            new { name, baseTemplateId },
            TestContext.Current.CancellationToken);
    }

    private static async Task<JsonObject> GetTemplatesAsync(BravoHostFixture fixture)
    {
        var response = await fixture.Client.GetFromJsonAsync<JsonObject>(
            $"{TemplatesPath}?waitForAll=true",
            TestContext.Current.CancellationToken);

        return response!;
    }

    private static Task<HttpResponseMessage> PostAsync(BravoHostFixture fixture, string action)
    {
        return fixture.Client.PostAsync(
            $"{TemplatesPath}{action}",
            content: null,
            TestContext.Current.CancellationToken);
    }

    private static JsonArray ReadList(BravoHostFixture fixture)
    {
        var settings = JsonNode.Parse(File.ReadAllText(fixture.SettingsPath))!;

        return settings["customOptions"]!["templates"]!.AsArray();
    }

    /// <summary>
    /// Saves the user's list as Bravo 1.x does.
    /// </summary>
    private static void SaveList(BravoHostFixture fixture, params (string Path, string Name)[] templates)
    {
        var entries = templates.Select(template => new JsonObject
        {
            ["type"] = 0,
            ["path"] = template.Path,
            ["name"] = template.Name,
            ["hasPackage"] = true,
        });
        var settings = new JsonObject
        {
            ["customOptions"] = new JsonObject
            {
                ["templates"] = new JsonArray([.. entries]),
            },
        };
        File.WriteAllText(fixture.SettingsPath, settings.ToJsonString());
    }

    private Task<BravoHostFixture> StartHostAsync(string? organizationFolder = null)
    {
        var policies = new ApplicationPolicies
        {
            CustomTemplatesOrganizationRepositoryPath = organizationFolder,
        };

        return BravoHostFixture.StartAsync(
            new FakePolicyReader(policies),
            filePicker: _filePicker,
            fileLauncher: _fileLauncher);
    }
}
