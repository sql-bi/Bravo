using Bravo.Desktop.WebView;
using Xunit;

namespace Bravo.Desktop.Tests.WebView;

public sealed class WebViewManagerAppOriginTests
{
    // The web UI keeps data in localStorage under this origin, so a change would lose every user's data.
    [Fact]
    public void AppOrigin_Value_IsTheReservedHostNameOverHttps()
    {
        Assert.Equal("https://bravo.invalid", WebViewManager.AppOrigin);
    }

    [Theory]
    [InlineData("https://bravo.invalid")]
    [InlineData("https://bravo.invalid/")]
    [InlineData("https://bravo.invalid/index.html")]
    [InlineData("https://bravo.invalid/js/main.js?v=1#top")]
    [InlineData("https://BRAVO.invalid/index.html")]
    [InlineData("https://bravo.invalid:443/index.html")]
    public void IsAppOrigin_UrlInTheAppOrigin_ReturnsTrue(string url)
    {
        Assert.True(WebViewManager.IsAppOrigin(url));
    }

    [Theory]
    [InlineData("http://bravo.invalid/index.html")]
    [InlineData("https://bravo.invalid:8443/index.html")]
    [InlineData("https://bravo.invalid.example.com/index.html")]
    [InlineData("https://www.bravo.invalid/index.html")]
    [InlineData("https://bravo.invalid@example.com/index.html")]
    [InlineData("https://example.com/?next=https://bravo.invalid/")]
    [InlineData("blob:https://bravo.invalid/0d6c6e0e-6d0b-4a6b-9a53-2b1b2f3c4d5e")]
    [InlineData("data:text/html,<p>bravo.invalid</p>")]
    [InlineData("file:///C:/Windows/win.ini")]
    [InlineData("about:blank")]
    [InlineData("/index.html")]
    [InlineData("")]
    [InlineData(null)]
    public void IsAppOrigin_AnyOtherUrl_ReturnsFalse(string? url)
    {
        Assert.False(WebViewManager.IsAppOrigin(url));
    }
}
