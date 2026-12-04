using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Bravo.Core.PowerBI.Service;
using NSubstitute;
using Xunit;

namespace Bravo.Api.Tests.PowerBI.Service;

/// <summary>
/// A test account that the Power BI service substitutes know in a single environment, with helpers that sign it
/// in.
/// </summary>
internal static class TestServiceAccount
{
    public const string Email = "user@bravo.test";
    public const string EnvironmentName = "GlobalCloud";

    public const string SignInRoute = "/power-bi/service/account/sign-in";
    public const string SignInSilentlyRoute = "/power-bi/service/account/sign-in-silently";

    public static ServiceEnvironment Environment { get; } = new()
    {
        Name = EnvironmentName,
        Description = "Power BI",
        Authority = new Uri("https://login.bravo.test/common"),
        ClientId = "11111111-2222-3333-4444-555555555555",
        Resource = "https://analysis.bravo.test/powerbi/api",
        ServiceAddress = new Uri("https://api.bravo.test"),
    };

    public static SignedInAccount Account { get; } = new()
    {
        Id = "account-id",
        UserPrincipalName = Email,
        DisplayName = "Test User",
    };

    /// <summary>
    /// The sign-in request body for <see cref="Account"/> in <see cref="Environment"/>.
    /// </summary>
    public static JsonObject SignInBody => new() { ["email"] = Email, ["environmentName"] = EnvironmentName };

    /// <summary>
    /// Sets up service discovery to return the account's environment and the cluster address of its tenant.
    /// </summary>
    public static void SetUpKnownAccount(TestApi api)
    {
        api.ServiceDiscovery.DiscoverEnvironmentsAsync(Email, Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<ServiceEnvironment>>([Environment]));
        api.ServiceDiscovery
            .GetClusterAddressAsync(Environment, Arg.Any<ServiceAccessToken>(), Arg.Any<CancellationToken>())
            .Returns(new Uri("https://cluster.bravo.test"));
    }

    /// <summary>
    /// Sets up silent sign-in, with either method, to return <paramref name="attempt"/>.
    /// </summary>
    public static void SetUpSilentSignIn(TestApi api, SignInAttempt attempt)
    {
        api.EntraSignInClient
            .SignInSilentlyAsync(Environment, Email, Arg.Any<SignInMethod>(), Arg.Any<CancellationToken>())
            .Returns(attempt);
    }

    /// <summary>
    /// Sets up silent sign-in to report that user interaction is required.
    /// </summary>
    public static void SetUpInteractionRequired(TestApi api)
    {
        SetUpSilentSignIn(api, SignInAttempt.InteractionRequired(claims: null));
    }

    /// <summary>
    /// Creates a successful sign-in attempt for the account, with a credential that returns an access token.
    /// </summary>
    public static SignInAttempt CreateSuccessfulAttempt()
    {
        var credential = Substitute.For<IServiceCredential>();
        credential.GetAccessTokenAsync(Arg.Any<CancellationToken>())
            .Returns(new ServiceAccessToken("test-access-token", DateTimeOffset.UnixEpoch.AddHours(1)));

        return SignInAttempt.Succeeded(credential, Account);
    }

    /// <summary>
    /// Signs the account in silently through the API and returns its credential.
    /// </summary>
    public static async Task<IServiceCredential> SignInAsync(TestApi api)
    {
        var attempt = CreateSuccessfulAttempt();
        SetUpKnownAccount(api);
        SetUpSilentSignIn(api, attempt);

        using var response = await PostAsync(api, SignInSilentlyRoute, SignInBody);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        return attempt.Credential!;
    }

    public static Task<HttpResponseMessage> PostAsync(TestApi api, string route, JsonObject body)
    {
        return api.Client.PostAsJsonAsync(route, body, TestContext.Current.CancellationToken);
    }
}
