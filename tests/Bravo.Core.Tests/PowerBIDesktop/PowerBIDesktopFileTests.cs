using System.IO;
using Bravo.Core.PowerBIDesktop;
using Xunit;

namespace Bravo.Core.Tests.PowerBIDesktop;

// The paths are built in the temporary directory, so they're fully qualified on Windows and on Linux.
public sealed class PowerBIDesktopFileTests
{
    [Theory]
    [InlineData("Sales.pbix")]
    [InlineData("Sales.PBIX")]
    [InlineData("Sales 2024.v2.pbix")]
    public void IsValidPath_FullyQualifiedPathWithThePbixExtension_ReturnsTrue(string fileName)
    {
        Assert.True(PowerBIDesktopFile.IsValidPath(Path.Join(Path.GetTempPath(), fileName)));
    }

    [Theory]
    [InlineData("Sales.xlsx")]
    [InlineData("Sales.pbit")]
    [InlineData("Sales.pbix.exe")]
    [InlineData("Sales")]
    public void IsValidPath_FullyQualifiedPathWithAnotherExtension_ReturnsFalse(string fileName)
    {
        Assert.False(PowerBIDesktopFile.IsValidPath(Path.Join(Path.GetTempPath(), fileName)));
    }

    [Theory]
    [InlineData("Sales.pbix")]
    [InlineData(@"Reports\Sales.pbix")]
    [InlineData("C:Sales.pbix")]
    [InlineData(@"\Reports\Sales.pbix")]
    [InlineData("")]
    public void IsValidPath_PathThatIsNotFullyQualified_ReturnsFalse(string path)
    {
        Assert.False(PowerBIDesktopFile.IsValidPath(path));
    }
}
