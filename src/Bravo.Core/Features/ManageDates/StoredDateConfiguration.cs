using System.Text.Json;
using Microsoft.AnalysisServices.Tabular;

namespace Bravo.Core.Features.ManageDates;

/// <summary>
/// Represents the options that were last applied to a model. The configuration is <see langword="null"/> if there are
/// none.
/// </summary>
internal sealed record StoredDateConfiguration(DateConfiguration? Configuration)
{
    /// <summary>
    /// Reads the options. Returns an error if they aren't valid, for example because somebody edited the model.
    /// </summary>
    public static Result<StoredDateConfiguration> Read(Model model)
    {
        try
        {
            return new StoredDateConfiguration(DateConfigurationProperty.Read(model));
        }
        catch (JsonException exception)
        {
            return ManageDatesErrors.ConfigurationNotReadable(exception);
        }
    }
}
