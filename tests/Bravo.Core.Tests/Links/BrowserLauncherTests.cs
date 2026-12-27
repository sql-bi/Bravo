using System;
using Bravo.Core.Links;
using Xunit;

namespace Bravo.Core.Tests.Links;

public sealed class BrowserLauncherTests
{
    [Theory]
    [InlineData("https://sqlbi.example")]
    [InlineData(@"C:\no-such-folder\tool.exe")]
    [InlineData("#")]
    public void Launch_RefusesOtherSites(string address)
    {
        var result = new BrowserLauncher().Launch(new Uri(address, UriKind.RelativeOrAbsolute));

        Assert.Equal("links/untrusted-site", result.Error?.Code);
    }
}
