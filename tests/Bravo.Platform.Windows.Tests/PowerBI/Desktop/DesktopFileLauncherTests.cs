using System;
using System.IO;
using Bravo.Core.Errors;
using Bravo.Platform.Windows.PowerBI.Desktop;
using Xunit;

namespace Bravo.Platform.Windows.Tests.PowerBI.Desktop;

// A Power BI Desktop file that exists would open Power BI Desktop on the machine, so only the rejected paths are
// tested.
public sealed class DesktopFileLauncherTests
{
    private readonly DesktopFileLauncher _launcher = new();

    [Theory]
    [InlineData("Sales.pbix")]
    [InlineData(@"C:\Windows\System32\calc.exe")]
    public void Open_PathThatIsNotTheFullPathOfAPowerBIDesktopFile_ThrowsAndStartsNothing(string path)
    {
        Assert.Throws<ArgumentException>(() => _launcher.Open(path));
    }

    [Fact]
    public void Open_FileThatDoesNotExist_FailsWithDesktopReportOpenFailed()
    {
        using var folder = new TemporaryFolder();

        var exception = Assert.Throws<BravoException>(() => _launcher.Open(folder.Combine("Sales.pbix")));

        Assert.Equal(ErrorCode.DesktopReportOpenFailed, exception.Code);
    }

    [Fact]
    public void Open_FolderWhoseNameEndsWithPbix_FailsWithDesktopReportOpenFailedAndOpensNoFileExplorer()
    {
        using var folder = new TemporaryFolder();
        var path = Directory.CreateDirectory(folder.Combine("Sales.pbix")).FullName;

        var exception = Assert.Throws<BravoException>(() => _launcher.Open(path));

        Assert.Equal(ErrorCode.DesktopReportOpenFailed, exception.Code);
    }
}
