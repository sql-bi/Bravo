using System.IO;

namespace Bravo.Desktop.Tests.Logging;

internal static class LogFile
{
    /// <summary>
    /// Reads a log file that the application still has open for writing. <see cref="File.ReadAllText(string)"/>
    /// fails with a sharing violation in that case.
    /// </summary>
    public static string ReadAllText(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        using var reader = new StreamReader(stream);

        return reader.ReadToEnd();
    }

    /// <summary>
    /// Locks the whole file through a second handle until the returned object is disposed. While the file is
    /// locked, a write through the application's handle fails with an <see cref="IOException"/>.
    /// </summary>
    public static FileStream Lock(string path)
    {
        var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        stream.Lock(0, long.MaxValue);

        return stream;
    }
}
