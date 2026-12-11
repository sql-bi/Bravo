using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Threading.Tasks;
using Xunit;

namespace Bravo.Host.Tests.Authentication;

public sealed class ApiTokenAuthenticationHandlerTests(BravoApplicationFixture fixture)
{
    [Fact]
    public async Task Request_WithToken_IsAuthorized()
    {
        using var response = await fixture.Client.GetAsync(
            BravoApplicationFixture.AnyApiRoute, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Request_WithoutToken_IsChallenged()
    {
        using var response = await fixture.AnonymousClient.GetAsync(
            BravoApplicationFixture.AnyApiRoute, TestContext.Current.CancellationToken);

        await ProblemDetailsAssert.IsProblemAsync(response, HttpStatusCode.Unauthorized);
        Assert.Equal("Bearer", Assert.Single(response.Headers.WwwAuthenticate).Scheme);
    }

    [Fact]
    public async Task Request_WithWrongToken_IsUnauthorized()
    {
        using var response = await SendAsync(new AuthenticationHeaderValue("Bearer", "not-the-token"));

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Request_WithTokenUnderAnotherScheme_IsUnauthorized()
    {
        using var response = await SendAsync(new AuthenticationHeaderValue("Basic", fixture.App.ApiToken));

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Request_WithTokenInQueryString_IsUnauthorized()
    {
        var requestUri = $"{BravoApplicationFixture.AnyApiRoute}?token={fixture.App.ApiToken}";

        using var response = await fixture.AnonymousClient.GetAsync(requestUri, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    private async Task<HttpResponseMessage> SendAsync(AuthenticationHeaderValue authorization)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, BravoApplicationFixture.AnyApiRoute);
        request.Headers.Authorization = authorization;

        return await fixture.AnonymousClient.SendAsync(request, TestContext.Current.CancellationToken);
    }
}
