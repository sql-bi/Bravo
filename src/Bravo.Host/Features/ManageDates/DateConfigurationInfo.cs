using Bravo.Core.Features.ManageDates;

namespace Bravo.Host.Features.ManageDates;

/// <summary>
/// Represents a template and the options to start from.
/// </summary>
/// <param name="Options">The options to start from.</param>
/// <param name="IsCurrent">Indicates whether these are the options that were last applied to the model.</param>
/// <param name="HolidaysAvailable">Indicates whether the template can add holidays.</param>
/// <param name="TimeIntelligenceAvailable">Indicates whether the template can add time intelligence.</param>
/// <param name="IsCustom">Indicates whether the template is a user's or an organization's.</param>
/// <param name="TemplateId">The ID of the template, if Bravo has it.</param>
/// <param name="TemplateType">Who made the template, if it's in one of the lists of custom templates.</param>
/// <param name="Name">The name of the template. The page translates the ones that come with Bravo.</param>
internal sealed record DateConfigurationInfo(
    DateOptionsInfo Options,
    bool IsCurrent,
    bool HolidaysAvailable,
    bool TimeIntelligenceAvailable,
    bool IsCustom,
    string? TemplateId,
    DateTemplateType? TemplateType,
    string? Name)
{
    public DateConfigurationInfo(DateTemplateChoice choice)
        : this(
            new DateOptionsInfo(choice.Configuration),
            choice.Configuration.IsCurrent,
            choice.Configuration.HolidaysAvailable,
            choice.Configuration.TimeIntelligenceAvailable,
            choice.Configuration.IsCustom,
            choice.TemplateId,
            choice.Type,
            choice.Configuration.Name)
    {
    }
}
