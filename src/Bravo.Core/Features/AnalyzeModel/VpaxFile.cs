using System;
using System.IO;
using System.Xml;
using Bravo.Core.Features.AnalyzeModel.DataModel;
using Dax.Vpax.Tools;

namespace Bravo.Core.Features.AnalyzeModel;

internal static class VpaxFile
{
    public static Model Read(Stream stream)
    {
        var daxModel = ReadDaxModel(stream);

        return new Model(daxModel);
    }

    /// <summary>
    /// Reads only the VertiPaq Analyzer model. The file also holds the model's Tabular database, which Analyze Model
    /// doesn't need and which would load more of the Analysis Services libraries.
    /// </summary>
    private static Dax.Metadata.Model ReadDaxModel(Stream stream)
    {
        try
        {
            var content = VpaxTools.ImportVpax(stream, importDatabase: false);

            return content.DaxModel ?? throw new AnalyzeModelException(
                AnalyzeModelError.InvalidVpaxFile,
                "The file doesn't contain a VertiPaq Analyzer model.");
        }
        // Dax.Vpax throws these when the package, its list of parts or the model in it is damaged.
        catch (Exception exception)
            when (exception is FileFormatException or XmlException or Newtonsoft.Json.JsonException)
        {
            throw new AnalyzeModelException(
                AnalyzeModelError.InvalidVpaxFile,
                "The file isn't a valid VPAX file.",
                exception);
        }
    }
}
