using System;
using System.Collections.Generic;
using System.Linq;

namespace Bravo.Core.Features.ManageDates;

/// <summary>
/// Represents a date template that a user or an organization made, whether or not Bravo can use it.
/// </summary>
/// <param name="Id">The ID of the template, which the page uses instead of the path.</param>
/// <param name="Type">Who made the template.</param>
/// <param name="Name">The name to display, or <see langword="null"/> if there's none.</param>
/// <param name="Path">The path of the package, or <see langword="null"/> if Bravo doesn't know it.</param>
/// <param name="WorkspacePath">The folder to edit the template in, if any.</param>
/// <param name="Template">
/// The template, or the reason why Bravo can't use it. It's <see langword="null"/> while Bravo is still reading the
/// file.
/// </param>
internal sealed record CustomDateTemplate(
    string Id,
    DateTemplateType Type,
    string? Name,
    string? Path,
    string? WorkspacePath,
    Result<DateTemplate>? Template)
{
    /// <summary>
    /// Returns the template with the given name, or <see langword="null"/> if there's none. Returns an error if the
    /// template can't be read, or if several have that name.
    /// </summary>
    public static Result<DateTemplate>? FindByName(IEnumerable<CustomDateTemplate> templates, string? name)
    {
        // The user may have added a template again after moving it, and the entry for the old file is still there. An
        // entry can also have only a workspace, with no package yet or with one that another entry has too.
        var candidates = templates
            .Where(template => template.Name == name)
            .Where(template => template.Path is not null)
            .Where(template => template.Template?.Error != ManageDatesErrors.TemplateFileNotFound)
            .DistinctBy(template => template.Path, StringComparer.OrdinalIgnoreCase)
            .Take(2)
            .ToArray();

        return candidates switch
        {
            [] => null,
            [var candidate] => candidate.Template,
            _ => ManageDatesErrors.TemplateNameNotUnique(name!),
        };
    }

    public static CustomDateTemplate LoadFromOrganization(string path)
    {
        var template = DateTemplate.LoadPackage(path);
        var fileName = System.IO.Path.GetFileName(path);

        return new CustomDateTemplate(
            DateTemplate.CreateId(path),
            DateTemplateType.Organization,
            template.IsSuccess ? template.Value.Configuration.Name : fileName,
            path,
            WorkspacePath: null,
            template);
    }

    /// <summary>
    /// Creates a template from an entry of the user's list, without reading its file.
    /// </summary>
    public static CustomDateTemplate CreateUnread(UserDateTemplateEntry entry)
    {
        return new CustomDateTemplate(
            entry.Id,
            DateTemplateType.User,
            entry.DisplayName,
            entry.Path,
            entry.WorkspacePath,
            Template: null);
    }

    /// <summary>
    /// Creates a template from an entry of the user's list.
    /// </summary>
    /// <param name="entry">The entry to read.</param>
    /// <param name="entries">All the entries of the list.</param>
    public static CustomDateTemplate Load(UserDateTemplateEntry entry, IReadOnlyList<UserDateTemplateEntry> entries)
    {
        var workspace = entry.FindWorkspace();
        var path = entry.FindPackage(workspace, entries);

        return LoadPackage(entry, path) with
        {
            WorkspacePath = workspace?.Folder,
        };
    }

    /// <summary>
    /// Creates a template from the package of an entry. Its name is the one in the file, because the author may have
    /// changed it since the user added the template.
    /// </summary>
    public static CustomDateTemplate LoadPackage(UserDateTemplateEntry entry, Result<string> path)
    {
        var unreadTemplate = CreateUnread(entry);
        if (!path.IsSuccess)
        {
            return unreadTemplate with
            {
                Template = path.Error,
            };
        }

        var template = DateTemplate.LoadPackage(path.Value);

        return unreadTemplate with
        {
            Name = template.IsSuccess ? template.Value.Configuration.Name : unreadTemplate.Name,
            Path = path.Value,
            Template = template,
        };
    }
}
