using System;
using System.IO;
using System.Text;
using System.Threading;

namespace Bravo.Platform.Windows.Diagnostics;

/// <summary>
/// The log file of one run of the application, in a folder that keeps the log files of the most recent runs.
/// </summary>
/// <remarks>
/// <see cref="Write"/> passes each text to the operating system before it returns, so what the run has written
/// is in the file even if the process then crashes or is terminated. An I/O error never reaches the caller of
/// <see cref="Write"/>: the file is closed, and the run continues without a log file.
/// </remarks>
public sealed class LogFile : IDisposable
{
    /// <summary>
    /// The default number of log files kept in the folder, including the file of the current run.
    /// </summary>
    public const int DefaultMaxFiles = 10;

    /// <summary>
    /// The default size limit of a file, meant to be reached only by a run that logs a failure repeatedly.
    /// </summary>
    public const long DefaultMaxBytes = 5 * 1024 * 1024;

    private const string Extension = ".log";
    private const string NewLine = "\r\n";

    private static readonly UTF8Encoding s_encoding = new(encoderShouldEmitUTF8Identifier: false);

    private static ReadOnlySpan<byte> LimitNotice =>
        "The file reached its limit: the next records of this run are not written to it.\r\n"u8;

    private readonly Lock _gate = new();
    private readonly long _maxBytes;
    private FileStream? _stream;

    private LogFile(string path, FileStream stream, long maxBytes)
    {
        Path = path;
        _stream = stream;
        _maxBytes = maxBytes;
    }

    public string Path { get; }

    /// <summary>
    /// Creates the log file of a run in <paramref name="folder"/>, which is created if it does not exist, and
    /// deletes the oldest log files there, so that the folder holds at most <paramref name="maxFiles"/> files
    /// including the new one.
    /// </summary>
    /// <remarks>
    /// The file name is built from <paramref name="start"/> and <paramref name="processId"/> by
    /// <see cref="RunFiles.GetName"/>.
    /// </remarks>
    /// <exception cref="IOException">The folder or the file cannot be created.</exception>
    /// <exception cref="UnauthorizedAccessException">The user is not allowed to write to the folder.</exception>
    public static LogFile Create(
        string folder,
        DateTimeOffset start,
        int processId,
        int maxFiles = DefaultMaxFiles,
        long maxBytes = DefaultMaxBytes)
    {
        ArgumentException.ThrowIfNullOrEmpty(folder);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxFiles);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxBytes);

        RunFiles.MakeRoom(folder, Extension, maxFiles);
        var path = System.IO.Path.Combine(folder, RunFiles.GetName(start, processId, Extension));

        // bufferSize 0 turns off the buffer of FileStream, so every Write call goes to the operating system at
        // once. FileShare.Read lets other processes read the file while it is open here. Because this handle has
        // write access, a reader must open the file with FileShare.ReadWrite: File.ReadAllText, which shares the
        // file for reading only, fails with a sharing violation.
        var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.Read, bufferSize: 0);

        return new LogFile(path, stream, maxBytes);
    }

    /// <summary>
    /// Writes <paramref name="text"/>, which can span several lines, followed by a line break.
    /// </summary>
    /// <remarks>
    /// If the text would exceed the size limit of the file, a notice that the limit was reached is written instead
    /// and the file is closed: later calls do nothing.
    /// </remarks>
    public void Write(string text)
    {
        ArgumentNullException.ThrowIfNull(text);

        lock (_gate)
        {
            if (_stream is null)
            {
                return;
            }

            try
            {
                // One write call for the whole text, with all its lines and the final line break.
                var bytes = s_encoding.GetBytes(text + NewLine);
                if (_stream.Position + bytes.Length > _maxBytes)
                {
                    _stream.Write(LimitNotice);
                    Close();
                    return;
                }

                _stream.Write(bytes);
            }
            catch (IOException)
            {
                Close();
            }
        }
    }

    public void Dispose()
    {
        lock (_gate)
        {
            Close();
        }
    }

    private void Close()
    {
        _stream?.Dispose();
        _stream = null;
    }
}
