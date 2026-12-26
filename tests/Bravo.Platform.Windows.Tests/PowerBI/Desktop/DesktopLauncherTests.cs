using System.ComponentModel;
using System.IO;
using Bravo.Core.PowerBI.Desktop;
using Bravo.Platform.Windows.PowerBI.Desktop;
using Bravo.Tests.Shared;
using Xunit;

namespace Bravo.Platform.Windows.Tests.PowerBI.Desktop;

// None of these tests opens a file, because its application would show up on the desktop.
public sealed class DesktopLauncherTests
{
    private readonly DesktopLauncher _launcher = new();

    [Fact]
    public void Launch_ReportsFileTypeWithoutApplication()
    {
        using var folder = new TemporaryFolder();
        var path = Path.Combine(folder.Path, "Sales.bravotest");
        File.WriteAllText(path, "");

        var launch = _launcher.Launch(path);

        Assert.Same(DesktopReportErrors.NotInstalled, launch.Error);
    }

    [Fact]
    public void Launch_ReportsFileThatDoesNotExist()
    {
        using var folder = new TemporaryFolder();

        var launch = _launcher.Launch(Path.Combine(folder.Path, "Sales.txt"));

        Assert.Equal("power-bi/desktop/open-failed", launch.Error?.Code);
        Assert.IsType<Win32Exception>(launch.Error?.Exception);
        Assert.DoesNotContain(folder.Path, launch.Error?.Detail);
    }
}
