namespace Bravo.Core.PowerBI.Desktop;

/// <summary>
/// An implementation of <see cref="IDesktopLauncher"/> that acts as if Power BI Desktop weren't installed. Use it
/// together with <see cref="NullDesktopInstanceDiscovery"/>.
/// </summary>
internal sealed class NullDesktopLauncher : IDesktopLauncher
{
    public Result<DesktopLaunch> Launch(string path)
    {
        return DesktopReportErrors.NotInstalled;
    }
}
