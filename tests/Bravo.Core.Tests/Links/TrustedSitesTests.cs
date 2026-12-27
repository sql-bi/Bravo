using System;
using Bravo.Core.Links;
using Xunit;

namespace Bravo.Core.Tests.Links;

public sealed class TrustedSitesTests
{
    [Theory]
    [InlineData("https://www.daxformatter.com")]
    [InlineData("https://www.daxformatter.com/?fx=Margin%20%3D%20%5BSales%5D&r=Auto&s=&l=long&cache=1")]
    [InlineData("https://daxformatter.com/")]
    [InlineData("http://www.sqlbi.com")]
    [InlineData("https://docs.sqlbi.com/bravo/features/format-dax")]
    [InlineData("https://github.com/sql-bi/bravo/issues")]
    [InlineData("https://bravo.bi")]
    [InlineData("https://go.microsoft.com/fwlink/")]
    [InlineData("https://bravorelease.blob.core.windows.net/setup.msi")]
    [InlineData("https://code.visualstudio.com/")]
    [InlineData("https://marketplace.visualstudio.com/items?itemName=sqlbi.bravo-template-editor")]
    [InlineData("HTTPS://WWW.SQLBI.COM")]
    public void Contains_ReturnsTrueForSitesOfBravo(string address)
    {
        Assert.True(TrustedSites.Contains(new Uri(address)));
    }

    [Theory]
    [InlineData("https://example.com")]
    [InlineData("https://notsqlbi.com")]
    [InlineData("https://sqlbi.com.example.com")]
    [InlineData("https://sqlbi.com@example.com")]
    [InlineData("https://example.com/?u=https://www.sqlbi.com")]
    [InlineData("https://other.blob.core.windows.net")]
    [InlineData("https://visualstudio.com")]
    [InlineData("http://localhost")]
    [InlineData("ftp://www.sqlbi.com")]
    [InlineData("ms-settings://www.sqlbi.com")]
    [InlineData("mailto:info@sqlbi.com")]
    [InlineData("file://www.sqlbi.com/share/tool.exe")]
    [InlineData(@"C:\Windows\System32\calc.exe")]
    [InlineData("#")]
    [InlineData("www.sqlbi.com")]
    public void Contains_ReturnsFalseForOtherAddresses(string address)
    {
        Assert.False(TrustedSites.Contains(new Uri(address, UriKind.RelativeOrAbsolute)));
    }
}
