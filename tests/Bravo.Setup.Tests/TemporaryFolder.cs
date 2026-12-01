using System;
using System.IO;
using System.Linq;

namespace Bravo.Setup.Tests
{
    /// <summary>
    /// A folder for one test, in the temporary folder of the user, deleted with its content when the test ends.
    /// The library under test is never given any other location to write to.
    /// </summary>
    internal sealed class TemporaryFolder : IDisposable
    {
        public TemporaryFolder()
        {
            Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"Bravo.Setup.Tests.{Guid.NewGuid():N}");
            Directory.CreateDirectory(Path);
        }

        public string Path { get; }

        public string Combine(params string[] names)
        {
            return System.IO.Path.Combine(new[] { Path }.Concat(names).ToArray());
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
