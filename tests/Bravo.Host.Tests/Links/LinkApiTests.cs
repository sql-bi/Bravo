using System;
using System.ComponentModel;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Threading.Tasks;
using Bravo.Core.Links;
using Bravo.Tests.Shared;
using Xunit;

namespace Bravo.Host.Tests.Links;

public sealed class LinkApiTests : IAsyncLifetime
{
    private const string OpenPath = "/api/links/open";

    private readonly FakeBrowserLauncher _browserLauncher = new();
    private BravoHostFixture _fixture = null!;

    public async ValueTask InitializeAsync()
    {
        _fixture = await BravoHostFixture.StartAsync(browserLauncher: _browserLauncher);
    }

    public async ValueTask DisposeAsync()
    {
        await _fixture.DisposeAsync();
    }

    [Fact]
    public async Task Open_OpensBrowser()
    {
        // Longer than the 8 KB that a request line can have, which Bravo 1.x used for the address.
        var address = $"https://www.daxformatter.com/?fx=Margin%20%3D%20%22{new string('A', 20_000)}%22&r=Auto";

        using var response = await PostAsync(_fixture.Client, address);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal([new Uri(address)], _browserLauncher.Addresses);
        Assert.Equal(address, _browserLauncher.Addresses[0].AbsoluteUri);
    }

    [Fact]
    public async Task Open_ReturnsWhyLinkCannotBeOpened()
    {
        _browserLauncher.Result = LinkErrors.OpenFailed(new Win32Exception(5));

        using var response = await PostAsync(_fixture.Client, "https://www.sqlbi.com");

        var problem = await response.ReadProblemAsync(HttpStatusCode.BadRequest);
        Assert.Equal("https://docs.sqlbi.com/bravo/problems/links/open-failed", problem.Type);
    }

    [Fact]
    public async Task Open_RefusesRequestWithoutApiKey()
    {
        using var response = await PostAsync(_fixture.AnonymousClient, "https://www.sqlbi.com");

        await response.ReadProblemAsync(HttpStatusCode.Unauthorized);
        Assert.Empty(_browserLauncher.Addresses);
    }

    private static Task<HttpResponseMessage> PostAsync(HttpClient client, string address)
    {
        return client.PostAsJsonAsync(OpenPath, new { address }, TestContext.Current.CancellationToken);
    }
}
