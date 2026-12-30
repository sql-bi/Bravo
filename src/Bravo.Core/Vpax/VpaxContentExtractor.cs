using System.IO;
using Dax.Model.Extractor;
using Dax.Model.Extractor.Data;
using Dax.Vpax.Tools;
using Microsoft.AnalysisServices.Tabular;

namespace Bravo.Core.Vpax;

/// <summary>
/// Extracts the content for a VPAX file from a database on a connected server.
/// </summary>
internal static class VpaxContentExtractor
{
    // A VPAX file records the application that extracted its model.
    private const string ExtractorName = "Bravo";
    private const string ExtractorVersion = ThisAssembly.NuGetPackageVersion;

    /// <summary>
    /// Extracts the VertiPaq Analyzer model of a database, without the statistics that come from querying the data.
    /// </summary>
    public static VpaxTools.VpaxContent Extract(Database database)
    {
        // The first call reads the structure of the model, and the second one adds the sizes and the cardinalities.
        var daxModel = TomExtractor.GetDaxModel(database.Model, ExtractorName, ExtractorVersion);
        using var connection = new TomConnection(database.Server, database.Name);
        DmvExtractor.PopulateFromDmv(
            daxModel,
            connection,
            database.Server.Name,
            database.Name,
            ExtractorName,
            ExtractorVersion);
        // The library can't read the compatibility level if the database name has an apostrophe. It doesn't report the
        // failure and skips everything that depends on the level, so every column would seem unreferenced.
        if (daxModel.CompatibilityLevel == 0)
        {
            throw new InvalidDataException($"The compatibility level of the database '{database.Name}' can't be read.");
        }

        return new VpaxTools.VpaxContent
        {
            DaxModel = daxModel,
            TomDatabase = database,
        };
    }
}
