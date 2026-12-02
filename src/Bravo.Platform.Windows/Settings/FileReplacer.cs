using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace Bravo.Platform.Windows.Settings;

/// <summary>
/// Replaces the whole content of a file.
/// </summary>
/// <remarks>
/// The new content is written to a temporary file in the same folder, flushed to disk, and the temporary file is
/// then moved over the target file. A reader therefore sees either the old content or the new content, never a
/// partial write. An attempt that fails with an <see cref="IOException"/> or an
/// <see cref="UnauthorizedAccessException"/> is retried, because another process, such as antivirus software, may
/// have the file open for a moment.
/// </remarks>
public sealed class FileReplacer(TimeProvider timeProvider)
{
    private readonly TimeProvider _timeProvider = timeProvider;

    public int Attempts { get; init; } = 5;

    public TimeSpan RetryDelay { get; init; } = TimeSpan.FromMilliseconds(100);

    /// <summary>
    /// Replaces the file at <paramref name="path"/>, and creates the file and its folder if they do not exist.
    /// </summary>
    /// <exception cref="IOException">The last attempt failed. The file is unchanged.</exception>
    /// <exception cref="UnauthorizedAccessException">
    /// The last attempt was denied access. The file is unchanged.
    /// </exception>
    public async Task ReplaceAsync(string path, ReadOnlyMemory<byte> content, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);

        var fullPath = Path.GetFullPath(path);
        var temporaryPath = fullPath + ".tmp";
        try
        {
            for (var attempt = 1; ; attempt++)
            {
                try
                {
                    Replace(fullPath, temporaryPath, content.Span);
                    return;
                }
                catch (Exception exception) when (attempt < Attempts && exception is IOException or UnauthorizedAccessException)
                {
                    await Task.Delay(RetryDelay, _timeProvider, cancellationToken).ConfigureAwait(false);
                }
            }
        }
        catch
        {
            DeleteTemporaryFile(temporaryPath);
            throw;
        }
    }

    private static void Replace(string path, string temporaryPath, ReadOnlySpan<byte> content)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);

        using (var stream = new FileStream(temporaryPath, FileMode.Create, FileAccess.Write, FileShare.None))
        {
            stream.Write(content);
            stream.Flush(flushToDisk: true);
        }

        File.Move(temporaryPath, path, overwrite: true);
    }

    /// <summary>
    /// Deletes the temporary file that a failed attempt left behind, if it can.
    /// </summary>
    private static void DeleteTemporaryFile(string temporaryPath)
    {
        try
        {
            File.Delete(temporaryPath);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // A failure to delete the file is ignored: the next call of ReplaceAsync overwrites the temporary file.
        }
    }
}
