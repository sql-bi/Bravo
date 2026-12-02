using System;
using System.Globalization;
using System.IO;
using System.Linq;

namespace Bravo.Platform.Windows.Diagnostics;

/// <summary>
/// Names and prunes the files that a run of the application leaves in the log folder: its log file and, if the
/// run crashed, its crash report.
/// </summary>
/// <remarks>
/// A file name starts with a UTC time, so the files of one kind sort by name from the oldest to the newest.
/// <see cref="MakeRoom"/> relies on that order to find the oldest files.
/// </remarks>
public static class RunFiles
{
    private const string NamePrefix = "Bravo-";

    /// <summary>
    /// Returns the file name of a run, for example <c>Bravo-20261122-093015-4242.log</c>: <paramref name="start"/>
    /// in UTC as <c>yyyyMMdd-HHmmss</c>, then <paramref name="processId"/>, which distinguishes two runs that
    /// start in the same second, then <paramref name="extension"/>, which includes its leading dot.
    /// </summary>
    public static string GetName(DateTimeOffset start, int processId, string extension)
    {
        ArgumentException.ThrowIfNullOrEmpty(extension);

        return string.Create(
            CultureInfo.InvariantCulture,
            $"{NamePrefix}{start.UtcDateTime:yyyyMMdd-HHmmss}-{processId}{extension}");
    }

    /// <summary>
    /// Prepares <paramref name="folder"/> for a new file with the extension <paramref name="extension"/>, which
    /// includes its leading dot.
    /// </summary>
    /// <remarks>
    /// Creates the folder if it does not exist and deletes the oldest files with that extension, so that the
    /// folder holds at most <paramref name="maxFiles"/> of them once the new file is added. A file that cannot be
    /// deleted, for example because another process has it open, is left in place: a later run deletes it.
    /// </remarks>
    /// <exception cref="IOException">The folder cannot be created.</exception>
    /// <exception cref="UnauthorizedAccessException">The user is not allowed to create the folder.</exception>
    public static void MakeRoom(string folder, string extension, int maxFiles)
    {
        ArgumentException.ThrowIfNullOrEmpty(folder);
        ArgumentException.ThrowIfNullOrEmpty(extension);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxFiles);

        Directory.CreateDirectory(folder);
        try
        {
            var files = Directory.GetFiles(folder, $"{NamePrefix}*{extension}").Order(StringComparer.Ordinal).ToArray();
            foreach (var file in files.SkipLast(maxFiles - 1))
            {
                TryDelete(file);
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // Deleting old files is best effort: the caller creates the new file anyway.
        }
    }

    private static void TryDelete(string file)
    {
        try
        {
            File.Delete(file);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // The file may be open in another process. A later run deletes it.
        }
    }
}
