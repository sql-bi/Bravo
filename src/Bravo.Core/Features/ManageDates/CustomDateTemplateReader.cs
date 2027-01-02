using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Bravo.Core.Threading;

namespace Bravo.Core.Features.ManageDates;

/// <summary>
/// Reads the date templates of the organization and of the user. The organization's folder and each of the user's
/// files are read separately, so a server that doesn't answer doesn't hold up the rest.
/// </summary>
internal sealed class CustomDateTemplateReader(
    OrganizationDateTemplates organizationTemplates,
    UserDateTemplates userTemplates)
{
    private readonly OrganizationDateTemplates _organizationTemplates = organizationTemplates;
    private readonly UserDateTemplates _userTemplates = userTemplates;

    /// <summary>
    /// Finds the template of a report by its name, if the template's file has moved or is on somebody else's computer.
    /// The user's templates come first. The organization's are read only if the user has none with that name, because
    /// the server may not answer.
    /// </summary>
    public async Task<Result<DateTemplate>> FindByNameAsync(string? name, CancellationToken cancellationToken)
    {
        var entries = _userTemplates.Read();
        var templates = await Task
            .WhenAll(entries.Select(entry => LoadAsync(entry, entries)))
            .WaitAsync(cancellationToken);
        if (CustomDateTemplate.FindByName(templates, name) is { } template)
        {
            return template;
        }

        // The author may have renamed the template since the report was made. The old package still has the old name.
        var oldEntries = entries.Where(
            entry => entry.Path is not null && templates.All(template => template.Path != entry.Path));
        var oldTemplates = await Task
            .WhenAll(oldEntries.Select(LoadOldPackageAsync))
            .WaitAsync(cancellationToken);
        if (CustomDateTemplate.FindByName(oldTemplates, name) is { } oldTemplate)
        {
            return oldTemplate;
        }

        var organizationTemplates = await Task.RunBlocking(_organizationTemplates.Read).WaitAsync(cancellationToken);

        return CustomDateTemplate.FindByName(organizationTemplates.IsSuccess ? organizationTemplates.Value : [], name)
            ?? ManageDatesErrors.TemplateNotFound(name);
    }

    /// <summary>
    /// Reads the templates again. Returns when all of them have been read or the time is up.
    /// </summary>
    public async Task<CustomDateTemplateList> ReadAsync(TimeSpan timeout, CancellationToken cancellationToken)
    {
        var entries = _userTemplates.Read();
        var organization = Task.RunBlocking(_organizationTemplates.Read);
        var user = entries.Select(entry => LoadAsync(entry, entries)).ToArray();

        var isComplete = await Task.WhenAll([organization, .. user]).TryWaitAsync(timeout, cancellationToken);

        var organizationResult = organization.IsCompleted ? await organization : Array.Empty<CustomDateTemplate>();
        var organizationItems = organizationResult.IsSuccess ? organizationResult.Value : [];
        var userItems = entries.Zip(user, (entry, task) =>
            task.IsCompleted ? task.Result : CustomDateTemplate.CreateUnread(entry));

        return new CustomDateTemplateList(
            [.. organizationItems, .. userItems],
            isComplete,
            organizationResult.Error);
    }

    private static Task<CustomDateTemplate> LoadAsync(
        UserDateTemplateEntry entry,
        IReadOnlyList<UserDateTemplateEntry> entries)
    {
        return Task.RunBlocking(() => CustomDateTemplate.Load(entry, entries));
    }

    private static Task<CustomDateTemplate> LoadOldPackageAsync(UserDateTemplateEntry entry)
    {
        return Task.RunBlocking(() => CustomDateTemplate.LoadPackage(entry, entry.Path!));
    }
}
