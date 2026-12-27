using System;
using System.IO;
using System.Threading;
using Dax.Vpax.Obfuscator;
using Dax.Vpax.Tools;

namespace Bravo.Core.Features.AnalyzeModel;

/// <summary>
/// Represents a VPAX file that hides the names and the DAX code of a model, together with the dictionary that brings
/// them back. The dictionary is a separate file, saved next to it.
/// </summary>
internal sealed class ObfuscatedVpaxFile(string path)
{
    private readonly string _dictionaryPath = $"{path}.dict";
    private readonly string _path = path;

    /// <summary>
    /// Gets a value indicating whether the dictionary already exists. <see cref="Save"/> never replaces it.
    /// </summary>
    public bool HasDictionary => File.Exists(_dictionaryPath);

    /// <summary>
    /// Obfuscates a model and saves it with its dictionary, replacing any existing VPAX file but never a dictionary. If
    /// either file can't be written, neither is left behind. Once writing has started, cancellation is ignored.
    /// </summary>
    public Result Save(Dax.Metadata.Model daxModel, CancellationToken cancellationToken)
    {
        // Create both files in memory, so that an error here leaves the old file as it was.
        using var package = new MemoryStream();
        using var dictionaryContent = new MemoryStream();
        try
        {
            var dictionary = new VpaxObfuscator().Obfuscate(daxModel);
            dictionary.WriteTo(dictionaryContent, indented: true, leaveOpen: true);
            VpaxTools.ExportVpax(package, daxModel);
        }
        // The library doesn't document the exceptions that it throws.
        catch (Exception exception)
        {
            return AnalyzeModelErrors.ObfuscationFailed(exception);
        }

        cancellationToken.ThrowIfCancellationRequested();

        try
        {
            WriteFiles(package, dictionaryContent);

            return Result.Success;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return AnalyzeModelErrors.SaveFailed(exception);
        }
    }

    /// <summary>
    /// Writes a file, and deletes it if writing fails partway through. A file that can't be opened stays as it was.
    /// </summary>
    private static void WriteFile(string path, FileMode mode, MemoryStream content)
    {
        // Without a buffer, there's nothing left to write when the file is closed, so closing it can't fail.
        using var file = new FileStream(path, mode, FileAccess.Write, FileShare.None, bufferSize: 0);
        try
        {
            content.WriteTo(file);
        }
        catch
        {
            file.Close();
            File.Delete(path);
            throw;
        }
    }

    private void WriteFiles(MemoryStream package, MemoryStream dictionaryContent)
    {
        // Write the dictionary first. If one has appeared in the meantime, this fails before the old file is lost.
        WriteFile(_dictionaryPath, FileMode.CreateNew, dictionaryContent);
        try
        {
            WriteFile(_path, FileMode.Create, package);
        }
        catch
        {
            File.Delete(_dictionaryPath);
            throw;
        }
    }
}
