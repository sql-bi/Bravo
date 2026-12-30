using System.IO;
using Dax.Metadata;
using Dax.Model.Extractor;
using Dax.Model.Extractor.Data;
using Dax.Vpax.Tools;
using Microsoft.AnalysisServices.Tabular;
using DaxModel = Dax.Metadata.Model;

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
        // This reads only the structure of the model.
        var daxModel = TomExtractor.GetDaxModel(database.Model, ExtractorName, ExtractorVersion);
        PopulateSizes(daxModel, database);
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

    /// <summary>
    /// Extracts the same content as <see cref="Extract"/> and adds the statistics. This reads every column, so it can
    /// take minutes.
    /// </summary>
    public static VpaxTools.VpaxContent ExtractWithStatistics(Database database)
    {
        var content = Extract(database);
        var daxModel = content.DaxModel;
        using var connection = new TomConnection(database.Server, database.Name);
        // Bravo 1.x adds the statistics with this method too. Its replacement opens its own connections, so canceling
        // the extraction wouldn't stop it. The method is obsolete because of the sizes in Direct Lake tables, which
        // PopulateSizes reads again below.
#pragma warning disable CS0618
        StatExtractor.UpdateStatisticsModel(
            daxModel,
            connection,
            analyzeDirectQuery: true,
            analyzeDirectLake: DirectLakeExtractionMode.Full);
#pragma warning restore CS0618
        // The engine loads a column of a Direct Lake table into memory when a query reads it, so the sizes were zero or
        // incomplete until now.
        if (daxModel.HasDirectLakePartitions())
        {
            PopulateSizes(daxModel, database);
        }

        return content;
    }

    private static void PopulateSizes(DaxModel daxModel, Database database)
    {
        using var connection = new TomConnection(database.Server, database.Name);
        DmvExtractor.PopulateFromDmv(
            daxModel,
            connection,
            database.Server.Name,
            database.Name,
            ExtractorName,
            ExtractorVersion);
    }
}
