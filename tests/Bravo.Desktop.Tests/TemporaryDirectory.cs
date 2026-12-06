using System;
using System.Diagnostics;
using System.IO;
using System.Threading;

namespace Bravo.Desktop.Tests;

/// <summary>
/// A directory for a single test, created under the user's temporary directory and deleted with its
/// contents when the test ends. Tests use it as the data directory of the application they build or start, so
/// that no test reads or writes the real user data.
/// </summary>
internal sealed class TemporaryDirectory : IDisposable
{
    private static readonly TimeSpan s_deleteTimeout = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan s_deleteRetryDelay = TimeSpan.FromMilliseconds(100);

    // The time that a deleted directory must stay deleted before a WebView2 browser process is considered gone.
    private static readonly TimeSpan s_browserExitTime = TimeSpan.FromSeconds(1);

    public TemporaryDirectory()
    {
        Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"Bravo.Tests.{Guid.NewGuid():N}");
        Directory.CreateDirectory(Path);
    }

    public string Path { get; }

    /// <summary>
    /// Gets or sets a value that indicates whether the directory holds the WebView2 user data folder for an
    /// application or a form that the test closes without waiting for the WebView2 browser process to exit.
    /// <see cref="Dispose"/> then takes a second longer, so set it only in a test that creates the WebView2
    /// control.
    /// </summary>
    public bool WaitForWebView2ToExit { get; set; }

    public string Combine(params string[] names)
    {
        return System.IO.Path.Combine([Path, .. names]);
    }

    public void Dispose()
    {
        // A WebView2 browser process can keep files in its user data folder open for a moment after the
        // application exits or the control is closed. A browser process that is still starting at that time
        // also creates the folder again after it's deleted. Delete the directory until it stays deleted.
        var start = Stopwatch.GetTimestamp();
        long? deletedTimestamp = null;
        while (Stopwatch.GetElapsedTime(start) < s_deleteTimeout)
        {
            if (Directory.Exists(Path))
            {
                deletedTimestamp = TryDelete() ? Stopwatch.GetTimestamp() : null;
            }
            else
            {
                // Something else has already deleted the directory.
                deletedTimestamp ??= Stopwatch.GetTimestamp();
            }

            if (deletedTimestamp is { } timestamp
                && (!WaitForWebView2ToExit || Stopwatch.GetElapsedTime(timestamp) >= s_browserExitTime))
            {
                return;
            }

            Thread.Sleep(s_deleteRetryDelay);
        }
    }

    private bool TryDelete()
    {
        try
        {
            Directory.Delete(Path, recursive: true);

            return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }
}
