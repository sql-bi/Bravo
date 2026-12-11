using System.Net;
using Xunit;

namespace Bravo.Host.Tests.WebUI;

public sealed class WebUIExtensionsTests(HostFixture host)
{
    [Fact]
    public async Task Root_ReturnsThePage_WithoutToken()
    {
        using var response = await host.AnonymousClient.GetAsync("/", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("text/html", response.Content.Headers.ContentType?.MediaType);

        var page = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.Contains("<div class=\"root\">", page);
    }

    [Fact]
    public async Task Root_ReturnsThePage_WithContentSecurityPolicy()
    {
        using var response = await host.AnonymousClient.GetAsync("/", TestContext.Current.CancellationToken);

        var policy = Assert.Single(response.Headers.GetValues("Content-Security-Policy"));
        Assert.StartsWith("default-src 'self';", policy);
    }

    [Fact]
    public async Task StaticFile_IsServed_WithoutToken()
    {
        var requestUri = "/favicons/icon-228.png";

        using var response = await host.AnonymousClient.GetAsync(requestUri, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("image/png", response.Content.Headers.ContentType?.MediaType);
    }
}
