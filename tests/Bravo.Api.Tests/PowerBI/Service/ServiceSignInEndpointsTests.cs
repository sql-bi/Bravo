using System;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Bravo.Core.Errors;
using Bravo.Core.PowerBI.Service;
using NSubstitute;
using Xunit;

namespace Bravo.Api.Tests.PowerBI.Service;

public sealed class ServiceSignInEndpointsTests
{
    private const string SignOutRoute = "/power-bi/service/account/sign-out";
    private const string SemanticModelsRoute = "/power-bi/service/semantic-models";

    private const string SignedInResponse = """
        { "account": { "id": "account-id", "userPrincipalName": "user@bravo.test", "displayName": "Test User" } }
        """;

    [Fact]
    public async Task SignIn_CachedTokensValid_ReturnsAccountWithoutPrompt()
    {
        await using var api = await TestApi.StartAsync();
        TestServiceAccount.SetUpKnownAccount(api);
        TestServiceAccount.SetUpSilentSignIn(api, TestServiceAccount.CreateSuccessfulAttempt());

        using var response = await PostSignInAsync(api);

        await response.AssertOkJsonAsync(SignedInResponse);
        await AssertNoInteractiveSignInAsync(api);
    }

    [Fact]
    public async Task SignIn_UserSignsInInteractively_ReturnsAccount()
    {
        await using var api = await TestApi.StartAsync();
        TestServiceAccount.SetUpKnownAccount(api);
        TestServiceAccount.SetUpInteractionRequired(api);
        SetUpInteractiveSignIn(api, Task.FromResult(TestServiceAccount.CreateSuccessfulAttempt()));

        using var response = await PostSignInAsync(api);

        await response.AssertOkJsonAsync(SignedInResponse);
    }

    [Fact]
    public async Task SignIn_UserClosesWindow_ReturnsNoAccount()
    {
        await using var api = await TestApi.StartAsync();
        TestServiceAccount.SetUpKnownAccount(api);
        TestServiceAccount.SetUpInteractionRequired(api);
        SetUpInteractiveSignIn(api, Task.FromResult(SignInAttempt.Canceled));

        using var response = await PostSignInAsync(api);

        await response.AssertOkJsonAsync("{}");
        using var models = await api.Client.GetAsync(SemanticModelsRoute, TestContext.Current.CancellationToken);
        Assert.Equal(nameof(ErrorCode.SignInRequired), await models.ReadProblemCodeAsync());
    }

    // A sign-in request can only name an environment. The environment itself must be one that the Power BI
    // service returns for the account.
    [Fact]
    public async Task SignIn_UnknownEnvironment_Returns409WithoutCallingEntra()
    {
        await using var api = await TestApi.StartAsync();
        TestServiceAccount.SetUpKnownAccount(api);
        var body = TestServiceAccount.SignInBody;
        body["environmentName"] = "AnotherCloud";

        using var response = await TestServiceAccount.PostAsync(api, TestServiceAccount.SignInRoute, body);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal(nameof(ErrorCode.SignInFailed), await response.ReadProblemCodeAsync());
        Assert.Empty(api.EntraSignInClient.ReceivedCalls());
    }

    [Fact]
    public async Task SignIn_AnotherSignInWindowOpen_Returns409WithoutSecondPrompt()
    {
        await using var api = await TestApi.StartAsync();
        var pendingSignIn = new TaskCompletionSource<SignInAttempt>(TaskCreationOptions.RunContinuationsAsynchronously);
        var windowShown = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        TestServiceAccount.SetUpKnownAccount(api);
        TestServiceAccount.SetUpInteractionRequired(api);
        api.EntraSignInClient
            .SignInInteractivelyAsync(
                TestServiceAccount.Environment,
                TestServiceAccount.Email,
                SignInMethod.Broker,
                Arg.Any<string?>(),
                Arg.Any<CancellationToken>())
            .Returns(_ =>
            {
                windowShown.TrySetResult();
                return pendingSignIn.Task;
            });
        var firstRequest = PostSignInAsync(api);
        await windowShown.Task.WaitAsync(TestContext.Current.CancellationToken);

        using var secondResponse = await PostSignInAsync(api);

        Assert.Equal(HttpStatusCode.Conflict, secondResponse.StatusCode);
        Assert.Equal(nameof(ErrorCode.SignInInProgress), await secondResponse.ReadProblemCodeAsync());
        pendingSignIn.SetResult(SignInAttempt.Canceled);
        using var firstResponse = await firstRequest;
        await firstResponse.AssertOkJsonAsync("{}");
        await api.EntraSignInClient.Received(1).SignInInteractivelyAsync(
            Arg.Any<ServiceEnvironment>(),
            Arg.Any<string>(),
            Arg.Any<SignInMethod>(),
            Arg.Any<string?>(),
            Arg.Any<CancellationToken>());
    }

    // The time limit runs on the host's TimeProvider, which the test advances.
    [Fact]
    public async Task SignIn_WindowOpenForFiveMinutes_Returns409WithErrorCode()
    {
        await using var api = await TestApi.StartAsync();
        var pendingSignIn = new TaskCompletionSource<SignInAttempt>(TaskCreationOptions.RunContinuationsAsynchronously);
        TestServiceAccount.SetUpKnownAccount(api);
        TestServiceAccount.SetUpInteractionRequired(api);
        SetUpInteractiveSignIn(api, pendingSignIn.Task);

        // The test server handles the request on another thread, so the timer may not have started when the clock
        // first advances. Keep advancing until the response arrives.
        var request = PostSignInAsync(api);
        while (!request.IsCompleted)
        {
            api.Time.Advance(TimeSpan.FromMinutes(1));
            await Task.WhenAny(request, Task.Delay(TimeSpan.FromMilliseconds(10), TestContext.Current.CancellationToken));
        }

        using var response = await request;
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal(nameof(ErrorCode.SignInTimedOut), await response.ReadProblemCodeAsync());
        pendingSignIn.SetResult(SignInAttempt.Canceled);
    }

    [Theory]
    [MemberData(nameof(SignInRoutesWithInvalidBodies))]
    public async Task SignIn_InvalidBody_Returns400WithoutCallingService(string route, string body)
    {
        await using var api = await TestApi.StartAsync();
        using var content = new StringContent(body, Encoding.UTF8, "application/json");

        using var response = await api.Client.PostAsync(route, content, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Empty(api.ServiceDiscovery.ReceivedCalls());
        Assert.Empty(api.EntraSignInClient.ReceivedCalls());
    }

    public static TheoryData<string, string> SignInRoutesWithInvalidBodies
    {
        get
        {
            string[] bodies =
            [
                """{ "email": "", "environmentName": "GlobalCloud" }""",
                """{ "email": "not-an-email-address", "environmentName": "GlobalCloud" }""",
                """{ "email": "user@bravo.test", "environmentName": "" }""",
                """{ "environmentName": "GlobalCloud" }""",
                """{ "email": "user@bravo.test" }""",
            ];

            var data = new TheoryData<string, string>();
            foreach (var body in bodies)
            {
                data.Add(TestServiceAccount.SignInRoute, body);
                data.Add(TestServiceAccount.SignInSilentlyRoute, body);
            }

            return data;
        }
    }

    [Fact]
    public async Task SignInSilently_CachedTokensValid_ReturnsAccount()
    {
        await using var api = await TestApi.StartAsync();
        TestServiceAccount.SetUpKnownAccount(api);
        TestServiceAccount.SetUpSilentSignIn(api, TestServiceAccount.CreateSuccessfulAttempt());

        using var response = await PostSignInSilentlyAsync(api);

        await response.AssertOkJsonAsync(SignedInResponse);
    }

    [Fact]
    public async Task SignInSilently_InteractionRequired_ReturnsNoAccountWithoutPrompt()
    {
        await using var api = await TestApi.StartAsync();
        TestServiceAccount.SetUpKnownAccount(api);
        TestServiceAccount.SetUpInteractionRequired(api);

        using var response = await PostSignInSilentlyAsync(api);

        await response.AssertOkJsonAsync("{}");
        await AssertNoInteractiveSignInAsync(api);
    }

    [Fact]
    public async Task SignOut_SignedIn_SignsOutAndReturns204()
    {
        await using var api = await TestApi.StartAsync();
        var credential = await TestServiceAccount.SignInAsync(api);

        using var response = await api.Client.PostAsync(SignOutRoute, content: null, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        await credential.Received(1).SignOutAsync(Arg.Any<CancellationToken>());
        using var models = await api.Client.GetAsync(SemanticModelsRoute, TestContext.Current.CancellationToken);
        Assert.Equal(nameof(ErrorCode.SignInRequired), await models.ReadProblemCodeAsync());
    }

    [Fact]
    public async Task SignOut_NotSignedIn_Returns204()
    {
        await using var api = await TestApi.StartAsync();

        using var response = await api.Client.PostAsync(SignOutRoute, content: null, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
    }

    /// <summary>
    /// Sets up interactive sign-in through the Windows broker, the first method the host tries, to complete with
    /// <paramref name="attempt"/>.
    /// </summary>
    private static void SetUpInteractiveSignIn(TestApi api, Task<SignInAttempt> attempt)
    {
        api.EntraSignInClient
            .SignInInteractivelyAsync(
                TestServiceAccount.Environment,
                TestServiceAccount.Email,
                SignInMethod.Broker,
                Arg.Any<string?>(),
                Arg.Any<CancellationToken>())
            .Returns(attempt);
    }

    private static Task<HttpResponseMessage> PostSignInAsync(TestApi api)
    {
        return TestServiceAccount.PostAsync(api, TestServiceAccount.SignInRoute, TestServiceAccount.SignInBody);
    }

    private static Task<HttpResponseMessage> PostSignInSilentlyAsync(TestApi api)
    {
        return TestServiceAccount.PostAsync(api, TestServiceAccount.SignInSilentlyRoute, TestServiceAccount.SignInBody);
    }

    private static async Task AssertNoInteractiveSignInAsync(TestApi api)
    {
        await api.EntraSignInClient.DidNotReceive().SignInInteractivelyAsync(
            Arg.Any<ServiceEnvironment>(),
            Arg.Any<string>(),
            Arg.Any<SignInMethod>(),
            Arg.Any<string?>(),
            Arg.Any<CancellationToken>());
    }
}
