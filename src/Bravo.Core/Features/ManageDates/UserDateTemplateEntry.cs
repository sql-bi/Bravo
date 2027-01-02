using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Text.Json.Serialization;
using Bravo.Core.Files;
using IOPath = System.IO.Path;

namespace Bravo.Core.Features.ManageDates;

/// <summary>
/// Represents an entry in the user's list of date templates. The settings files of Bravo 1.x already contain such
/// entries, so never change the names of the properties.
/// </summary>
internal sealed record UserDateTemplateEntry
{
    public DateTemplateType Type { get; init; }

    /// <summary>
    /// Gets the path of the package, or <see langword="null"/> for a workspace that had no package when the user added
    /// it.
    /// </summary>
    public string? Path { get; init; }

    /// <summary>
    /// Gets the name that the template had when the user added it.
    /// </summary>
    public string? Name { get; init; }

    public string? WorkspacePath { get; init; }

    /// <summary>
    /// Gets the name of the workspace's folder. Only Bravo 1.x reads this, <see cref="HasWorkspace"/> and
    /// <see cref="HasPackage"/>.
    /// </summary>
    public string? WorkspaceName => IOPath.GetFileName(WorkspacePath);

    public bool HasWorkspace => WorkspacePath is not null;

    public bool HasPackage => Path is not null;

    /// <summary>
    /// Gets the ID of the template. Entries for the same file have the same ID.
    /// </summary>
    [JsonIgnore]
    public string Id => DateTemplate.CreateId(Path ?? WorkspacePath ?? Name ?? "");

    /// <summary>
    /// Gets the name to display if the file can't be read. Bravo 1.x saved the names as HTML, such as
    /// <c>R&amp;amp;D</c>.
    /// </summary>
    [JsonIgnore]
    public string? DisplayName => WebUtility.HtmlDecode(Name);

    /// <summary>
    /// Creates an entry from the package or the <c>.code-workspace</c> file that the user picked. Returns an error if
    /// it isn't a template.
    /// </summary>
    public static Result<UserDateTemplateEntry> Create(string pickedPath)
    {
        return FileType.CodeWorkspace.Matches(pickedPath)
            ? CreateFromWorkspace(new DateTemplateWorkspace(IOPath.GetDirectoryName(pickedPath)!))
            : CreateFromPackage(pickedPath);
    }

    /// <summary>
    /// Creates the workspace of a new template, and returns the entry for it.
    /// </summary>
    public static Result<UserDateTemplateEntry> CreateWithWorkspace(
        string parentFolder,
        string name,
        DateTemplate baseTemplate,
        TemplateEditorConnection connection)
    {
        var workspace = DateTemplateWorkspace.Create(parentFolder, name, baseTemplate, connection);

        return workspace.IsSuccess ? CreateFromWorkspace(workspace.Value) : workspace.Error;
    }

    /// <summary>
    /// Determines whether two entries are for the same template. An entry that has only a workspace is the same as any
    /// other entry for that workspace.
    /// </summary>
    public bool HasSameTemplate(UserDateTemplateEntry other)
    {
        var hasOnlyWorkspace = Path is null || other.Path is null;

        return Id == other.Id
            || (hasOnlyWorkspace && WorkspacePath is not null
                && WorkspacePath.Equals(other.WorkspacePath, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// Returns the path of the package to use, which isn't always <see cref="Path"/>. If the author has renamed the
    /// template in its workspace, this is the package with the new name.
    /// </summary>
    /// <param name="workspace">The result of <see cref="FindWorkspace"/>.</param>
    /// <param name="entries">All the entries of the user's list.</param>
    public Result<string> FindPackage(
        DateTemplateWorkspace? workspace,
        IReadOnlyList<UserDateTemplateEntry> entries)
    {
        if (Path is null)
        {
            return workspace?.FindPackage() ?? ManageDatesErrors.TemplateFileNotFound;
        }

        // A user who has added several packages from the same folder wants to use each of them.
        var folder = IOPath.GetDirectoryName(Path);
        var hasOtherPackages = entries.Any(entry => entry.Id != Id
            && string.Equals(IOPath.GetDirectoryName(entry.Path), folder, StringComparison.OrdinalIgnoreCase));

        return hasOtherPackages ? Path : workspace?.FindSuccessor(Path) ?? Path;
    }

    /// <summary>
    /// Returns the workspace to edit the template in, or <see langword="null"/> if there's none.
    /// </summary>
    public DateTemplateWorkspace? FindWorkspace()
    {
        if (Path is not null)
        {
            return DateTemplateWorkspace.Find(Path);
        }

        return WorkspacePath is null ? null : new DateTemplateWorkspace(WorkspacePath);
    }

    /// <summary>
    /// Shows the user the folder of the workspace or, without a workspace, the one of the package.
    /// </summary>
    public Result OpenFolder(IFileLauncher launcher)
    {
        var folder = FindWorkspace()?.Folder ?? IOPath.GetDirectoryName(Path);

        return folder is null ? ManageDatesErrors.TemplateFileNotFound : launcher.LaunchFolder(folder);
    }

    /// <summary>
    /// Lets the user edit the template in Visual Studio Code.
    /// </summary>
    public Result OpenWorkspace(IFileLauncher launcher, TemplateEditorConnection connection)
    {
        return FindWorkspace()?.OpenInEditor(launcher, connection) ?? FileErrors.FolderNotFound;
    }

    private static Result<UserDateTemplateEntry> CreateFromPackage(string path)
    {
        var template = DateTemplate.LoadPackage(path);
        if (!template.IsSuccess)
        {
            return template.Error;
        }

        return new UserDateTemplateEntry
        {
            Path = path,
            Name = template.Value.Configuration.Name,
            WorkspacePath = DateTemplateWorkspace.Find(path)?.Folder,
        };
    }

    /// <summary>
    /// Creates an entry for a workspace. If the package is missing, the entry has only the workspace. The user can
    /// still open it in Visual Studio Code, where the extension builds the package.
    /// </summary>
    private static Result<UserDateTemplateEntry> CreateFromWorkspace(DateTemplateWorkspace workspace)
    {
        var path = workspace.FindPackage();
        if (path.IsSuccess)
        {
            return CreateFromPackage(path.Value);
        }

        if (workspace.ReadTemplateName() is not { } name)
        {
            return path.Error;
        }

        return new UserDateTemplateEntry
        {
            Name = name,
            WorkspacePath = workspace.Folder,
        };
    }
}
