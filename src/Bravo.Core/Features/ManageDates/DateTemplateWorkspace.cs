using System;
using System.IO;
using System.Linq;
using Bravo.Core.Files;

namespace Bravo.Core.Features.ManageDates;

/// <summary>
/// Recognizes the folders of the date templates that users edit in Visual Studio Code. The source is in <c>src</c>, and
/// the editor's extension builds the package in <c>dist</c>.
/// </summary>
internal static class DateTemplateWorkspace
{
    /// <summary>
    /// Returns the folder of the workspace that a package belongs to, or <see langword="null"/> if the package is on
    /// its own.
    /// </summary>
    public static string? FindFolder(string packagePath)
    {
        // Don't compare the names. If the name of a template has a dot or a slash, Bravo 1.x gives different names to
        // the folder, the workspace file and the package.
        var folder = Path.GetDirectoryName(Path.GetDirectoryName(packagePath));
        if (folder is null || !Directory.Exists(Path.Combine(folder, "src")))
        {
            return null;
        }

        try
        {
            return Directory.EnumerateFiles(folder, $"*{FileType.CodeWorkspace.Extension}").Any() ? folder : null;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>
    /// Returns the path of the package in the folder of a workspace: the only one or, if there are more, the one with
    /// the name of the workspace.
    /// </summary>
    public static Result<string> FindPackage(string folder, string workspaceName)
    {
        var extension = FileType.DateTemplatePackage.Extension;
        var packageName = workspaceName + extension;
        var packageFolder = Path.Combine(folder, "dist");

        try
        {
            var packages = Directory.Exists(packageFolder)
                ? Directory.GetFiles(packageFolder, $"*{extension}")
                : [];
            if (packages.Length == 1)
            {
                return packages[0];
            }

            var package = packages.FirstOrDefault(
                path => Path.GetFileName(path).Equals(packageName, StringComparison.OrdinalIgnoreCase));

            return package is null ? ManageDatesErrors.WorkspacePackageNotFound(packageFolder) : package;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return ManageDatesErrors.TemplateNotReadable(exception);
        }
    }
}
