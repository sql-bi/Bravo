using System;
using System.IO;
using System.Text.Json;
using Bravo.Platform.Windows.Diagnostics;

namespace Bravo.Desktop.Diagnostics;

/// <summary>
/// Reads and writes crash report files: JSON files in the log folder, each named after the log file of its run.
/// </summary>
/// <remarks>
/// The folder keeps the reports of the most recent crashes.
/// </remarks>
internal static class CrashReportFile
{
    /// <summary>
    /// The number of crash reports kept in the folder, including the new one.
    /// </summary>
    public const int MaxFiles = 10;

    private const string Extension = ".crash.json";

    // The camelCase member names of JsonSerializerDefaults.Web are part of the report format. With
    // RespectNullableAnnotations, reading fails if a member that is declared non-nullable is null in the file, so
    // a report that was read has every value that its type requires.
    private static readonly JsonSerializerOptions s_options = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
        RespectNullableAnnotations = true,
    };

    /// <summary>
    /// Returns the file name of the crash report of a run: the name of its log file, <paramref name="logFilePath"/>,
    /// with the extension <c>.crash.json</c>.
    /// </summary>
    /// <remarks>
    /// A run without a log file gets a name built from <paramref name="time"/>, the time of the crash, and
    /// <paramref name="processId"/>.
    /// </remarks>
    public static string GetName(string? logFilePath, DateTimeOffset time, int processId)
    {
        return logFilePath is null
            ? RunFiles.GetName(time, processId, Extension)
            : Path.ChangeExtension(Path.GetFileName(logFilePath), Extension);
    }

    /// <summary>
    /// Writes <paramref name="report"/> to the file <paramref name="name"/> in <paramref name="folder"/> and
    /// returns its path.
    /// </summary>
    /// <remarks>
    /// Deletes the oldest crash reports in the folder, so that at most <see cref="MaxFiles"/> remain.
    /// </remarks>
    /// <exception cref="IOException">The folder or the file cannot be written.</exception>
    /// <exception cref="UnauthorizedAccessException">The user is not allowed to write to the folder.</exception>
    public static string Write(string folder, string name, CrashReport report)
    {
        RunFiles.MakeRoom(folder, Extension, MaxFiles);
        var path = Path.Combine(folder, name);
        File.WriteAllText(path, JsonSerializer.Serialize(report, s_options));

        return path;
    }

    /// <exception cref="IOException">The file cannot be read.</exception>
    /// <exception cref="UnauthorizedAccessException">The user is not allowed to read the file.</exception>
    /// <exception cref="JsonException">The file is not a valid crash report.</exception>
    public static CrashReport Read(string path)
    {
        return JsonSerializer.Deserialize<CrashReport>(File.ReadAllText(path), s_options)
            ?? throw new JsonException("The file holds no report.");
    }
}
