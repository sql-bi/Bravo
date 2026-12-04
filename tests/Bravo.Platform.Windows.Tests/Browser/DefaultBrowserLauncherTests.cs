using System;
using Bravo.Platform.Windows.Browser;
using Xunit;

namespace Bravo.Platform.Windows.Tests.Browser;

// A URL on a trusted site would open the default browser of the machine, so only the rejected URLs are tested.
public sealed class DefaultBrowserLauncherTests
{
    [Theory]
    [InlineData("https://attacker.test/")]
    [InlineData("file:///C:/Windows/System32/calc.exe")]
    [InlineData("http://localhost/")]
    public void Open_AddressThatIsNotOnATrustedSite_ThrowsAndStartsNothing(string address)
    {
        var launcher = new DefaultBrowserLauncher();

        Assert.Throws<ArgumentException>(() => launcher.Open(new Uri(address)));
    }

    // A Microsoft Entra ID sign-in page is not on a trusted site. Only OpenSignInPage opens one.
    [Fact]
    public void Open_EntraSignInPage_ThrowsArgumentException()
    {
        var launcher = new DefaultBrowserLauncher();

        Assert.Throws<ArgumentException>(
            () => launcher.Open(new Uri("https://login.microsoftonline.com/common/oauth2/v2.0/authorize")));
    }

    [Theory]
    [InlineData("https://attacker.test/common/oauth2/v2.0/authorize")]
    [InlineData("http://login.bravo.test/common/oauth2/v2.0/authorize")]
    [InlineData("https://sqlbi.com/")]
    [InlineData("file:///C:/Windows/System32/calc.exe")]
    public void OpenSignInPage_AddressNotOnAuthority_ThrowsArgumentException(string address)
    {
        var launcher = new DefaultBrowserLauncher();
        var authority = new Uri("https://login.bravo.test/common");

        Assert.Throws<ArgumentException>(() => launcher.OpenSignInPage(new Uri(address), authority));
    }
}
