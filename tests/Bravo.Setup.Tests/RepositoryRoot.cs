using System;
using System.IO;

namespace Bravo.Setup.Tests
{
    /// <summary>
    /// Locates the repository that the tests were built from, for a test that reads a file that no project compiles.
    /// </summary>
    internal static class RepositoryRoot
    {
        /// <summary>
        /// Gets the path of the directory that contains the solution file.
        /// </summary>
        public static string Path { get; } = Find();

        private static string Find()
        {
            var directory = new DirectoryInfo(AppContext.BaseDirectory);
            while (directory != null && !File.Exists(System.IO.Path.Combine(directory.FullName, "Bravo.slnx")))
            {
                directory = directory.Parent;
            }

            if (directory == null)
            {
                throw new InvalidOperationException($"No directory above {AppContext.BaseDirectory} contains Bravo.slnx.");
            }

            return directory.FullName;
        }
    }
}
