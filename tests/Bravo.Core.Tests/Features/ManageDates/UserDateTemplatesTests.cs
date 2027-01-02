using System;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using Bravo.Core.Features.ManageDates;
using Bravo.Core.Settings;
using Bravo.Tests.Shared;
using Xunit;

namespace Bravo.Core.Tests.Features.ManageDates;

public sealed class UserDateTemplatesTests : IDisposable
{
    /// <summary>
    /// What Bravo 1.0.14 saves. The fifth entry isn't valid, and somebody must have edited it.
    /// </summary>
    private const string Settings = """
        {
          "theme": 1,
          "customOptions": {
            "locale": "it",
            "templates": [
              {
                "type": 0,
                "path": "C:\\Templates\\Sales\\dist\\Sales.package.json",
                "name": "R&amp;D",
                "description": "Sales calendar",
                "workspacePath": "C:\\Templates\\Sales",
                "workspaceName": "Sales",
                "hasWorkspace": true,
                "hasPackage": true
              },
              { "type": 0, "path": "C:\\Templates\\A.package.json", "name": "Same", "hasPackage": true },
              { "type": 0, "path": "C:\\Templates\\B.package.json", "name": "Same", "hasPackage": false },
              { "type": 0, "workspacePath": "C:\\Templates\\New", "name": "New", "hasWorkspace": true },
              { "type": "user", "path": 1, "name": "Broken" },
              "Something else"
            ]
          }
        }
        """;

    private readonly TemporaryFolder _folder = new();
    private readonly UserSettingsFile _settingsFile;
    private readonly UserDateTemplates _templates;

    public UserDateTemplatesTests()
    {
        File.WriteAllText(Path.Combine(_folder.Path, "usersettings.json"), Settings);
        _settingsFile = new UserSettingsFile(new DataFolder(_folder.Path));
        _templates = new UserDateTemplates(_settingsFile);
    }

    public void Dispose()
    {
        _folder.Dispose();
    }

    [Fact]
    public void Read_ReturnsTemplatesOfBravo1InOrder()
    {
        var templates = _templates.Read();

        Assert.Equal(["R&D", "Same", "Same", "New", "Broken"], templates.Select(template => template.DisplayName));
        Assert.Equal(@"C:\Templates\Sales\dist\Sales.package.json", templates[0].Path);
        Assert.Equal(@"C:\Templates\Sales", templates[0].WorkspacePath);
        Assert.Null(templates[3].Path);
    }

    /// <summary>
    /// In Bravo 1.x, removing the third template removed the second one from the file.
    /// </summary>
    [Fact]
    public void Remove_RemovesOnlyThatTemplate()
    {
        var expected = ReadEntries();
        expected.RemoveAt(2);

        var result = _templates.Remove(_templates.Read()[2].Id);

        Assert.True(result.IsSuccess);
        Assert.Equal(expected.ToJsonString(), ReadEntries().ToJsonString());
        var settings = _settingsFile.Read().Settings;
        Assert.Equal(Theme.Light, settings.Theme);
        Assert.Equal("it", (string?)settings.CustomOptions?["locale"]);
    }

    /// <summary>
    /// The file is the same, whatever the case of its path. Bravo 1.x replaced any other template without a workspace
    /// that had the same name.
    /// </summary>
    [Fact]
    public void Add_ReplacesEntryForSameFile()
    {
        var entries = ReadEntries();

        _templates.Add(new UserDateTemplateEntry
        {
            Path = @"C:\TEMPLATES\B.package.json",
            Name = "Same",
        });

        var expectedEntry = JsonNode.Parse("""
            {
              "type": 0,
              "path": "C:\\TEMPLATES\\B.package.json",
              "name": "Same",
              "hasWorkspace": false,
              "hasPackage": true
            }
            """);
        entries[2] = expectedEntry;
        Assert.True(JsonNode.DeepEquals(entries, ReadEntries()), ReadEntries().ToJsonString());
    }

    /// <summary>
    /// Bravo 1.x added a workspace without its package, which didn't exist yet.
    /// </summary>
    [Fact]
    public void Add_ReplacesEntryForSameWorkspace()
    {
        var count = ReadEntries().Count;
        var workspacePath = _templates.Read()[3].WorkspacePath;

        _templates.Add(new UserDateTemplateEntry
        {
            Path = $@"{workspacePath}\dist\New.package.json",
            Name = "New",
            WorkspacePath = workspacePath,
        });

        Assert.Equal(count, ReadEntries().Count);
        Assert.Equal($@"{workspacePath}\dist\New.package.json", _templates.Read()[3].Path);
    }

    /// <summary>
    /// The package has been deleted, and the user picks the workspace again.
    /// </summary>
    [Fact]
    public void Add_KeepsEntryWithPackageForSameWorkspace()
    {
        var entries = ReadEntries();
        var workspacePath = _templates.Read()[0].WorkspacePath;
        Assert.NotNull(_templates.Read()[0].Path);

        _templates.Add(new UserDateTemplateEntry
        {
            Name = "Sales",
            WorkspacePath = workspacePath,
        });

        Assert.True(JsonNode.DeepEquals(entries, ReadEntries()), ReadEntries().ToJsonString());
    }

    [Fact]
    public void Add_AppendsNewTemplate()
    {
        _templates.Add(new UserDateTemplateEntry { Path = @"C:\Templates\<b>C</b>.package.json", Name = "<b>C</b>" });

        Assert.Equal("<b>C</b>", _templates.Read()[^1].Name);
        Assert.Equal(7, ReadEntries().Count);
    }

    [Fact]
    public void Add_CreatesListInNewSettings()
    {
        File.Delete(Path.Combine(_folder.Path, "usersettings.json"));

        _templates.Add(new UserDateTemplateEntry { Path = @"C:\Templates\C.package.json", Name = "C" });

        Assert.Equal("C", Assert.Single(_templates.Read()).Name);
        // Nobody has asked the user about telemetry yet, and Bravo 1.x can't read null here.
        Assert.DoesNotContain("telemetryEnabled", _folder.ReadFile("usersettings.json"));
    }

    [Fact]
    public void Remove_ChangesNothingIfFileCannotBeOpened()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Linux doesn't lock an open file.");
        var id = _templates.Read()[0].Id;
        var path = Path.Combine(_folder.Path, "usersettings.json");

        using (File.Open(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            Assert.Equal("settings/read-failed", _templates.Remove(id).Error?.Code);
        }

        Assert.Equal(Settings, File.ReadAllText(path));
    }

    private JsonArray ReadEntries()
    {
        return _settingsFile.Read().Settings.DateTemplates!.AsArray();
    }
}
