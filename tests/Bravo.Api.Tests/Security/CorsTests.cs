using System;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Builder;
using Xunit;

namespace Bravo.Api.Tests.Security;

/// <summary>
/// A browser lets a page read a response only if the <c>Access-Control-Allow-Origin</c> header contains the
/// origin of the page. The API sends that header for its allowed origins and for no others.
/// </summary>
public sealed class CorsTests
{
    private const string Route = "/application";
    private const string AllowOrigin = "Access-Control-Allow-Origin";

    [Fact]
    public async Task Preflight_FromAnAllowedOrigin_AllowsTheHeadersThatTheWebUISends()
    {
        await using var api = await TestApi.StartAsync();
        using var client = api.CreateAnonymousClient();
        using var request = CreatePreflight(TestApi.AllowedOrigin, HttpMethod.Put, "authorization,content-type");

        using var response = await client.SendAsync(request, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal(TestApi.AllowedOrigin, response.Headers.GetValues(AllowOrigin).Single());
        Assert.Equal("Authorization,Content-Type", response.Headers.GetValues("Access-Control-Allow-Headers").Single());
    }

    // Chromium browsers cache a preflight response for at most two hours.
    [Fact]
    public async Task Preflight_FromAnAllowedOrigin_CanBeCachedForTwoHours()
    {
        await using var api = await TestApi.StartAsync();
        using var client = api.CreateAnonymousClient();
        using var request = CreatePreflight(TestApi.AllowedOrigin, HttpMethod.Get, "authorization");

        using var response = await client.SendAsync(request, TestContext.Current.CancellationToken);

        Assert.Equal("7200", response.Headers.GetValues("Access-Control-Max-Age").Single());
    }

    [Fact]
    public async Task Preflight_FromAnUnknownOrigin_AllowsNothing()
    {
        await using var api = await TestApi.StartAsync();
        using var client = api.CreateAnonymousClient();
        using var request = CreatePreflight("https://unknown.example", HttpMethod.Put, "authorization");

        using var response = await client.SendAsync(request, TestContext.Current.CancellationToken);

        Assert.False(response.Headers.Contains(AllowOrigin));
    }

    [Fact]
    public async Task Preflight_ForAHeaderThatIsNotListed_AllowsOnlyTheListedHeaders()
    {
        await using var api = await TestApi.StartAsync();
        using var client = api.CreateAnonymousClient();
        using var request = CreatePreflight(TestApi.AllowedOrigin, HttpMethod.Get, "x-custom");

        using var response = await client.SendAsync(request, TestContext.Current.CancellationToken);

        Assert.Equal("Authorization,Content-Type", response.Headers.GetValues("Access-Control-Allow-Headers").Single());
    }

    [Fact]
    public async Task Request_FromAnAllowedOrigin_SucceedsWithoutAllowingCredentials()
    {
        await using var api = await TestApi.StartAsync();
        using var request = new HttpRequestMessage(HttpMethod.Get, Route);
        request.Headers.Add("Origin", TestApi.AllowedOrigin);

        using var response = await api.Client.SendAsync(request, TestContext.Current.CancellationToken);

        Assert.Equal(TestApi.AllowedOrigin, response.Headers.GetValues(AllowOrigin).Single());
        Assert.False(response.Headers.Contains("Access-Control-Allow-Credentials"));
    }

    [Fact]
    public async Task Request_FromAnUnknownOrigin_SucceedsWithoutNamingTheOrigin()
    {
        await using var api = await TestApi.StartAsync();
        using var request = new HttpRequestMessage(HttpMethod.Get, Route);
        request.Headers.Add("Origin", "https://unknown.example");

        using var response = await api.Client.SendAsync(request, TestContext.Current.CancellationToken);

        Assert.False(response.Headers.Contains(AllowOrigin));
    }

    // Without the header, the page couldn't read the problem details for the error.
    [Theory]
    [InlineData(Route)]
    [InlineData("/test/unexpected")]
    public async Task ErrorResponse_ToAnAllowedOrigin_NamesTheOrigin(string route)
    {
        await using var api = await TestApi.StartAsync(routes => routes.MapGet("/test/unexpected", ThrowUnexpected));
        using var client = api.CreateAnonymousClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, route);
        request.Headers.Add("Origin", TestApi.AllowedOrigin);

        using var response = await client.SendAsync(request, TestContext.Current.CancellationToken);

        Assert.False(response.IsSuccessStatusCode);
        Assert.Equal(TestApi.AllowedOrigin, response.Headers.GetValues(AllowOrigin).Single());
    }

    private static HttpRequestMessage CreatePreflight(string origin, HttpMethod method, string headers)
    {
        var request = new HttpRequestMessage(HttpMethod.Options, Route);
        request.Headers.Add("Origin", origin);
        request.Headers.Add("Access-Control-Request-Method", method.Method);
        request.Headers.Add("Access-Control-Request-Headers", headers);
        return request;
    }

    private static string ThrowUnexpected()
    {
        throw new InvalidOperationException("Not expected.");
    }
}
