using System.Net;
using System.Net.Http.Headers;
using Xunit;

namespace Bravo.Host.Tests.Authentication;

public sealed class ApiTokenAuthenticationHandlerTests(HostFixture host)
{
    private const string AnyApiRoute = "/api/bootstrap";

    [Fact]
    public async Task Request_WithToken_Succeeds()
    {
        using var response = await host.Client.GetAsync(AnyApiRoute, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Request_WithoutToken_IsChallenged()
    {
        using var response = await host.AnonymousClient.GetAsync(AnyApiRoute, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("Bearer", Assert.Single(response.Headers.WwwAuthenticate).Scheme);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
    }

    [Theory]
    [InlineData("Bearer", "not-the-token")]
    [InlineData("Basic", null)]
    public async Task Request_WithWrongCredentials_IsUnauthorized(string scheme, string? parameter)
    {
        // When the parameter is null, send the real token with the wrong scheme.
        using var request = new HttpRequestMessage(HttpMethod.Get, AnyApiRoute);
        request.Headers.Authorization = new AuthenticationHeaderValue(scheme, parameter ?? host.Token);

        using var response = await host.AnonymousClient.SendAsync(request, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Request_WithTokenInQueryString_IsUnauthorized()
    {
        var requestUri = $"{AnyApiRoute}?token={host.Token}";

        using var response = await host.AnonymousClient.GetAsync(requestUri, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }
}
