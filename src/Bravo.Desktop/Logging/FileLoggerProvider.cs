using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Bravo.Desktop.Logging;

/// <summary>
/// A logger provider that writes log messages to a file. Each application run has its own log file, and the log
/// directory keeps the files from the most recent runs.
/// </summary>
/// <remarks>
/// Every message is written to the operating system before the call that logs it returns, so the file is
/// complete even if the process crashes. An I/O error never propagates to the code that logs. If the file can't
/// be created or written, the provider stops writing and the application runs without a log file.
/// </remarks>
internal sealed class FileLoggerProvider : ILoggerProvider
{
    internal const string NewLine = "\r\n";

    private const string FileExtension = ".log";

    private readonly Lock _lock = new();
    private readonly TimeProvider _timeProvider;
    private readonly long _fileSizeLimit;
    private FileStream? _stream;

    public FileLoggerProvider(IOptions<FileLoggerOptions> options, TimeProvider timeProvider)
    {
        var directory = options.Value.LogDirectory;
        var fileName = options.Value.FileName;
        var retainedFileCountLimit = options.Value.RetainedFileCountLimit;
        _fileSizeLimit = options.Value.FileSizeLimit;
        ArgumentException.ThrowIfNullOrEmpty(directory);
        ArgumentException.ThrowIfNullOrEmpty(fileName);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(retainedFileCountLimit);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(_fileSizeLimit);

        _timeProvider = timeProvider;

        try
        {
            Directory.CreateDirectory(directory);
            RollFiles(directory, fileName, retainedFileCountLimit);

            // Turn off FileStream buffering so that every write goes to the operating system immediately.
            // FileShare.Read lets other processes read the file while it's open. Because this handle has write
            // access, a reader must open the file with FileShare.ReadWrite.
            var path = GetLogFilePath(directory, fileName, timeProvider.GetUtcNow());
            _stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.Read, bufferSize: 0);
            LogFilePath = path;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            LogFileError = exception;
        }
    }

    /// <summary>
    /// Gets the path to the log file, or <see langword="null"/> if the file couldn't be created.
    /// </summary>
    public string? LogFilePath { get; }

    /// <summary>
    /// Gets the exception that prevented the log file from being created, or <see langword="null"/> if the file
    /// was created.
    /// </summary>
    public Exception? LogFileError { get; }

    /// <summary>
    /// Gets a value that indicates whether the log file is open. A logger checks it before it formats a message,
    /// because <see cref="WriteMessage"/> discards every message after the file is closed.
    /// </summary>
    internal bool IsEnabled => _stream is not null;

    /// <summary>
    /// Occurs when a write to the log file fails. The provider closes the file before it raises the event, so
    /// a handler can log the failure without writing to the file.
    /// </summary>
    internal event Action<IOException>? WriteFailed;

    private static ReadOnlySpan<byte> FileSizeLimitReachedMessage =>
        "The log file reached its size limit. No more messages are appended.\r\n"u8;

    public ILogger CreateLogger(string categoryName)
    {
        return new FileLogger(categoryName, this, _timeProvider);
    }

    public void Dispose()
    {
        lock (_lock)
        {
            Close();
        }
    }

    /// <summary>
    /// Writes <paramref name="message"/>, which can span several lines, followed by a line break.
    /// </summary>
    /// <remarks>
    /// If the message would make the file larger than the size limit, the provider writes a notice in its place
    /// and closes the file.
    /// </remarks>
    internal void WriteMessage(string message)
    {
        IOException? failure = null;
        lock (_lock)
        {
            if (_stream is null)
            {
                return;
            }

            try
            {
                // Write the message and its line break in a single call so that the file never ends with part of
                // a message. GetBytes doesn't add a byte order mark.
                var bytes = Encoding.UTF8.GetBytes(message + NewLine);
                if (_stream.Position + bytes.Length > _fileSizeLimit)
                {
                    _stream.Write(FileSizeLimitReachedMessage);
                    Close();
                    return;
                }

                _stream.Write(bytes);
            }
            catch (IOException exception)
            {
                Close();
                failure = exception;
            }
        }

        if (failure is not null)
        {
            OnWriteFailed(failure);
        }
    }

    // The name starts with the UTC time at which the application started, so sorting the files by name sorts
    // them from oldest to newest. The process ID distinguishes two runs that start within the same second.
    private static string GetLogFilePath(string directory, string fileName, DateTimeOffset startTime)
    {
        var name = string.Create(
            CultureInfo.InvariantCulture,
            $"{fileName}{startTime.UtcDateTime:yyyyMMdd-HHmmss}-{Environment.ProcessId}{FileExtension}");

        return Path.Combine(directory, name);
    }

    // Deletes the oldest log files to make room for a new one. A failure here never prevents the new file from
    // being created.
    private static void RollFiles(string directory, string fileName, int retainedFileCountLimit)
    {
        try
        {
            var files = Directory.GetFiles(directory, $"{fileName}*{FileExtension}").Order(StringComparer.Ordinal);
            foreach (var file in files.SkipLast(retainedFileCountLimit - 1))
            {
                TryDelete(file);
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // The files can't be listed. A later run deletes them.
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
            // Another process might have the file open. A later run deletes it.
        }
    }

    private void OnWriteFailed(IOException exception)
    {
        try
        {
            WriteFailed?.Invoke(exception);
        }
        catch (Exception)
        {
            // A handler logs the failure, and logging can throw. That exception must not reach the code whose
            // message couldn't be written.
        }
    }

    private void Close()
    {
        _stream?.Dispose();
        _stream = null;
    }
}
