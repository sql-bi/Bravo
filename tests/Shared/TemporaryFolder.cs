using System;
using System.IO;

namespace Bravo.Tests.Shared;

/// <summary>
/// A temporary folder that's deleted when the test ends.
/// </summary>
internal sealed class TemporaryFolder : IDisposable
{
    public string Path { get; } = Directory.CreateTempSubdirectory("Bravo.Tests-").FullName;

    public void Dispose()
    {
        Directory.Delete(Path, recursive: true);
    }
}
