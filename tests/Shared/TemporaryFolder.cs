using System;
using System.IO;
using System.Linq;

namespace Bravo.Tests.Shared;

/// <summary>
/// A temporary folder that's deleted when the test ends.
/// </summary>
internal sealed class TemporaryFolder : IDisposable
{
    public string Path { get; } = Directory.CreateTempSubdirectory("Bravo.Tests-").FullName;

    /// <summary>
    /// Returns the names of the files in alphabetical order.
    /// </summary>
    public string[] GetFileNames()
    {
        return [.. Directory.GetFiles(Path).Select(path => System.IO.Path.GetFileName(path)).Order()];
    }

    public string ReadFile(string name)
    {
        return File.ReadAllText(System.IO.Path.Combine(Path, name));
    }

    public void Dispose()
    {
        Directory.Delete(Path, recursive: true);
    }
}
