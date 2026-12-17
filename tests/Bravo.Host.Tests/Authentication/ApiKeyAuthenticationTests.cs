using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Mvc;
using Xunit;

namespace Bravo.Host.Tests.Authentication;

public sealed class ApiKeyAuthenticationTests(BravoHostFixture fixture)
{
    private readonly BravoHostFixture _fixture = fixture;

    [Fact]
    public async Task GetApplication_RefusesRequestWithoutApiKey()
    {
        // A page of another site, a page that another program on this computer serves and another user's program
        // can all send this request, but none of them knows the key.
        using var response = await _fixture.AnonymousClient.GetAsync(
            "/api/application",
            TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("Bearer", response.Headers.WwwAuthenticate.ToString());
    }

    [Theory]
    [InlineData("Bearer {0}0")]
    [InlineData("Basic {0}")]
    [InlineData("{0}")]
    public async Task GetApplication_RefusesWrongAuthorization(string authorization)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/application");
        request.Headers.TryAddWithoutValidation("Authorization", string.Format(authorization, _fixture.ApiKey));

        using var response = await _fixture.AnonymousClient.SendAsync(request, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Theory]
    [InlineData(null)]
    // What the page sends when it has no key.
    [InlineData("Bearer null")]
    [InlineData("Bearer {0}0")]
    public async Task GetApplication_ReturnsProblemWhenApiKeyIsMissingOrWrong(string? authorization)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/application");
        if (authorization is not null)
        {
            request.Headers.TryAddWithoutValidation("Authorization", string.Format(authorization, _fixture.ApiKey));
        }

        using var response = await _fixture.AnonymousClient.SendAsync(request, cancellationToken);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("Bearer", response.Headers.WwwAuthenticate.ToString());
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        var problem = await response.Content.ReadFromJsonAsync<ProblemDetails>(cancellationToken);
        Assert.NotNull(problem);
        Assert.Equal((int)HttpStatusCode.Unauthorized, problem.Status);
        Assert.Contains("traceId", problem.Extensions);
    }

    [Fact]
    public async Task GetApplication_RefusesApiKeyOfAnotherHost()
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/application");
        request.Headers.TryAddWithoutValidation("Authorization", $"Bearer {new BravoHostOptions().ApiKey}");

        using var response = await _fixture.AnonymousClient.SendAsync(request, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Theory]
    // A browser sends 127.0.0.1's cookies with the requests of any page, whichever port set them.
    [InlineData("/api/application", "key={0}")]
    [InlineData("/api/application?key={0}", null)]
    public async Task GetApplication_RefusesApiKeyOutsideAuthorizationHeader(string path, string? cookie)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, string.Format(path, _fixture.ApiKey));
        if (cookie is not null)
        {
            request.Headers.Add("Cookie", string.Format(cookie, _fixture.ApiKey));
        }

        using var response = await _fixture.AnonymousClient.SendAsync(request, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Options_RefusesPreflightFromAnotherOrigin()
    {
        // Before a page of another origin can send the Authorization header, the browser asks the host with this
        // request, and it sends the page's request only if the answer allows that origin.
        using var request = new HttpRequestMessage(HttpMethod.Options, "/api/application");
        request.Headers.Add("Origin", "https://attacker.example");
        request.Headers.Add("Access-Control-Request-Method", "GET");
        request.Headers.Add("Access-Control-Request-Headers", "authorization");

        using var response = await _fixture.AnonymousClient.SendAsync(request, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.MethodNotAllowed, response.StatusCode);
        Assert.False(response.Headers.Contains("Access-Control-Allow-Origin"));
    }

    [Theory]
    [InlineData("/")]
    [InlineData("/js/main.js")]
    public async Task Get_DoesNotRevealApiKey(string path)
    {
        var content = await _fixture.AnonymousClient.GetStringAsync(path, TestContext.Current.CancellationToken);

        Assert.DoesNotContain(_fixture.ApiKey, content);
    }
}
