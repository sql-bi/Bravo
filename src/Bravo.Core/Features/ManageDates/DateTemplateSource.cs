using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using Dax.Template;

namespace Bravo.Core.Features.ManageDates;

/// <summary>
/// Represents the source files of a new date template, which start as a copy of one of Bravo's own templates under a
/// new name.
/// </summary>
internal sealed class DateTemplateSource
{
    private static readonly JsonSerializerOptions s_serializerOptions = new()
    {
        // The author reads and edits these files, so "é" and "&" must stay as they are.
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        WriteIndented = true,
    };

    private readonly string _basePath;
    private readonly JsonObject _configuration;

    private DateTemplateSource(string basePath, JsonObject configuration)
    {
        _basePath = basePath;
        _configuration = configuration;
    }

    /// <summary>
    /// Gets the names of the files that the main file refers to.
    /// </summary>
    private IEnumerable<string> FileNames
    {
        get
        {
            var templates = _configuration["Templates"]!.AsArray().Select(entry => (string?)entry!["Template"]);
            var localizations = _configuration["LocalizationFiles"]!.AsArray().Select(fileName => (string?)fileName);

            // The holidays table has no file of its own.
            return templates.Concat(localizations).OfType<string>();
        }
    }

    /// <param name="basePath">The main file of the template to copy. The other files are in the same folder.</param>
    /// <param name="name">The name of the new template.</param>
    public static DateTemplateSource Create(string basePath, string name)
    {
        var configuration = ReadFile(basePath);
        configuration.Remove("Description");
        configuration.Insert(configuration.IndexOf("$schema") + 1, "Name", name);

        return new DateTemplateSource(basePath, configuration);
    }

    public void Save(string folder)
    {
        WriteFile(Path.Combine(folder, Path.GetFileName(_basePath)), _configuration);
        foreach (var fileName in FileNames)
        {
            File.Copy(GetBasePath(fileName), Path.Combine(folder, fileName));
        }
    }

    /// <summary>
    /// Saves a first package, so that the template can be used before the Visual Studio Code extension builds one. The
    /// library can save a package too, but it leaves out the translations.
    /// </summary>
    public void SavePackage(string path)
    {
        var package = new JsonObject
        {
            [Package.PACKAGE_CONFIG] = _configuration.DeepClone(),
        };
        foreach (var fileName in FileNames)
        {
            package[Path.GetFileNameWithoutExtension(fileName)] = ReadFile(GetBasePath(fileName));
        }

        WriteFile(path, package);
    }

    private static JsonObject ReadFile(string path)
    {
        return JsonNode.Parse(File.ReadAllText(path))!.AsObject();
    }

    private static void WriteFile(string path, JsonObject content)
    {
        File.WriteAllText(path, content.ToJsonString(s_serializerOptions));
    }

    private string GetBasePath(string fileName)
    {
        return Path.Combine(Path.GetDirectoryName(_basePath)!, fileName);
    }
}
