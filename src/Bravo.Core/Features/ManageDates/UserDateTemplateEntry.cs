using System;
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
    /// Gets the path of the package. Bravo 1.x left it out for a workspace whose package didn't exist yet.
    /// </summary>
    public string? Path { get; init; }

    /// <summary>
    /// Gets the name that the template had when the user added it.
    /// </summary>
    public string? Name { get; init; }

    public string? WorkspacePath { get; init; }

    public string? WorkspaceName { get; init; }

    /// <summary>
    /// Gets a value indicating whether the template had a workspace when the user added it. Only Bravo 1.x reads this
    /// and <see cref="HasPackage"/>.
    /// </summary>
    public bool HasWorkspace { get; init; }

    public bool HasPackage { get; init; }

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
        var path = FileType.CodeWorkspace.Matches(pickedPath)
            ? DateTemplateWorkspace.FindPackage(
                IOPath.GetDirectoryName(pickedPath)!,
                IOPath.GetFileNameWithoutExtension(pickedPath))
            : pickedPath;
        if (!path.IsSuccess)
        {
            return path.Error;
        }

        var template = DateTemplate.LoadPackage(path.Value);
        if (!template.IsSuccess)
        {
            return template.Error;
        }

        var workspacePath = DateTemplateWorkspace.FindFolder(path.Value);

        return new UserDateTemplateEntry
        {
            Type = DateTemplateType.User,
            Path = path.Value,
            Name = template.Value.Configuration.Name,
            WorkspacePath = workspacePath,
            WorkspaceName = IOPath.GetFileName(workspacePath),
            HasWorkspace = workspacePath is not null,
            HasPackage = true,
        };
    }

    /// <summary>
    /// Determines whether two entries are for the same template. In Bravo 1.x, one of them can have only the workspace.
    /// </summary>
    public bool HasSameTemplate(UserDateTemplateEntry other)
    {
        return Id == other.Id
            || (Path is null && WorkspacePath is not null
                && WorkspacePath.Equals(other.WorkspacePath, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// Returns the path of the package. An entry without one has only a workspace, which may have a package by now.
    /// </summary>
    public Result<string> FindPackage()
    {
        if (Path is not null)
        {
            return Path;
        }

        return WorkspacePath is null
            ? ManageDatesErrors.TemplateFileNotFound
            : DateTemplateWorkspace.FindPackage(WorkspacePath, WorkspaceName ?? IOPath.GetFileName(WorkspacePath));
    }

    /// <summary>
    /// Shows the user the folder of the workspace or, without a workspace, the one of the package.
    /// </summary>
    public Result OpenFolder(IFileLauncher launcher)
    {
        var folder = Path is null
            ? WorkspacePath
            : DateTemplateWorkspace.FindFolder(Path) ?? IOPath.GetDirectoryName(Path);

        return folder is null ? ManageDatesErrors.TemplateFileNotFound : launcher.LaunchFolder(folder);
    }
}
