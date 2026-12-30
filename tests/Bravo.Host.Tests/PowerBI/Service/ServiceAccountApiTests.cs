using System;
using System.Collections.Concurrent;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Bravo.Core.PowerBI.Service;
using Bravo.Tests.Shared;
using Microsoft.AspNetCore.Mvc;
using Xunit;

namespace Bravo.Host.Tests.PowerBI.Service;

public sealed class ServiceAccountApiTests : IAsyncLifetime
{
    private const string AccountPath = "/api/power-bi/service/account";
    private const string DiscoverPath = "/api/power-bi/service/clouds/discover";
    private const string Email = "user@contoso.com";

    private readonly FakeServiceAuthenticator _authenticator = new();
    private readonly FakeServiceHandler _handler = new();
    private BravoHostFixture _fixture = null!;

    private static CancellationToken CancellationToken => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        _fixture = await BravoHostFixture.StartAsync(serviceAuthenticator: _authenticator, serviceHandler: _handler);
    }

    public async ValueTask DisposeAsync()
    {
        await _fixture.DisposeAsync();
    }

    [Theory]
    [InlineData("GET", AccountPath)]
    [InlineData("DELETE", AccountPath)]
    [InlineData("GET", $"{AccountPath}/photo")]
    [InlineData("POST", $"{AccountPath}/sign-in")]
    [InlineData("POST", DiscoverPath)]
    public async Task Api_RequiresApiKey(string method, string path)
    {
        using var request = new HttpRequestMessage(new HttpMethod(method), path);

        using var response = await _fixture.AnonymousClient.SendAsync(request, CancellationToken);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task DiscoverClouds_ReturnsNamesWithoutAddresses()
    {
        _handler.Clouds = ["GlobalCloud", "USGovCloud"];

        using var response = await PostAsync(DiscoverPath, new { email = Email });

        await AssertJsonAsync(
            """
            [
                { "name": "GlobalCloud", "description": "Power BI" },
                { "name": "USGovCloud", "description": "Power BI for US Government" }
            ]
            """,
            response);
    }

    [Fact]
    public async Task DiscoverClouds_ReportsUnknownAccount()
    {
        using var response = await PostAsync(DiscoverPath, new { email = "unknown@contoso.com" });

        await AssertProblemAsync("account-not-found", response);
    }

    [Fact]
    public async Task GetAccount_ReturnsNoContentWithoutAccount()
    {
        using var response = await _fixture.Client.GetAsync(AccountPath, CancellationToken);
        using var photoResponse = await _fixture.Client.GetAsync($"{AccountPath}/photo", CancellationToken);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, photoResponse.StatusCode);
    }

    [Fact]
    public async Task SignIn_ReturnsAccount()
    {
        const string Expected =
            """
            {
                "email": "user@contoso.com",
                "username": "Contoso User",
                "cloudName": "GlobalCloud",
                "clouds": [{ "name": "GlobalCloud", "description": "Power BI" }],
                "isSignedIn": true
            }
            """;

        using var signInResponse = await SignInAsync();
        using var accountResponse = await _fixture.Client.GetAsync(AccountPath, CancellationToken);

        await AssertJsonAsync(Expected, signInResponse);
        await AssertJsonAsync(Expected, accountResponse);
    }

    [Fact]
    public async Task GetPhoto_ReturnsDataUrl()
    {
        using var signInResponse = await SignInAsync();

        using var response = await _fixture.Client.GetAsync($"{AccountPath}/photo", CancellationToken);

        var photo = await response.ReadJsonAsync();
        var data = Convert.ToBase64String(FakeServiceHandler.PhotoData);
        Assert.Equal($"data:image/gif;base64,{data}", (string?)photo["dataUrl"]);
    }

    [Fact]
    public async Task SignIn_ReturnsReasonOfFailure()
    {
        const string Reason = "AADSTS50105: The administrator has blocked this account.";
        _authenticator.Error = ServiceErrors.SignInFailed(new InvalidOperationException(Reason));

        using var response = await SignInAsync();

        var problem = await AssertProblemAsync("sign-in-failed", response);
        Assert.Equal(Reason, problem.Detail);
    }

    [Fact]
    public async Task SignIn_ReturnsNoContentWhenUserCancels()
    {
        _authenticator.Error = ServiceErrors.SignInCanceled;

        using var response = await SignInAsync();

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
    }

    [Fact]
    public async Task SignIn_ClosesWindowWhenPageStopsWaiting()
    {
        _authenticator.IsWindowOpen = true;
        using var cancellation = new CancellationTokenSource();
        var signIn = SignInAsync(cancellation.Token);
        await WaitForWindowAsync();

        await cancellation.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => signIn);
        await Wait.UntilAsync(() => !_authenticator.IsWindowOpen);
        // A new sign-in can start at once.
        using var response = await SignInAsync();
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task SignIn_ClosesWindowWhenBravoCloses()
    {
        _authenticator.IsWindowOpen = true;
        var signIn = SignInAsync();
        await WaitForWindowAsync();

        await _fixture.StopAsync().WaitAsync(TimeSpan.FromSeconds(4), CancellationToken);

        Assert.False(_authenticator.IsWindowOpen);
        using var response = await signIn;
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
    }

    [Fact]
    public async Task SignOut_ForgetsAccount()
    {
        using var signInResponse = await SignInAsync();

        using var response = await _fixture.Client.DeleteAsync(AccountPath, CancellationToken);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        using var accountResponse = await _fixture.Client.GetAsync(AccountPath, CancellationToken);
        Assert.Equal(HttpStatusCode.NoContent, accountResponse.StatusCode);
    }

    [Fact]
    public async Task Api_NeverReturnsTokens()
    {
        var bodies = new ConcurrentBag<string>();
        await ReadAsync(PostAsync(DiscoverPath, new { email = Email }));
        await ReadAsync(SignInAsync());
        await ReadAsync(_fixture.Client.GetAsync(AccountPath, CancellationToken));
        await ReadAsync(_fixture.Client.GetAsync($"{AccountPath}/photo", CancellationToken));
        // Also when something fails while Bravo is using a token.
        _handler.Cluster = () => throw new HttpRequestException(HttpRequestError.ConnectionError);
        await ReadAsync(SignInAsync());
        _handler.Cluster = () => new HttpResponseMessage(HttpStatusCode.Unauthorized);
        await ReadAsync(SignInAsync());

        Assert.Equal(6, bodies.Count);
        Assert.Contains(bodies, body => body.Contains("exception"));
        Assert.All(bodies, body =>
        {
            Assert.DoesNotContain("token-of-", body);
            Assert.DoesNotContain("tokenCache", body, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("Bearer", body);
        });

        async Task ReadAsync(Task<HttpResponseMessage> request)
        {
            using var response = await request;
            bodies.Add(await response.Content.ReadAsStringAsync(CancellationToken));
        }
    }

    [Fact]
    public async Task SignIn_KeepsAccountInOneFile()
    {
        using var response = await SignInAsync();

        var folder = Path.GetDirectoryName(_fixture.SettingsPath)!;
        Assert.Equal(["powerbi-account.bin"], Directory.GetFiles(folder).Select(Path.GetFileName));
    }

    private static async Task AssertJsonAsync(string expected, HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var json = await response.Content.ReadAsStringAsync(CancellationToken);
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(expected), JsonNode.Parse(json)), json);
    }

    private static async Task<ProblemDetails> AssertProblemAsync(string code, HttpResponseMessage response)
    {
        var problem = await response.ReadProblemAsync(HttpStatusCode.BadRequest);
        Assert.Equal($"https://docs.sqlbi.com/bravo/problems/power-bi/service/{code}", problem.Type);

        return problem;
    }

    private Task<HttpResponseMessage> PostAsync(string path, object body)
    {
        return _fixture.Client.PostAsJsonAsync(path, body, CancellationToken);
    }

    private Task<HttpResponseMessage> SignInAsync(CancellationToken? cancellationToken = null)
    {
        return _fixture.Client.PostAsJsonAsync(
            $"{AccountPath}/sign-in",
            new { email = Email, cloudName = "GlobalCloud" },
            cancellationToken ?? CancellationToken);
    }

    private Task WaitForWindowAsync()
    {
        return Wait.UntilAsync(() => _authenticator.Requests.Count > 0);
    }
}
