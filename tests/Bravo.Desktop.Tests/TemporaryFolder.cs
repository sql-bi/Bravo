using System;
using System.IO;
using Bravo.Desktop.Diagnostics;

namespace Bravo.Desktop.Tests;

/// <summary>
/// A folder for one test, in the temporary folder of the user, deleted with its content when the test ends. It is
/// the data folder of a host that a test builds, so that no test reads or writes the data folder of the user.
/// </summary>
internal sealed class TemporaryFolder : IDisposable
{
    private HostLog? _log;

    public TemporaryFolder()
    {
        Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"Bravo.Tests.{Guid.NewGuid():N}");
        Directory.CreateDirectory(Path);
    }

    public string Path { get; }

    /// <summary>
    /// The log of a host that a test builds, with its log file in this folder. It is opened on first use and
    /// closed when the folder is disposed, after the host. It writes nothing to the Windows Event Log, which
    /// belongs to the computer that runs the test.
    /// </summary>
    public HostLog Log => _log ??= HostLog.Open(AsDataFolder(), writeToEventLog: false, TimeProvider.System);

    public DataFolder AsDataFolder()
    {
        return new DataFolder(Path);
    }

    public string Combine(params string[] names)
    {
        return System.IO.Path.Combine([Path, .. names]);
    }

    public void Dispose()
    {
        _log?.Dispose();

        try
        {
            Directory.Delete(Path, recursive: true);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // The WebView2 browser processes may still hold files of the user data folder open for a moment after
            // WebView2 has shut down.
        }
    }
}
