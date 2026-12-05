using System;
using System.IO;

namespace Bravo.Desktop.Tests;

/// <summary>
/// Locates the repository that the tests were built from, for a test that checks a file that no project
/// compiles or copies.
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
        while (directory is not null && !File.Exists(System.IO.Path.Combine(directory.FullName, "Bravo.slnx")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName
            ?? throw new InvalidOperationException($"No directory above {AppContext.BaseDirectory} contains Bravo.slnx.");
    }
}
