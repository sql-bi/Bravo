using System.Net;
using System.Threading.Tasks;
using Xunit;

namespace Bravo.Host.Tests.WebUI;

public sealed class WebUITests(BravoHostFixture fixture)
{
    [Theory]
    [InlineData("/", "text/html")]
    [InlineData("/js/main.js", "text/javascript")]
    [InlineData("/css/main.css", "text/css")]
    [InlineData("/fonts/bravo.woff", "application/font-woff")]
    [InlineData("/images/bravo-shadows.svg", "image/svg+xml")]
    public async Task Get_ServesBuiltWebUI(string path, string mediaType)
    {
        using var response = await fixture.Client.GetAsync(path, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(mediaType, response.Content.Headers.ContentType?.MediaType);
    }

    [Theory]
    [InlineData("/")]
    [InlineData("/js/main.js")]
    public async Task Get_TellsBrowserNotToReuseCachedFileWithoutAsking(string path)
    {
        using var response = await fixture.Client.GetAsync(path, TestContext.Current.CancellationToken);

        Assert.Equal("no-cache", response.Headers.CacheControl?.ToString());
    }
}
