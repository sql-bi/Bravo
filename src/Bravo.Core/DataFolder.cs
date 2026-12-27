using System;
using System.IO;

namespace Bravo.Core;

/// <summary>
/// Represents the folder where Bravo keeps the user's data.
/// </summary>
internal sealed class DataFolder(string path)
{
    // Keeps development builds away from the settings of an installed copy of Bravo.
#if DEBUG
    private const string DefaultName = "Bravo.Development";
#else
    private const string DefaultName = "Bravo";
#endif

    private readonly string _path = path;

    /// <summary>
    /// Gets the folder of the current user, or the one in the <c>BRAVO_DATA_FOLDER</c> environment variable.
    /// </summary>
    public static DataFolder Default =>
        new(Environment.GetEnvironmentVariable("BRAVO_DATA_FOLDER") ?? GetDefaultPath());

    public void Create()
    {
        Directory.CreateDirectory(_path);
    }

    public string GetPath(string name)
    {
        return Path.Combine(_path, name);
    }

    private static string GetDefaultPath()
    {
        // Without DoNotVerify, GetFolderPath returns an empty string on Linux if the folder doesn't exist.
        var localApplicationData = Environment.GetFolderPath(
            Environment.SpecialFolder.LocalApplicationData,
            Environment.SpecialFolderOption.DoNotVerify);

        return Path.Combine(localApplicationData, DefaultName);
    }
}
