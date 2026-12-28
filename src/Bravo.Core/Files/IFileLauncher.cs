namespace Bravo.Core.Files;

/// <summary>
/// Shows files and folders to the user. This is an interface because tests must not open windows.
/// </summary>
internal interface IFileLauncher
{
    /// <summary>
    /// Opens a file in the program that Windows associates with it, as if the user had double-clicked it. Returns an
    /// error if the file is gone or Windows can't open it.
    /// </summary>
    Result LaunchFile(string path);

    /// <summary>
    /// Opens a folder in File Explorer. Returns an error if the folder is gone or Windows can't open it.
    /// </summary>
    Result LaunchFolder(string path);
}
