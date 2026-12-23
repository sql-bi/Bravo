using System;
using System.IO;
using System.Xml;
using Bravo.Core.Features.AnalyzeModel.DataModel;
using Dax.Vpax.Tools;

namespace Bravo.Core.Features.AnalyzeModel;

internal static class VpaxFile
{
    public static Result<Model, AnalyzeModelException> Read(Stream stream)
    {
        // A constructor can't return a result, so the constructors of the data model throw this exception instead.
        try
        {
            var daxModel = ReadDaxModel(stream);

            return new Model(daxModel);
        }
        catch (AnalyzeModelException exception)
        {
            return exception;
        }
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

            return content.DaxModel
                ?? throw AnalyzeModelException.InvalidVpaxFile("The file doesn't contain a VertiPaq Analyzer model.");
        }
        // Dax.Vpax throws these when the package, its list of parts, its compressed data or the model in it is damaged.
        // ArgumentException is for a part with an invalid name, and for a file shorter than 22 bytes, the smallest that
        // a ZIP file can be: the ZIP reader then seeks to a negative position, which the stream of an uploaded file
        // refuses.
        catch (Exception exception) when (exception is ArgumentException
            or FileFormatException
            or InvalidDataException
            or Newtonsoft.Json.JsonException
            or XmlException)
        {
            throw AnalyzeModelException.InvalidVpaxFile("The file isn't a valid VPAX file.", exception);
        }
    }
}
