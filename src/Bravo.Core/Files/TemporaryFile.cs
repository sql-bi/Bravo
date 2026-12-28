using System;
using System.IO;

namespace Bravo.Core.Files;

/// <summary>
/// Represents a file that has a temporary name until it's complete, so that nobody can mistake an incomplete file for a
/// good one. Disposing it deletes it, unless it has been moved.
/// </summary>
internal sealed class TemporaryFile : IDisposable
{
    // Larger than the default of 4 KB, because small writes are slow on a network folder.
    private const int BufferSize = 64 * 1024;

    private readonly string _path;

    private TemporaryFile(string path)
    {
        _path = path;
        // FileShare.Delete lets this class rename or delete the file while it's still open. If the file had to be
        // closed first, a program that opens every new file, such as an antivirus, could get in the way.
        Content = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.Delete, BufferSize);
    }

    public FileStream Content { get; }

    /// <summary>
    /// Creates an empty file. Use the folder of the final file, because only a move within a volume is a rename.
    /// </summary>
    public static TemporaryFile Create(string folder)
    {
        return new TemporaryFile(Path.Combine(folder, $"Bravo-{Path.GetRandomFileName()}.tmp"));
    }

    public void Dispose()
    {
        try
        {
            // Does nothing if the file has been moved.
            File.Delete(_path);
        }
        finally
        {
            Content.Dispose();
        }
    }

    /// <summary>
    /// Gives the file its final path. Write nothing more after this.
    /// </summary>
    public void MoveTo(string path, bool overwrite)
    {
        // Windows reports some errors, such as a lost network connection, only when it writes the data to the disk.
        Content.Flush(flushToDisk: true);
        File.Move(_path, path, overwrite);
    }
}
