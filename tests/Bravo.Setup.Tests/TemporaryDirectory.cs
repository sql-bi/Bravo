using System;
using System.IO;

namespace Bravo.Setup.Tests
{
    /// <summary>
    /// A directory for a single test, created under the user's temporary directory and deleted with its contents
    /// when the test ends. The tests give the library no other location to write to.
    /// </summary>
    internal sealed class TemporaryDirectory : IDisposable
    {
        public TemporaryDirectory()
        {
            Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"Bravo.Setup.Tests.{Guid.NewGuid():N}");
            Directory.CreateDirectory(Path);
        }

        public string Path { get; }

        public string Combine(params string[] names)
        {
            return System.IO.Path.Combine(Path, System.IO.Path.Combine(names));
        }

        public void Dispose()
        {
            if (Directory.Exists(Path))
            {
                Directory.Delete(Path, recursive: true);
            }
        }
    }
}
