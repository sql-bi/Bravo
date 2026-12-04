using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Bravo.Core.Policies;
using Bravo.Core.PowerBI.Service;
using Bravo.Core.Settings;
using Microsoft.Extensions.Time.Testing;
using NSubstitute;

namespace Bravo.Core.Tests.PowerBI.Service;

/// <summary>
/// Substitutes for the sign-in dependencies, set up for one account that the Power BI service knows in a single
/// environment.
/// </summary>
internal sealed class SignInScenario
{
    public const string Email = "user@bravo.test";
    public const string EnvironmentName = "GlobalCloud";

    public SignInScenario()
    {
        Settings.Current.Returns(UserSettings.Default);
        Discovery.DiscoverEnvironmentsAsync(Email, Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<ServiceEnvironment>>([Environment]));
        Discovery.GetClusterAddressAsync(Environment, AccessToken, Arg.Any<CancellationToken>()).Returns(ClusterAddress);
        Credential.GetAccessTokenAsync(Arg.Any<CancellationToken>()).Returns(AccessToken);
    }

    public ServiceEnvironment Environment { get; } = new()
    {
        Name = EnvironmentName,
        Description = "Power BI",
        Authority = new Uri("https://login.bravo.test/common"),
        ClientId = "11111111-2222-3333-4444-555555555555",
        Resource = "https://analysis.bravo.test/powerbi/api",
        ServiceAddress = new Uri("https://api.bravo.test"),
    };

    public SignedInAccount Account { get; } = new()
    {
        Id = "account-id",
        UserPrincipalName = Email,
        DisplayName = "Test User",
    };

    public Uri ClusterAddress { get; } = new("https://cluster.bravo.test");

    public ServiceAccessToken AccessToken { get; } = new("test-access-token", DateTimeOffset.UnixEpoch.AddHours(1));

    public IServiceDiscovery Discovery { get; } = Substitute.For<IServiceDiscovery>();

    public IEntraSignInClient SignInClient { get; } = Substitute.For<IEntraSignInClient>();

    public IServiceCredential Credential { get; } = Substitute.For<IServiceCredential>();

    public IUserSettingsStore Settings { get; } = Substitute.For<IUserSettingsStore>();

    public ServiceSessionStore SessionStore { get; } = new();

    public FakeTimeProvider TimeProvider { get; } = new();

    /// <summary>
    /// A successful sign-in attempt for <see cref="Account"/>.
    /// </summary>
    public SignInAttempt SuccessfulAttempt => SignInAttempt.Succeeded(Credential, Account);

    public ServiceSignIn CreateSignIn(ApplicationPolicies? policies = null)
    {
        var methods = new SignInMethodSelector(policies ?? ApplicationPolicies.None, Settings);

        return new ServiceSignIn(Discovery, SignInClient, SessionStore, methods, TimeProvider);
    }

    public void SetUpSilentSignIn(SignInMethod method, SignInAttempt attempt)
    {
        SignInClient.SignInSilentlyAsync(Environment, Email, method, Arg.Any<CancellationToken>()).Returns(attempt);
    }

    public void SetUpInteractionRequired(string? claims = null)
    {
        SignInClient.SignInSilentlyAsync(Environment, Email, Arg.Any<SignInMethod>(), Arg.Any<CancellationToken>())
            .Returns(SignInAttempt.InteractionRequired(claims));
    }

    public void SetUpInteractiveSignIn(SignInMethod method, SignInAttempt attempt)
    {
        SetUpInteractiveSignIn(method, Task.FromResult(attempt));
    }

    public void SetUpInteractiveSignIn(SignInMethod method, Task<SignInAttempt> attempt)
    {
        SignInClient.SignInInteractivelyAsync(Environment, Email, method, Arg.Any<string?>(), Arg.Any<CancellationToken>())
            .Returns(attempt);
    }

    public async Task AssertNoInteractiveSignInAsync()
    {
        await SignInClient.DidNotReceive().SignInInteractivelyAsync(
            Arg.Any<ServiceEnvironment>(),
            Arg.Any<string>(),
            Arg.Any<SignInMethod>(),
            Arg.Any<string?>(),
            Arg.Any<CancellationToken>());
    }

    public async Task AssertNoSilentSignInAsync()
    {
        await SignInClient.DidNotReceive().SignInSilentlyAsync(
            Arg.Any<ServiceEnvironment>(),
            Arg.Any<string>(),
            Arg.Any<SignInMethod>(),
            Arg.Any<CancellationToken>());
    }

    /// <summary>
    /// Stores a session for an account other than <see cref="Account"/>, as a previous sign-in would have.
    /// </summary>
    public ServiceSession SetUpExistingSession()
    {
        var session = new ServiceSession
        {
            Account = new SignedInAccount { Id = "existing-id", UserPrincipalName = "existing@bravo.test" },
            Environment = Environment,
            ClusterAddress = ClusterAddress,
            Credential = Substitute.For<IServiceCredential>(),
        };

        using var update = SessionStore.BeginUpdate();
        update.SetSession(session);

        return session;
    }
}
