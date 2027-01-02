using System;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using Bravo.Core.Features.ManageDates;
using Bravo.Core.Files;
using Bravo.Tests.Shared;
using Xunit;

namespace Bravo.Core.Tests.Features.ManageDates;

public sealed class DateTemplateWorkspaceTests : IDisposable
{
    private static readonly TemplateEditorConnection s_connection = new("http://127.0.0.1:50000", "key");

    private readonly TemporaryFolder _folder = new();
    private readonly FakeFileLauncher _launcher = new();

    public DateTemplateWorkspaceTests()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "The library can only load templates from Windows paths.");
    }

    public void Dispose()
    {
        _folder.Dispose();
    }

    /// <summary>
    /// For a template called "My.Template", Bravo 1.x creates the folder My.Template with the files My.code-workspace
    /// and My.package.json.
    /// </summary>
    [Theory]
    [InlineData("Sales", "Sales")]
    [InlineData("My.Template", "My")]
    public void Find_ReturnsWorkspaceWhateverItsName(string folderName, string workspaceName)
    {
        var path = SampleDateTemplate.SaveWorkspace(_folder.Path, folderName, workspaceName);

        Assert.Equal(Path.Combine(_folder.Path, folderName), DateTemplateWorkspace.Find(path)?.Folder);
    }

    [Fact]
    public void Find_ReturnsNullForPackageOnItsOwn()
    {
        var path = SampleDateTemplate.SavePackage(Path.Combine(_folder.Path, "Shared", "dist"), "Sales");
        Assert.Null(DateTemplateWorkspace.Find(path));

        // Somebody else's workspace: it has no template to edit.
        SampleDateTemplate.SaveFile(Path.Combine(_folder.Path, "Shared"), "Other.code-workspace", "{}");
        Assert.Null(DateTemplateWorkspace.Find(path));

        SampleDateTemplate.SaveFile(Path.Combine(_folder.Path, "Shared", "src"), "index.js", "");
        Assert.Null(DateTemplateWorkspace.Find(path));

        Assert.Null(DateTemplateWorkspace.Find(@"C:\Sales.package.json"));
    }

    [Fact]
    public void FindPackage_ReturnsOnlyPackage()
    {
        var folder = SaveWorkspace("Sales", sourceName: "Renamed", "Sales");

        Assert.Equal("Sales.package.json", FindPackageName(folder));
    }

    /// <summary>
    /// A workspace can have two packages. Bravo 1.x creates one, and the extension builds another if it names it
    /// differently or if the author has renamed the template.
    /// </summary>
    [Theory]
    [InlineData("R&D", "R&amp;D", "R&D")]
    [InlineData("My.Template", "My.Template", "My")]
    [InlineData("Sales 2027", "Sales 2027", "Sales")]
    [InlineData("Sales <2027>", "Sales &lt;2027&gt;", "Sales _2027_")]
    public void FindPackage_PrefersPackageThatExtensionBuilds(
        string sourceName,
        string packageName,
        string otherPackageName)
    {
        var folder = SaveWorkspace(otherPackageName, sourceName, packageName, otherPackageName);

        Assert.Equal($"{packageName}.package.json", FindPackageName(folder));
    }

    [Fact]
    public void FindPackage_FallsBackToPackageWithNameOfWorkspace()
    {
        var folder = SaveWorkspace("sales", sourceName: "Renamed", "Sales", "Sales 2026");
        Assert.Equal("Sales.package.json", FindPackageName(folder));

        File.Move(Path.Combine(folder, "sales.code-workspace"), Path.Combine(folder, "Other.code-workspace"));
        Assert.Equal(
            "manage-dates/workspace-package-not-found",
            new DateTemplateWorkspace(folder).FindPackage().Error?.Code);
    }

    /// <summary>
    /// Bravo 1.x kept this name in the source. Windows would write the package to a hidden stream of a file called
    /// Sales.
    /// </summary>
    [Fact]
    public void FindSuccessor_ReturnsNullIfExtensionCannotSavePackage()
    {
        var folder = SaveWorkspace("Sales_ 2024", sourceName: "Sales: 2024", "Sales_ 2024");
        File.WriteAllText(Path.Combine(folder, "dist", "Sales: 2024.package.json"), "{}");

        var workspace = new DateTemplateWorkspace(folder);

        Assert.Null(workspace.FindSuccessor(Path.Combine(folder, "dist", "Sales_ 2024.package.json")));
    }

    [Fact]
    public void FindPackage_ReturnsErrorWithoutPackage()
    {
        var folder = SaveWorkspace("Sales", sourceName: "Sales");

        var error = new DateTemplateWorkspace(folder).FindPackage().Error;

        Assert.Equal("manage-dates/workspace-package-not-found", error?.Code);
        Assert.Equal(Path.Combine(folder, "dist"), error?.Detail);

        Directory.Delete(folder, recursive: true);
        error = new DateTemplateWorkspace(folder).FindPackage().Error;
        Assert.Equal("manage-dates/template-file-not-found", error?.Code);
    }

    /// <summary>
    /// The extension starts only if it finds bravo-config.json. It gets the names of the other source files from the
    /// main one in the src folder.
    /// </summary>
    [Theory]
    [InlineData("Config-01", "DateTemplate-01", "HolidaysDefinition", "TimeIntelligence-01")]
    [InlineData("Config-02", "DateTemplate-02", "HolidaysDefinition", "TimeIntelligence-02")]
    [InlineData("Config-03", "DateTemplate-03", "TimeIntelligence-03")]
    [InlineData("Config-04", "DateTemplate-04", "TimeIntelligence-04")]
    [InlineData("Config-05", "DateTemplate-05", "HolidaysDefinition", "TimeIntelligence-05")]
    [InlineData("Config-06", "DateTemplate-06", "HolidaysDefinition", "TimeIntelligence-06")]
    [InlineData("Config-07", "DateTemplate-07", "HolidaysDefinition", "TimeIntelligence-07")]
    public void Create_WritesFilesOfWorkspace(string templateId, params string[] parts)
    {
        var workspace = Create("Sales", templateId).Value;

        Assert.Equal(Path.Combine(_folder.Path, "Sales"), workspace.Folder);
        string[] sections = [$"DateLocalization-{templateId[^2..]}", .. parts];
        string[] expectedFiles =
        [
            ".gitignore",
            ".vscode/extensions.json",
            "bravo-config.json",
            "dist/Sales.package.json",
            "Sales.code-workspace",
            .. sections.Select(section => $"src/{section}.json"),
            $"src/{templateId}.template.json",
        ];
        Assert.Equal(expectedFiles.Order(StringComparer.Ordinal), GetFiles(workspace.Folder));

        var package = ReadJson(workspace.Folder, "dist/Sales.package.json");
        Assert.Equal(["Config", .. sections.Order()], package.Select(section => section.Key).Order());
        Assert.True(JsonNode.DeepEquals(
            ReadJson(workspace.Folder, $"src/{templateId}.template.json"),
            package["Config"]));
        Assert.All(sections, section => Assert.True(JsonNode.DeepEquals(
            ReadJson(workspace.Folder, $"src/{section}.json"),
            package[section])));
    }

    [Fact]
    public void Create_KeepsConfigurationOfBaseTemplate()
    {
        var folder = Create("Sales", "Config-07").Value.Folder;

        var configuration = ReadJson(folder, "src/Config-07.template.json");
        var baseConfiguration = ReadJson(AppContext.BaseDirectory, "DateTemplates/Config-07.template.json");
        // The schema comes first. Visual Studio Code uses it to check the file and suggest values.
        Assert.Equal(["$schema", "Name", "Templates"], configuration.Select(member => member.Key).Take(3));
        Assert.Equal("Sales", (string?)configuration["Name"]);
        baseConfiguration.Remove("Description");
        configuration.Remove("Name");
        Assert.True(JsonNode.DeepEquals(baseConfiguration, configuration));
    }

    /// <summary>
    /// The published extension and the workspaces that users already have depend on these files.
    /// </summary>
    [Fact]
    public void Create_WritesSettingsOfEditor()
    {
        var folder = Create("Sales").Value.Folder;

        AssertJson("""{ "recommendations": ["sqlbi.bravo-template-editor"] }""", folder, ".vscode/extensions.json");
        AssertJson("""{ "folders": [{ "path": "." }] }""", folder, "Sales.code-workspace");
        AssertJson("""{ "address": "http://127.0.0.1:50000", "token": "key" }""", folder, "bravo-config.json");
        Assert.Contains("bravo-config.json", File.ReadAllLines(Path.Combine(folder, ".gitignore")));
    }

    /// <summary>
    /// The extension names the package after the template, so the names must match. It treats the name as HTML, so the
    /// name can't have an ampersand.
    /// </summary>
    [Theory]
    [InlineData("Été 2027 日本", "Été 2027 日本")]
    [InlineData("My.Template", "My.Template")]
    [InlineData("R&D", "R_D")]
    [InlineData("Sales/2027: \"all\"?", "Sales_2027_ _all__")]
    [InlineData(" Sales. ", "Sales_")]
    [InlineData("...", ".._")]
    [InlineData("con", "con_")]
    public void Create_UsesSameNameEverywhere(string name, string expectedName)
    {
        var workspace = Create(name).Value;

        Assert.Equal(Path.Combine(_folder.Path, expectedName), workspace.Folder);
        Assert.Equal([expectedName], Directory.GetDirectories(_folder.Path).Select(Path.GetFileName));
        Assert.True(File.Exists(Path.Combine(workspace.Folder, $"{expectedName}.code-workspace")));
        Assert.Equal($"{expectedName}.package.json", FindPackageName(workspace.Folder));
        Assert.Equal(expectedName, workspace.ReadTemplateName());
        Assert.Equal(expectedName, DateTemplate.LoadPackage(workspace.FindPackage().Value).Value.Configuration.Name);
    }

    [Fact]
    public void Create_DoesNotTouchExistingFolder()
    {
        var path = SampleDateTemplate.SaveFile(Path.Combine(_folder.Path, "Sales"), "Notes.txt", "Mine");

        var error = Create("sales").Error;

        Assert.Equal("manage-dates/workspace-already-exists", error?.Code);
        Assert.Equal([path], Directory.GetFiles(_folder.Path, "*", SearchOption.AllDirectories));
    }

    /// <summary>
    /// A request that loses the race must not delete the files of the other one.
    /// </summary>
    [Fact]
    public async Task Create_CreatesFolderOnlyOnce()
    {
        var results = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => Task.Run(() => Create("Sales"))));

        var workspace = Assert.Single(results, result => result.IsSuccess).Value;
        Assert.Equal(10, GetFiles(workspace.Folder).Length);
        Assert.Equal([workspace.Folder], Directory.GetFileSystemEntries(_folder.Path));
    }

    [Fact]
    public void Create_LeavesNothingBehindIfItFails()
    {
        // Windows accepts this name for the folder, but not with the extension of the workspace file.
        var error = Create(new string('a', 250)).Error;

        Assert.Equal("manage-dates/workspace-not-writable", error?.Code);
        Assert.Empty(Directory.GetFileSystemEntries(_folder.Path));
    }

    [Theory]
    [InlineData("Sales", "Sales")]
    [InlineData("My.Template", "My")]
    public void OpenInEditor_SavesConnectionAndOpensWorkspace(string folderName, string workspaceName)
    {
        // A workspace from a Git repository doesn't have bravo-config.json.
        SampleDateTemplate.SaveWorkspace(_folder.Path, folderName, workspaceName);
        var folder = Path.Combine(_folder.Path, folderName);

        Assert.True(new DateTemplateWorkspace(folder).OpenInEditor(_launcher, s_connection).IsSuccess);

        Assert.Equal([Path.Combine(folder, $"{workspaceName}.code-workspace")], _launcher.Files);
        AssertJson("""{ "address": "http://127.0.0.1:50000", "token": "key" }""", folder, "bravo-config.json");
    }

    [Fact]
    public void OpenInEditor_ReplacesConnectionOfEarlierRun()
    {
        var folder = Create("Sales").Value.Folder;
        var connection = new TemplateEditorConnection("http://127.0.0.1:50001", "other key");

        new DateTemplateWorkspace(folder).OpenInEditor(_launcher, connection);

        AssertJson("""{ "address": "http://127.0.0.1:50001", "token": "other key" }""", folder, "bravo-config.json");
    }

    [Fact]
    public void OpenInEditor_ChoosesFileWithNameOfFolder()
    {
        var folder = Create("Sales").Value.Folder;
        SampleDateTemplate.SaveFile(folder, "Another.code-workspace", "{}");

        Assert.True(new DateTemplateWorkspace(folder).OpenInEditor(_launcher, s_connection).IsSuccess);
        Assert.Equal([Path.Combine(folder, "Sales.code-workspace")], _launcher.Files);

        File.Move(Path.Combine(folder, "Sales.code-workspace"), Path.Combine(folder, "Other.code-workspace"));
        var error = new DateTemplateWorkspace(folder).OpenInEditor(_launcher, s_connection).Error;
        Assert.Equal("manage-dates/workspace-file-not-found", error?.Code);
        Assert.Single(_launcher.Files);
    }

    [Fact]
    public void OpenInEditor_ReturnsReasonOfFailure()
    {
        var folder = Create("Sales").Value.Folder;
        File.SetAttributes(Path.Combine(folder, "bravo-config.json"), FileAttributes.ReadOnly);

        var error = new DateTemplateWorkspace(folder).OpenInEditor(_launcher, s_connection).Error;

        Assert.Equal("manage-dates/workspace-not-writable", error?.Code);
        File.SetAttributes(Path.Combine(folder, "bravo-config.json"), FileAttributes.Normal);

        Directory.Delete(folder, recursive: true);
        error = new DateTemplateWorkspace(folder).OpenInEditor(_launcher, s_connection).Error;
        Assert.Equal("files/folder-not-found", error?.Code);
        Assert.Empty(_launcher.Files);
    }

    private static void AssertJson(string expected, string folder, string name)
    {
        var content = ReadJson(folder, name);

        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(expected), content), content.ToJsonString());
    }

    private static string FindPackageName(string folder)
    {
        return Path.GetFileName(new DateTemplateWorkspace(folder).FindPackage().Value);
    }

    private static string[] GetFiles(string folder)
    {
        return
        [
            .. Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories)
                .Select(path => Path.GetRelativePath(folder, path).Replace('\\', '/'))
                .Order(StringComparer.Ordinal),
        ];
    }

    private static JsonObject ReadJson(string folder, string name)
    {
        return JsonNode.Parse(File.ReadAllText(Path.Combine(folder, name)))!.AsObject();
    }

    private Result<DateTemplateWorkspace> Create(string name, string templateId = "Config-01")
    {
        var baseTemplate = SampleDateTemplate.CreateProvider().BuiltInTemplates
            .Single(template => template.Id == templateId);

        return DateTemplateWorkspace.Create(_folder.Path, name, baseTemplate, s_connection);
    }

    /// <summary>
    /// Saves a workspace with the given packages, and returns its folder.
    /// </summary>
    private string SaveWorkspace(string name, string sourceName, params string[] packageNames)
    {
        var folder = Path.Combine(_folder.Path, name);
        var source = new JsonObject
        {
            ["Name"] = sourceName,
        };
        SampleDateTemplate.SaveFile(folder, $"{name}.code-workspace", "{}");
        SampleDateTemplate.SaveFile(
            Path.Combine(folder, "src"),
            "Config-01.template.json",
            source.ToJsonString());
        foreach (var packageName in packageNames)
        {
            SampleDateTemplate.SavePackage(Path.Combine(folder, "dist"), packageName);
        }

        return folder;
    }
}
