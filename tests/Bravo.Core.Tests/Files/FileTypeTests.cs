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

    [Theory]
    [InlineData("Sales", "Sales.vpax")]
    [InlineData("Sales.vpax", "Sales.vpax")]
    [InlineData("Sales.VPAX", "Sales.VPAX")]
    [InlineData("Sales.2024", "Sales.2024.vpax")]
    [InlineData("Sales.txt", "Sales.txt.vpax")]
    [InlineData("Sales.ovpax", "Sales.ovpax.vpax")]
    public void AddExtension_KeepsRestOfName(string path, string expected)
    {
        Assert.Equal(expected, FileType.Vpax.AddExtension(path));
    }

    [Fact]
    public void ObfuscatedVpax_DiffersFromVpax()
    {
        // The extension tells people and other tools whether a file shows the real names.
        Assert.Equal(".ovpax", FileType.ObfuscatedVpax.Extension);
        Assert.False(FileType.ObfuscatedVpax.Matches("Sales.vpax"));
        Assert.False(FileType.Vpax.Matches("Sales.ovpax"));
        Assert.Equal("Sales.vpax.ovpax", FileType.ObfuscatedVpax.AddExtension("Sales.vpax"));
    }
}
