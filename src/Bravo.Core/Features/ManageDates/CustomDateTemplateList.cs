using System.Collections.Generic;
using System.Linq;

namespace Bravo.Core.Features.ManageDates;

/// <summary>
/// Represents the custom date templates. The ones whose files Bravo is still reading have no result yet.
/// </summary>
/// <param name="Templates">The organization's templates, and then the user's.</param>
/// <param name="IsComplete">
/// Indicates whether Bravo has read everything. Otherwise, a folder or a file is taking a long time, usually because
/// it's on the network.
/// </param>
/// <param name="OrganizationError">The reason why the organization's folder can't be read, if any.</param>
internal sealed record CustomDateTemplateList(
    IReadOnlyList<CustomDateTemplate> Templates,
    bool IsComplete,
    Error? OrganizationError)
{
    /// <summary>
    /// Finds the template of a report by its name, as <see cref="CustomDateTemplateReader.FindByNameAsync"/> does, but
    /// only among the templates that have been read.
    /// </summary>
    public Result<DateTemplate>? FindByName(string? name)
    {
        return FindByName(DateTemplateType.User) ?? FindByName(DateTemplateType.Organization);

        Result<DateTemplate>? FindByName(DateTemplateType type)
        {
            return CustomDateTemplate.FindByName(Templates.Where(template => template.Type == type), name);
        }
    }
}
