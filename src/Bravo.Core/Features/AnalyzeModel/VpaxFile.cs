using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Xml;
using Bravo.Core.Features.AnalyzeModel.DataModel;
using Bravo.Core.Files;
using Dax.Vpax.Tools;

namespace Bravo.Core.Features.AnalyzeModel;

internal static class VpaxFile
{
    /// <summary>
    /// Gets the types of file that <see cref="Save"/> writes. The extension of the path decides which one.
    /// </summary>
    public static IReadOnlyList<FileType> FileTypes { get; } = [FileType.Vpax, FileType.ObfuscatedVpax];

    /// <summary>
    /// Reads the model in a VPAX file. An obfuscated file needs its dictionary to show the real names.
    /// </summary>
    public static Result<Model> Read(Stream stream, Stream? dictionary = null)
    {
        try
        {
            // Read only the VertiPaq Analyzer model. The file also holds the model's Tabular database, which Analyze
            // Model doesn't need and which would load more of the Analysis Services libraries.
            var content = VpaxTools.ImportVpax(stream, importDatabase: false);
            var daxModel = content.DaxModel
                ?? throw new InvalidDataException("The file doesn't contain a VertiPaq Analyzer model.");

            if (dictionary is not null)
            {
                var deobfuscation = daxModel.Deobfuscate(dictionary);
                if (!deobfuscation.IsSuccess)
                {
                    return deobfuscation.Error;
                }
            }

            return new Model(daxModel);
        }
        // Dax.Vpax throws these when the package, its list of parts, its compressed data or the model in it is damaged,
        // and Model throws InvalidDataException when a table or a column has no name.
        // ArgumentException is for a part with an invalid name, and for a file shorter than 22 bytes, the smallest that
        // a ZIP file can be: the ZIP reader then seeks to a negative position, which the stream of an uploaded file
        // refuses.
        catch (Exception exception) when (exception is ArgumentException
            or FileFormatException
            or InvalidDataException
            or Newtonsoft.Json.JsonException
            or XmlException)
        {
            return AnalyzeModelErrors.InvalidVpaxFile(exception);
        }
    }

    /// <summary>
    /// Saves a VPAX file, replacing any existing one. Once the writing has started, cancellation is ignored, because
    /// stopping halfway would leave an incomplete file.
    /// </summary>
    public static Result Save(string path, VpaxTools.VpaxContent content, CancellationToken cancellationToken)
    {
        if (FileType.ObfuscatedVpax.Matches(path))
        {
            return new ObfuscatedVpaxFile(path).Save(content.DaxModel, cancellationToken);
        }

        // Create the whole package in memory, so that an error here leaves the old file as it was.
        using var package = new MemoryStream();
        var view = new Dax.ViewVpaExport.Model(content.DaxModel);
        VpaxTools.ExportVpax(package, content.DaxModel, view, content.TomDatabase);

        cancellationToken.ThrowIfCancellationRequested();

        try
        {
            using var file = File.Create(path);
            package.CopyTo(file);

            return Result.Success;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return AnalyzeModelErrors.SaveFailed(exception);
        }
    }

    /// <summary>
    /// Determines whether <see cref="Save"/> can use this path. It can't use the path of an obfuscated file that
    /// already has a dictionary.
    /// </summary>
    public static Result ValidatePath(string path)
    {
        var hasDictionary = FileType.ObfuscatedVpax.Matches(path) && new ObfuscatedVpaxFile(path).HasDictionary;

        return hasDictionary ? AnalyzeModelErrors.DictionaryExists : Result.Success;
    }
}
