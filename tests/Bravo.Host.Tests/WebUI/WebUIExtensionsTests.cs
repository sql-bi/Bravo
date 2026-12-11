using System.Net;
using System.Net.Mime;
using System.Threading.Tasks;
using Microsoft.Net.Http.Headers;
using Xunit;

namespace Bravo.Host.Tests.WebUI;

public sealed class WebUIExtensionsTests(BravoApplicationFixture fixture)
{
    [Fact]
    public async Task Root_ReturnsThePage_WithoutToken()
    {
        using var response = await fixture.AnonymousClient.GetAsync("/", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(MediaTypeNames.Text.Html, response.Content.Headers.ContentType?.MediaType);

        var page = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.Contains("<title>Bravo for Power BI</title>", page);
    }

    [Fact]
    public async Task Root_ReturnsThePage_WithContentSecurityPolicy()
    {
        using var response = await fixture.AnonymousClient.GetAsync("/", TestContext.Current.CancellationToken);

        var policy = Assert.Single(response.Headers.GetValues(HeaderNames.ContentSecurityPolicy));
        Assert.StartsWith("default-src 'none';", policy);
        Assert.Contains("connect-src 'self';", policy);
    }

    [Fact]
    public async Task StaticFile_IsServed_WithoutToken()
    {
        using var response = await fixture.AnonymousClient.GetAsync(
            "/favicons/icon-228.png", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(MediaTypeNames.Image.Png, response.Content.Headers.ContentType?.MediaType);
    }
}
