namespace Bravo.Desktop.Logging;

/// <summary>
/// Options for the <see cref="FileLoggerProvider"/>.
/// </summary>
internal sealed class FileLoggerOptions
{
    /// <summary>
    /// Gets or sets the directory where the log file is written. The provider creates the directory if it doesn't
    /// exist.
    /// </summary>
    public string LogDirectory { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the log file name prefix. The UTC time at which the application started, in the format
    /// yyyyMMdd-HHmmss, and the process ID are added after this value. Defaults to <c>Bravo-</c>.
    /// </summary>
    public string FileName { get; set; } = "Bravo-";

    /// <summary>
    /// Gets or sets the maximum number of log files to keep in the directory, including the file for the current
    /// run. Defaults to <c>10</c>.
    /// </summary>
    public int RetainedFileCountLimit { get; set; } = 10;

    /// <summary>
    /// Gets or sets the maximum log file size, in bytes. Once the log is full, no more messages are appended.
    /// Defaults to <c>5MiB</c>.
    /// </summary>
    /// <remarks>
    /// The limit is meant to be reached only by a run that logs the same failure repeatedly.
    /// </remarks>
    public long FileSizeLimit { get; set; } = 5 * 1024 * 1024;
}
