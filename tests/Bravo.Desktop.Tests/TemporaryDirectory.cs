using System;
using System.IO;

namespace Bravo.Desktop.Tests;

/// <summary>
/// A directory for a single test, created under the user's temporary directory and deleted with its
/// contents when the test ends. Tests use it as the data directory of the application they build or start, so
/// that no test reads or writes the real user data.
/// </summary>
internal sealed class TemporaryDirectory : IDisposable
{
    public TemporaryDirectory()
    {
        Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"Bravo.Tests.{Guid.NewGuid():N}");
        Directory.CreateDirectory(Path);
    }

    public string Path { get; }

    public string Combine(params string[] names)
    {
        return System.IO.Path.Combine([Path, .. names]);
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(Path, recursive: true);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // The WebView2 browser processes can keep files in the user data folder open for a moment after the
            // application exits.
        }
    }
}
