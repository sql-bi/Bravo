using System;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using Bravo.Core;
using Bravo.Core.Features.ManageDates;
using Bravo.Core.Policies;
using Bravo.Core.Settings;

namespace Bravo.Tests.Shared;

/// <summary>
/// Creates custom date templates from the ones that come with Bravo, as Bravo 1.x and the editor's extension do.
/// </summary>
internal static class SampleDateTemplate
{
    private static readonly string s_templatesFolder = Path.Combine(AppContext.BaseDirectory, "DateTemplates");

    /// <summary>
    /// Creates the services that provide the templates, with the user's list in a settings file.
    /// </summary>
    public static DateTemplateProvider CreateProvider(
        ApplicationPolicies? policies = null,
        DataFolder? dataFolder = null)
    {
        policies ??= ApplicationPolicies.None;
        // Never use the default folder, which contains the settings of whoever runs the tests.
        dataFolder ??= new DataFolder(Path.Combine(AppContext.BaseDirectory, "Data"));
        var settingsFile = new UserSettingsFile(dataFolder);

        return new DateTemplateProvider(
            policies,
            new CustomDateTemplateReader(new OrganizationDateTemplates(policies), new UserDateTemplates(settingsFile)),
            settingsFile);
    }

    /// <summary>
    /// Saves a package and returns its path.
    /// </summary>
    /// <param name="folder">The folder of the package, which is created if it doesn't exist.</param>
    /// <param name="name">The name of the template and of the file.</param>
    /// <param name="templateId">The template to start from.</param>
    /// <param name="configure">Changes the configuration of the template.</param>
    public static string SavePackage(
        string folder,
        string name,
        string templateId = "Config-01",
        Action<JsonObject>? configure = null)
    {
        var configuration = ReadFile($"{templateId}.template.json");
        configuration.Remove("$schema");
        configuration["Name"] = name;
        configure?.Invoke(configuration);

        var package = new JsonObject
        {
            ["Config"] = configuration,
        };
        var fileNames = configuration["Templates"]!.AsArray()
            .Select(entry => (string?)entry!["Template"])
            .Concat(configuration["LocalizationFiles"]!.AsArray().Select(file => (string?)file))
            .Where(fileName => !string.IsNullOrEmpty(fileName));
        foreach (var fileName in fileNames)
        {
            package[Path.GetFileNameWithoutExtension(fileName!)] = ReadFile(fileName!);
        }

        return SaveFile(folder, $"{name}.package.json", package.ToJsonString());
    }

    /// <summary>
    /// Saves a workspace for Visual Studio Code with its package, and returns the path of the package.
    /// </summary>
    public static string SaveWorkspace(
        string parentFolder,
        string folderName,
        string workspaceName,
        string? sourceName = null)
    {
        var folder = Path.Combine(parentFolder, folderName);
        var source = new JsonObject
        {
            ["Name"] = sourceName ?? workspaceName,
        };
        SaveFile(folder, $"{workspaceName}.code-workspace", """{ "folders": [{ "path": "." }] }""");
        SaveFile(Path.Combine(folder, "src"), "Config-01.template.json", source.ToJsonString());

        return SavePackage(Path.Combine(folder, "dist"), workspaceName);
    }

    public static string SaveFile(string folder, string name, string content)
    {
        Directory.CreateDirectory(folder);
        var path = Path.Combine(folder, name);
        File.WriteAllText(path, content);

        return path;
    }

    private static JsonObject ReadFile(string name)
    {
        return JsonNode.Parse(File.ReadAllText(Path.Combine(s_templatesFolder, name)))!.AsObject();
    }
}
