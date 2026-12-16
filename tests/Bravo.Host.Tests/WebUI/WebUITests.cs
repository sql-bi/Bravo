using System.Net;
using System.Threading.Tasks;
using Xunit;

namespace Bravo.Host.Tests.WebUI;

public sealed class WebUITests(BravoHostFixture fixture)
{
    private readonly BravoHostFixture _fixture = fixture;

    [Theory]
    [InlineData("/", "text/html")]
    [InlineData("/js/main.js", "text/javascript")]
    [InlineData("/css/main.css", "text/css")]
    [InlineData("/fonts/bravo.woff", "application/font-woff")]
    [InlineData("/images/bravo-shadows.svg", "image/svg+xml")]
    public async Task Get_ServesBuiltWebUI(string path, string mediaType)
    {
        // A browser loads the page's files without the API key: only the page's script can send it.
        using var response = await _fixture.AnonymousClient.GetAsync(path, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(mediaType, response.Content.Headers.ContentType?.MediaType);
    }

    [Theory]
    [InlineData("/")]
    [InlineData("/js/main.js")]
    public async Task Get_TellsBrowserNotToReuseCachedFileWithoutAsking(string path)
    {
        using var response = await _fixture.AnonymousClient.GetAsync(path, TestContext.Current.CancellationToken);

        Assert.Equal("no-cache", response.Headers.CacheControl?.ToString());
    }
}
