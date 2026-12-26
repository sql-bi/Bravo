using Bravo.Core.Files;
using Xunit;

namespace Bravo.Core.Tests.Files;

public sealed class FileTypeTests
{
    [Theory]
    [InlineData("Sales.pbix", true)]
    [InlineData("SALES.PBIX", true)]
    [InlineData("Sales.pbix.exe", false)]
    [InlineData("Sales.pbit", false)]
    [InlineData("pbix", false)]
    public void Matches_ComparesExtension(string path, bool isMatch)
    {
        Assert.Equal(isMatch, FileType.Pbix.Matches(path));
    }
}
