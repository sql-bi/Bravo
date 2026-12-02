using System;
using Bravo.Desktop.Development;

namespace Bravo.Desktop;

/// <summary>
/// The folder where the application stores the data of the user, such as the user settings file, the log files
/// and the WebView2 user data folder.
/// </summary>
/// <remarks>
/// <c>Program.Main</c> creates one instance and passes it to every component that needs the path.
/// <c>DesktopHost.Build</c> has no default for it, so a test passes a folder of its own.
/// </remarks>
internal sealed record DataFolder
{
    public DataFolder(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);

        Path = path;
    }

    public string Path { get; }

    /// <summary>
    /// Returns the folder that <c>--dev-data-folder</c> names in a development build, otherwise the folder
    /// <see cref="BuildIdentity.DataFolderName"/> under <c>%LOCALAPPDATA%</c>.
    /// </summary>
    public static DataFolder For(BuildIdentity identity, DevelopmentOptions development)
    {
        ArgumentNullException.ThrowIfNull(identity);
        ArgumentNullException.ThrowIfNull(development);

        if (development.DataFolderPath is not null)
        {
            return new DataFolder(development.DataFolderPath);
        }

        var localData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);

        return new DataFolder(System.IO.Path.Combine(localData, identity.DataFolderName));
    }
}
