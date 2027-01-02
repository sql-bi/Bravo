using System;

namespace Bravo.Core.Features.ManageDates;

internal static class ManageDatesErrors
{
    /// <summary>
    /// Gets the error for tables that Manage Dates can't create because of their names.
    /// </summary>
    public static Error TableNameNotAvailable { get; } =
        new("manage-dates/table-name-not-available", "Bravo can't create tables with the chosen names.");

    /// <summary>
    /// Gets the error for a template in the user's list whose file is gone.
    /// </summary>
    public static Error TemplateFileNotFound { get; } =
        new("manage-dates/template-file-not-found", "The file of the date template no longer exists.");

    /// <summary>
    /// Creates the error for a model whose stored options aren't valid, for example because somebody edited them.
    /// </summary>
    public static Error ConfigurationNotReadable(Exception exception)
    {
        return new(
            "manage-dates/configuration-not-readable",
            "Bravo can't read the Manage Dates options that the model stores.",
            exception);
    }

    public static Error OrganizationTemplatesNotReadable(Exception exception)
    {
        return new(
            "manage-dates/organization-templates-not-readable",
            "Bravo can't read the folder of the organization's date templates.",
            exception);
    }

    public static Error TemplateFailed(Exception exception)
    {
        return new("manage-dates/template-failed", "Bravo can't apply the date template.", exception);
    }

    /// <summary>
    /// Creates the error for a report whose template has moved, when several templates in the lists have its name.
    /// </summary>
    public static Error TemplateNameNotUnique(string name)
    {
        return new("manage-dates/template-name-not-unique", "Several date templates have the same name.")
        {
            Detail = $"Template: {name}",
        };
    }

    /// <summary>
    /// Creates the error for a template that is neither at its path nor in the lists.
    /// </summary>
    public static Error TemplateNotFound(string? name)
    {
        return new("manage-dates/template-not-found", "Bravo can't find the date template.")
        {
            Detail = name is null ? null : $"Template: {name}",
        };
    }

    /// <summary>
    /// Creates the error for a file that isn't a date template, is damaged or can't be opened.
    /// </summary>
    public static Error TemplateNotReadable(Exception exception)
    {
        return new("manage-dates/template-not-readable", "Bravo can't read the date template.", exception);
    }

    public static Error WorkspaceAlreadyExists(string folder)
    {
        return new("manage-dates/workspace-already-exists", "A file or folder with this name already exists.")
        {
            Detail = folder,
        };
    }

    /// <summary>
    /// Creates the error for a workspace that has no <c>.code-workspace</c> file, or has several and none of them is
    /// named after the folder.
    /// </summary>
    public static Error WorkspaceFileNotFound(string folder)
    {
        return new("manage-dates/workspace-file-not-found", "Bravo can't tell which file opens the workspace.")
        {
            Detail = folder,
        };
    }

    /// <summary>
    /// Creates the error for a workspace that has no package, or has several and Bravo can't tell which one to use.
    /// </summary>
    public static Error WorkspacePackageNotFound(string folder)
    {
        return new("manage-dates/workspace-package-not-found", "Bravo can't tell which package the workspace builds.")
        {
            Detail = folder,
        };
    }

    public static Error WorkspaceNotWritable(Exception exception)
    {
        return new("manage-dates/workspace-not-writable", "Bravo can't write the workspace files.", exception);
    }
}
