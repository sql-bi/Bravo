using System.Linq;
using Bravo.Core.Features.ManageDates;
using Bravo.Host.Diagnostics;
using Microsoft.AspNetCore.Mvc;

namespace Bravo.Host.Features.ManageDates;

/// <summary>
/// Represents the custom templates in the options.
/// </summary>
/// <param name="Templates">The organization's templates, and then the user's.</param>
/// <param name="IsComplete">Indicates whether Bravo has read all of them.</param>
/// <param name="OrganizationProblem">The reason why the organization's folder can't be read, if any.</param>
internal sealed record CustomDateTemplatesResponse(
    CustomDateTemplateInfo[] Templates,
    bool IsComplete,
    ProblemDetails? OrganizationProblem)
{
    public CustomDateTemplatesResponse(CustomDateTemplateList list)
        : this(
            [.. list.Templates.Select(template => new CustomDateTemplateInfo(template))],
            list.IsComplete,
            list.OrganizationError?.ToProblemDetails())
    {
    }
}
