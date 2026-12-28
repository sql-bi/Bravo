namespace Bravo.Core.Files;

/// <summary>
/// Opens folders in File Explorer. This is an interface because tests must not open windows.
/// </summary>
internal interface IFolderLauncher
{
    /// <summary>
    /// Shows a folder to the user. Returns an error if the folder is gone or Windows can't open it.
    /// </summary>
    Result Launch(string path);
}
