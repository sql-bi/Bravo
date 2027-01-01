namespace Bravo.Core.Features.ManageDates;

/// <summary>
/// Represents a template that the user can choose on the Manage Dates page.
/// </summary>
/// <param name="Configuration">The options to start from.</param>
/// <param name="TemplateId">The ID of the template, or <see langword="null"/> if Bravo no longer has it.</param>
/// <param name="Type">Who made the template, if it's in one of the lists of custom templates.</param>
internal sealed record DateTemplateChoice(
    DateConfiguration Configuration,
    string? TemplateId,
    DateTemplateType? Type = null)
{
    public DateTemplateChoice(DateTemplate template, DateTemplateType? type = null)
        : this(template.Configuration, template.Id, type)
    {
    }
}
