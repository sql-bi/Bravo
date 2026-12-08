using System;
using Bravo.Platform.Windows.Browser;
using Xunit;

namespace Bravo.Platform.Windows.Tests.Browser;

// A URL on a trusted site would open the default browser on the machine that runs the tests, so only the URLs
// that the launcher rejects are tested.
public sealed class DefaultBrowserLauncherTests
{
    [Theory]
    [InlineData("https://attacker.test/")]
    [InlineData("file:///C:/Windows/System32/calc.exe")]
    [InlineData("http://localhost/")]
    public void Open_UrlThatIsNotOnATrustedSite_ThrowsArgumentException(string url)
    {
        var launcher = new DefaultBrowserLauncher();

        Assert.Throws<ArgumentException>(() => launcher.Open(new Uri(url)));
    }

    // A Microsoft Entra ID sign-in page isn't on a trusted site, so a link in the web UI can't open one.
    [Fact]
    public void Open_EntraSignInPage_ThrowsArgumentException()
    {
        var launcher = new DefaultBrowserLauncher();

        Assert.Throws<ArgumentException>(
            () => launcher.Open(new Uri("https://login.microsoftonline.com/common/oauth2/v2.0/authorize")));
    }

    // A trusted site isn't a sign-in page either.
    [Theory]
    [InlineData("https://attacker.test/common/oauth2/v2.0/authorize")]
    [InlineData("http://login.bravo.test/common/oauth2/v2.0/authorize")]
    [InlineData("https://sqlbi.com/")]
    [InlineData("file:///C:/Windows/System32/calc.exe")]
    public void OpenSignInPage_UrlThatIsNotASignInPage_ThrowsArgumentException(string url)
    {
        var launcher = new DefaultBrowserLauncher();

        Assert.Throws<ArgumentException>(
            () => launcher.OpenSignInPage(new Uri(url), new Uri("https://login.bravo.test/common")));
    }
}
