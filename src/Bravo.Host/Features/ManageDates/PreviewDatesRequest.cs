using Bravo.Core;
using Bravo.Core.Features.ManageDates;

namespace Bravo.Host.Features.ManageDates;

/// <summary>
/// Represents a template and the options to apply it with. The template has no ID if it doesn't come with Bravo.
/// </summary>
internal sealed record PreviewDatesRequest(DateOptionsInfo Options, string? TemplateId = null)
{
    public Result<DateTablesUpdate> CreateUpdate(DateTemplates templates)
    {
        if (templates.Find(TemplateId) is not { } template)
        {
            return ManageDatesErrors.TemplateNotAvailable;
        }

        return new DateTablesUpdate(template, Options.ToDateConfiguration(template));
    }
}
