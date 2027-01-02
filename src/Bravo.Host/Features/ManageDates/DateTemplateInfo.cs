using Bravo.Core.Features.ManageDates;

namespace Bravo.Host.Features.ManageDates;

/// <summary>
/// Represents a template that comes with Bravo.
/// </summary>
internal sealed record DateTemplateInfo(string Id, string? Name)
{
    public DateTemplateInfo(DateTemplate template)
        : this(template.Id, template.Configuration.Name)
    {
    }
}
