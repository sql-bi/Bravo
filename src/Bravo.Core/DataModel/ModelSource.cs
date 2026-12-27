using Microsoft.AnalysisServices.Tabular;

namespace Bravo.Core.DataModel;

/// <summary>
/// Represents the server and the database that a model comes from, for the statistics of the DAX Formatter service. A
/// VPAX file gives only the names and the compatibility level, as in Bravo 1.x.
/// </summary>
internal sealed record ModelSource(
    int CompatibilityLevel,
    string? ServerName = null,
    string? ServerVersion = null,
    string? ServerEdition = null,
    string? ServerMode = null,
    string? ServerLocation = null,
    string? DatabaseName = null)
{
    internal ModelSource(Dax.Metadata.Model daxModel, Server? server)
        : this(
            daxModel.CompatibilityLevel,
            daxModel.ServerName?.Name,
            server?.Version,
            server?.Edition.ToString(),
            server?.ServerMode.ToString(),
            server?.ServerLocation.ToString(),
            daxModel.ModelName?.Name)
    {
    }
}
