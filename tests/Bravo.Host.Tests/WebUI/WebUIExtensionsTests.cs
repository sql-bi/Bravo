using System;
using System.IO;
using System.Net;
using System.Net.Mime;
using System.Threading.Tasks;
using Bravo.Host.Hosting;
using Microsoft.Net.Http.Headers;
using Xunit;

namespace Bravo.Host.Tests.WebUI;

public sealed class WebUIExtensionsTests(BravoApplicationFixture fixture) : IDisposable
{
    private readonly DirectoryInfo _pages = Directory.CreateTempSubdirectory();

    private readonly DirectoryInfo _bundle = Directory.CreateTempSubdirectory();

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

    [Fact]
    public async Task WebRootPaths_ServeFilesFromEachFolder()
    {
        WriteFile(_pages, "index.html", "<title>From the sources</title>");
        WriteFile(_bundle, "js/main.js", "// The bundle");

        await using var app = await StartWithWebRootPathsAsync();
        using var client = BravoApplicationFixture.CreateClient(app, withToken: false);

        Assert.Contains("From the sources", await client.GetStringAsync("/", TestContext.Current.CancellationToken));
        Assert.Equal(
            "// The bundle",
            await client.GetStringAsync("/js/main.js", TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task WebRootPaths_ServeAChangedFile_WithoutRestart()
    {
        WriteFile(_bundle, "js/main.js", "// The first build");

        await using var app = await StartWithWebRootPathsAsync();
        using var client = BravoApplicationFixture.CreateClient(app, withToken: false);
        Assert.Equal(
            "// The first build",
            await client.GetStringAsync("/js/main.js", TestContext.Current.CancellationToken));

        WriteFile(_bundle, "js/main.js", "// The second build");

        Assert.Equal(
            "// The second build",
            await client.GetStringAsync("/js/main.js", TestContext.Current.CancellationToken));
    }

    public void Dispose()
    {
        _pages.Delete(recursive: true);
        _bundle.Delete(recursive: true);
    }

    private static void WriteFile(DirectoryInfo folder, string path, string content)
    {
        var file = new FileInfo(Path.Combine(folder.FullName, path));
        file.Directory?.Create();

        File.WriteAllText(file.FullName, content);
    }

    private Task<BravoApplication> StartWithWebRootPathsAsync() =>
        BravoApplicationFixture.StartApplicationAsync(new BravoApplicationOptions
        {
            WebRootPaths = [_pages.FullName, _bundle.FullName],
        });
}
