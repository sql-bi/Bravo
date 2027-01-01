using Bravo.Core.Features.ManageDates;
using Bravo.Host.Diagnostics;
using Microsoft.AspNetCore.Mvc;

namespace Bravo.Host.Features.ManageDates;

/// <summary>
/// Represents a custom template in the options. The paths are only for display, because the page identifies a template
/// by its ID.
/// </summary>
/// <param name="Id">The ID of the template.</param>
/// <param name="Type">Who made the template.</param>
/// <param name="Name">The name of the template, if it has one.</param>
/// <param name="Path">The path of the package, if there is one.</param>
/// <param name="WorkspacePath">The folder to edit the template in, if there is one.</param>
/// <param name="Problem">The reason why Bravo can't use the template, if any.</param>
internal sealed record CustomDateTemplateInfo(
    string Id,
    DateTemplateType Type,
    string? Name,
    string? Path,
    string? WorkspacePath,
    ProblemDetails? Problem)
{
    public CustomDateTemplateInfo(CustomDateTemplate template)
        : this(
            template.Id,
            template.Type,
            template.Name,
            template.Path,
            template.WorkspacePath,
            template.Template?.Error?.ToProblemDetails())
    {
    }
}
