using System.IO;

namespace Bravo.Platform.Windows.Tests;

/// <summary>
/// Reads a file that is still open for writing, as a log file is while the application runs. The
/// <c>Bravo.Desktop</c> tests compile the same file.
/// </summary>
internal static class OpenFile
{
    public static string ReadAllText(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        using var reader = new StreamReader(stream);

        return reader.ReadToEnd();
    }
}
