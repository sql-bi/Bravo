using System.Linq;
using Bravo.Core.Features.ManageDates;
using Bravo.Host.Diagnostics;
using Microsoft.AspNetCore.Mvc;

namespace Bravo.Host.Features.ManageDates;

/// <summary>
/// Represents the templates that the user can choose for a report.
/// </summary>
/// <param name="Configurations">The templates, each with the options to start from.</param>
/// <param name="IsComplete">Indicates whether Bravo has read all the custom templates.</param>
/// <param name="OrganizationProblem">The reason why the organization's folder can't be read, if any.</param>
internal sealed record DateConfigurationsResponse(
    DateConfigurationInfo[] Configurations,
    bool IsComplete,
    ProblemDetails? OrganizationProblem)
{
    public DateConfigurationsResponse(DateTemplateChoices choices)
        : this(
            [.. choices.Items.Select(choice => new DateConfigurationInfo(choice))],
            choices.IsComplete,
            choices.OrganizationError?.ToProblemDetails())
    {
    }
}
