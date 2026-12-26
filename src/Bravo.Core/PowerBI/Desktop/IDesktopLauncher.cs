namespace Bravo.Core.PowerBI.Desktop;

internal interface IDesktopLauncher
{
    /// <summary>
    /// Opens a file in the application that Windows associates with it, as if the user had double-clicked it.
    /// </summary>
    Result<DesktopLaunch> Launch(string path);
}
