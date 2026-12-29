using Bravo.Core.Features.ManageDates;

namespace Bravo.Host.Features.ManageDates;

/// <summary>
/// Represents a template and the options to start from.
/// </summary>
/// <param name="Options">The options to start from.</param>
/// <param name="IsCurrent">Indicates whether these are the options that were last applied to the model.</param>
/// <param name="HolidaysAvailable">Indicates whether the template can add holidays.</param>
/// <param name="TimeIntelligenceAvailable">Indicates whether the template can add time intelligence.</param>
/// <param name="TemplateId">The ID of the template, if it comes with Bravo.</param>
/// <param name="Name">The name of the template. The page translates the ones that come with Bravo.</param>
internal sealed record DateConfigurationInfo(
    DateOptionsInfo Options,
    bool IsCurrent,
    bool HolidaysAvailable,
    bool TimeIntelligenceAvailable,
    string? TemplateId,
    string? Name)
{
    public DateConfigurationInfo(DateConfiguration configuration, DateTemplate? template)
        : this(
            new DateOptionsInfo(configuration),
            configuration.IsCurrent,
            configuration.HolidaysAvailable,
            configuration.TimeIntelligenceAvailable,
            template?.Id,
            configuration.Name)
    {
    }
}
