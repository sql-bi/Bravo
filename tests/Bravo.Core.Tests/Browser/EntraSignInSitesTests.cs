using System;
using Bravo.Core.Browser;
using Xunit;

namespace Bravo.Core.Tests.Browser;

public sealed class EntraSignInSitesTests
{
    private static readonly Uri s_authority = new("https://login.bravo.test/common");

    [Theory]
    [InlineData("https://login.bravo.test/common/oauth2/v2.0/authorize?client_id=1")]
    [InlineData("https://LOGIN.BRAVO.TEST/organizations/oauth2/v2.0/authorize")]
    public void Contains_UrlOnAuthorityHost_ReturnsTrue(string url)
    {
        Assert.True(EntraSignInSites.Contains(new Uri(url), s_authority));
    }

    // When the authority is an alias of a cloud's sign-in host, the sign-in library redirects the user to that
    // host.
    [Theory]
    [InlineData("https://login.microsoftonline.com/common/oauth2/v2.0/authorize")]
    [InlineData("https://login.microsoftonline.us/common/oauth2/v2.0/authorize")]
    [InlineData("https://login.partner.microsoftonline.cn/common/oauth2/v2.0/authorize")]
    public void Contains_UrlOnMicrosoftCloudSignInHost_ReturnsTrue(string url)
    {
        Assert.True(EntraSignInSites.Contains(new Uri(url), s_authority));
    }

    [Theory]
    [InlineData("http://login.bravo.test/common/oauth2/v2.0/authorize")]
    [InlineData("https://attacker.test/common/oauth2/v2.0/authorize")]
    [InlineData("https://login.bravo.test.attacker.test/")]
    [InlineData("https://evil.login.microsoftonline.com/")]
    [InlineData("https://login.microsoftonline.com.attacker.test/")]
    [InlineData("https://localhost/")]
    [InlineData("https://127.0.0.1/")]
    [InlineData("file:///C:/Windows/System32/calc.exe")]
    [InlineData("ms-settings:privacy")]
    public void Contains_AnyOtherUrl_ReturnsFalse(string url)
    {
        Assert.False(EntraSignInSites.Contains(new Uri(url), s_authority));
    }

    // An authority that isn't HTTPS doesn't make its host trusted.
    [Fact]
    public void Contains_AuthorityIsNotHttps_ReturnsFalse()
    {
        var authority = new Uri("http://login.bravo.test/common");

        Assert.False(EntraSignInSites.Contains(new Uri("https://login.bravo.test/common/oauth2/v2.0/authorize"), authority));
    }

    [Fact]
    public void Contains_RelativeUrl_ReturnsFalse()
    {
        Assert.False(EntraSignInSites.Contains(new Uri("/common/oauth2/v2.0/authorize", UriKind.Relative), s_authority));
    }
}
