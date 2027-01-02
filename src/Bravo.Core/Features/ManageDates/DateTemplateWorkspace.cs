using System;
using System.IO;
using System.Linq;
using System.Net;
using Bravo.Core.Files;
using Dax.Template;

namespace Bravo.Core.Features.ManageDates;

/// <summary>
/// Represents the folder of a date template that its author edits in Visual Studio Code. The source is in <c>src</c>,
/// and the Visual Studio Code extension builds the package in <c>dist</c>.
/// </summary>
internal sealed class DateTemplateWorkspace(string folder)
{
    private const string ExtensionsContent = """
        {
          "recommendations": [
            "sqlbi.bravo-template-editor"
          ]
        }
        """;
    private const string GitIgnoreContent = """
        # Bravo workspace config file
        bravo-config.json

        """;
    private const string WorkspaceContent = """
        {
          "folders": [
            {
              "path": "."
            }
          ]
        }
        """;

    private readonly string _packageFolder = Path.Combine(folder, "dist");
    private readonly string _sourceFolder = Path.Combine(folder, "src");

    public string Folder { get; } = folder;

    private string Name => Path.GetFileName(Folder);

    /// <summary>
    /// Returns the workspace that a package belongs to, or <see langword="null"/> if the package is on its own.
    /// </summary>
    public static DateTemplateWorkspace? Find(string packagePath)
    {
        var folder = Path.GetDirectoryName(Path.GetDirectoryName(packagePath));
        if (folder is null)
        {
            return null;
        }

        // Don't compare the names. If the name of a template has a dot or a slash, Bravo 1.x gives different names to
        // the folder, the workspace file and the package.
        var workspace = new DateTemplateWorkspace(folder);
        try
        {
            return Package.FindTemplateFiles(workspace._sourceFolder).Any() && workspace.GetWorkspaceFiles().Length > 0
                ? workspace
                : null;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>
    /// Creates the workspace of a new template, which starts as a copy of one of Bravo's own. If this fails, it leaves
    /// no files behind.
    /// </summary>
    /// <param name="parentFolder">The folder to create the workspace in.</param>
    /// <param name="name">
    /// The name of the template. The extension names the package after it, so an underscore replaces each ampersand and
    /// each character that a file name can't have.
    /// </param>
    /// <param name="baseTemplate">The template to copy.</param>
    /// <param name="connection">The connection that the extension uses.</param>
    public static Result<DateTemplateWorkspace> Create(
        string parentFolder,
        string name,
        DateTemplate baseTemplate,
        TemplateEditorConnection connection)
    {
        // The extension would call the package of "R&D" R&amp;D.package.json, and Bravo 1.x can't open that file from
        // its list of templates.
        var validName = FileName.CreateForFolder(name.Trim()).Replace('&', '_');
        var workspace = new DateTemplateWorkspace(Path.Combine(parentFolder, validName));
        if (Path.Exists(workspace.Folder))
        {
            return ManageDatesErrors.WorkspaceAlreadyExists(workspace.Folder);
        }

        var hasFolder = false;
        try
        {
            CreateNewFolder(workspace.Folder);
            hasFolder = true;
            workspace.WriteFiles(baseTemplate.CreateSource(validName), connection);

            return workspace;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            if (hasFolder)
            {
                workspace.TryDelete();
            }

            return ManageDatesErrors.WorkspaceNotWritable(exception);
        }
    }

    /// <summary>
    /// Returns the path of the package. If there are several, prefers the one that the extension builds from the
    /// source, and then the one with the name of the <c>.code-workspace</c> file.
    /// </summary>
    public Result<string> FindPackage()
    {
        try
        {
            var packages = Directory.Exists(_packageFolder)
                ? Directory.GetFiles(_packageFolder, $"*{FileType.DateTemplatePackage.Extension}")
                : [];
            if (packages.Length == 1)
            {
                return packages[0];
            }

            var package = FindBuiltPackage();
            if (package is null && FindWorkspaceFile() is { } workspaceFile)
            {
                var workspaceName = Path.GetFileNameWithoutExtension(workspaceFile);
                package = FindFile(packages, workspaceName + FileType.DateTemplatePackage.Extension);
            }

            return package is null ? ManageDatesErrors.WorkspacePackageNotFound(_packageFolder) : package;
        }
        catch (DirectoryNotFoundException)
        {
            return ManageDatesErrors.TemplateFileNotFound;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return ManageDatesErrors.TemplateNotReadable(exception);
        }
    }

    /// <summary>
    /// Returns the path of the package that has taken the place of the given one, or <see langword="null"/> if there's
    /// none. The extension names a package after its template, so when the author renames the template, the extension
    /// builds a second package and leaves the first one as it was.
    /// </summary>
    public string? FindSuccessor(string packagePath)
    {
        // Only the package that Bravo created with the workspace has a successor. The author has chosen the name of any
        // other one, such as an approved copy, so it must stay in use. Bravo 1.x drops the part after the last dot.
        string[] firstNames =
            [GetPackageFileName(Name), Path.ChangeExtension(Name, FileType.DateTemplatePackage.Extension)];
        var isFirstPackage = firstNames.Any(
            name => Path.Combine(_packageFolder, name).Equals(packagePath, StringComparison.OrdinalIgnoreCase));

        return isFirstPackage ? FindBuiltPackage() : null;
    }

    /// <summary>
    /// Returns the name of the template in the source, or <see langword="null"/> if Bravo can't read the source.
    /// </summary>
    public string? ReadTemplateName()
    {
        try
        {
            var path = Package.FindTemplateFiles(_sourceFolder).FirstOrDefault();

            return path is null ? null : Package.LoadFromFile(path).Configuration.Name;
        }
        // The library doesn't document the exceptions that it throws.
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>
    /// Opens the workspace in the program that Windows associates with it, usually Visual Studio Code. It saves the
    /// connection first, because Bravo has a new address and a new key every time it starts.
    /// </summary>
    public Result OpenInEditor(IFileLauncher launcher, TemplateEditorConnection connection)
    {
        try
        {
            var path = FindWorkspaceFile();
            if (path is null)
            {
                return ManageDatesErrors.WorkspaceFileNotFound(Folder);
            }

            connection.Save(Folder);

            return launcher.LaunchFile(path);
        }
        catch (DirectoryNotFoundException)
        {
            return FileErrors.FolderNotFound;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return ManageDatesErrors.WorkspaceNotWritable(exception);
        }
    }

    private static void CreateNewFolder(string path)
    {
        // CreateDirectory succeeds if the folder is already there, but Move fails. So the folder is certainly a new
        // one, and Bravo can delete it if it can't write the files.
        var temporaryPath = $"{path}-{Path.GetRandomFileName()}";
        Directory.CreateDirectory(temporaryPath);
        try
        {
            Directory.Move(temporaryPath, path);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            Directory.Delete(temporaryPath);

            throw;
        }
    }

    private static string? FindFile(string[] paths, string fileName)
    {
        return paths.FirstOrDefault(
            path => Path.GetFileName(path).Equals(fileName, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// Returns the name that the extension gives to the package of a template.
    /// </summary>
    private static string GetPackageFileName(string templateName)
    {
        // The extension treats the name as HTML, so the package of "R&D" is "R&amp;D.package.json".
        var name = WebUtility.HtmlDecode(templateName)
            .Replace("&", "&amp;")
            .Replace("<", "&lt;")
            .Replace(">", "&gt;");

        return name + FileType.DateTemplatePackage.Extension;
    }

    /// <summary>
    /// Returns the path of the package that the extension builds from the source, or <see langword="null"/> if there's
    /// none.
    /// </summary>
    private string? FindBuiltPackage()
    {
        if (ReadTemplateName() is not { } templateName)
        {
            return null;
        }

        // Bravo 1.x leaves characters in the name that a file name can't have, and then the extension can't save the
        // package.
        var fileName = GetPackageFileName(templateName);
        var path = Path.Combine(_packageFolder, FileName.Create(fileName));

        return Path.GetFileName(path) == fileName && File.Exists(path) ? path : null;
    }

    private string? FindWorkspaceFile()
    {
        var paths = GetWorkspaceFiles();

        return paths.Length == 1
            ? paths[0]
            : FindFile(paths, Name + FileType.CodeWorkspace.Extension);
    }

    private string[] GetWorkspaceFiles()
    {
        return Directory.GetFiles(Folder, $"*{FileType.CodeWorkspace.Extension}");
    }

    private void TryDelete()
    {
        try
        {
            Directory.Delete(Folder, recursive: true);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // The caller reports the error that made the creation fail, which is more useful than this one.
        }
    }

    private void WriteFiles(DateTemplateSource source, TemplateEditorConnection connection)
    {
        Directory.CreateDirectory(_sourceFolder);
        source.Save(_sourceFolder);

        Directory.CreateDirectory(_packageFolder);
        source.SavePackage(Path.Combine(_packageFolder, GetPackageFileName(Name)));

        var settingsFolder = Path.Combine(Folder, ".vscode");
        Directory.CreateDirectory(settingsFolder);
        File.WriteAllText(Path.Combine(settingsFolder, "extensions.json"), ExtensionsContent);

        File.WriteAllText(Path.Combine(Folder, Name + FileType.CodeWorkspace.Extension), WorkspaceContent);
        File.WriteAllText(Path.Combine(Folder, ".gitignore"), GitIgnoreContent);
        connection.Save(Folder);
    }
}
