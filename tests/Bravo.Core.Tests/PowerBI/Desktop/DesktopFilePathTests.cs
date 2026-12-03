using System.IO;
using Bravo.Core.PowerBI.Desktop;
using Xunit;

namespace Bravo.Core.Tests.PowerBI.Desktop;

// The full paths are built in the temporary folder, so that they are full paths on Windows and on Linux alike.
public sealed class DesktopFilePathTests
{
    [Theory]
    [InlineData("Sales.pbix")]
    [InlineData("Sales.PBIX")]
    [InlineData("Sales 2024.v2.pbix")]
    public void IsValid_FullPathOfAFileWithTheExtensionPbix_ReturnsTrue(string fileName)
    {
        Assert.True(DesktopFilePath.IsValid(Path.Join(Path.GetTempPath(), fileName)));
    }

    [Theory]
    [InlineData("Sales.xlsx")]
    [InlineData("Sales.pbit")]
    [InlineData("Sales.pbix.exe")]
    [InlineData("Sales")]
    public void IsValid_FullPathOfAFileWithAnotherExtension_ReturnsFalse(string fileName)
    {
        Assert.False(DesktopFilePath.IsValid(Path.Join(Path.GetTempPath(), fileName)));
    }

    [Theory]
    [InlineData("Sales.pbix")]
    [InlineData(@"Reports\Sales.pbix")]
    [InlineData(@"C:Sales.pbix")]
    [InlineData(@"\Reports\Sales.pbix")]
    [InlineData("")]
    public void IsValid_PathThatIsNotAFullPath_ReturnsFalse(string path)
    {
        Assert.False(DesktopFilePath.IsValid(path));
    }
}
