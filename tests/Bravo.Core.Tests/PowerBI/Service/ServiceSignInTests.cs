using System;
using System.Threading;
using System.Threading.Tasks;
using Bravo.Core.Errors;
using Bravo.Core.Policies;
using Bravo.Core.PowerBI.Service;
using Bravo.Core.Settings;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using Xunit;

namespace Bravo.Core.Tests.PowerBI.Service;

public sealed class ServiceSignInTests
{
    private const string Email = SignInScenario.Email;
    private const string EnvironmentName = SignInScenario.EnvironmentName;

    private readonly SignInScenario _scenario = new();

    [Fact]
    public async Task SignInAsync_CachedTokensValid_SignsInSilently()
    {
        _scenario.SetUpSilentSignIn(SignInMethod.Broker, _scenario.SuccessfulAttempt);

        var account = await SignInAsync();

        Assert.Equal(_scenario.Account, account);
        await _scenario.AssertNoInteractiveSignInAsync();
    }

    [Fact]
    public async Task SignInAsync_InteractiveSignInSucceeds_StoresSessionWithClusterAddress()
    {
        _scenario.SetUpInteractionRequired();
        _scenario.SetUpInteractiveSignIn(SignInMethod.Broker, _scenario.SuccessfulAttempt);

        var account = await SignInAsync();

        Assert.Equal(_scenario.Account, account);
        var session = _scenario.SessionStore.GetRequiredSession();
        Assert.Equal(_scenario.Account, session.Account);
        Assert.Equal(_scenario.Environment, session.Environment);
        Assert.Equal(_scenario.ClusterAddress, session.ClusterAddress);
        Assert.Same(_scenario.Credential, session.Credential);
    }

    [Fact]
    public async Task SignInAsync_SilentAttemptReturnsClaimsChallenge_PassesClaimsToInteractiveSignIn()
    {
        _scenario.SetUpInteractionRequired(claims: "test-claims");
        _scenario.SetUpInteractiveSignIn(SignInMethod.Broker, _scenario.SuccessfulAttempt);

        await SignInAsync();

        await _scenario.SignInClient.Received(1).SignInInteractivelyAsync(
            _scenario.Environment, Email, SignInMethod.Broker, "test-claims", Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task SignInAsync_UserCancels_ReturnsNullAndKeepsSession()
    {
        var existingSession = _scenario.SetUpExistingSession();
        _scenario.SetUpInteractionRequired();
        _scenario.SetUpInteractiveSignIn(SignInMethod.Broker, SignInAttempt.Canceled);

        var account = await SignInAsync();

        Assert.Null(account);
        Assert.Same(existingSession, _scenario.SessionStore.Current);
    }

    [Fact]
    public async Task SignInAsync_BrokerFails_FallsBackToSystemBrowser()
    {
        _scenario.SetUpInteractionRequired();
        _scenario.SetUpInteractiveSignIn(SignInMethod.Broker, SignInAttempt.BrokerFailed("The broker failed."));
        _scenario.SetUpInteractiveSignIn(SignInMethod.SystemBrowser, _scenario.SuccessfulAttempt);

        var account = await SignInAsync();

        Assert.Equal(_scenario.Account, account);
    }

    [Fact]
    public async Task SignInAsync_UserSettingRequiresSystemBrowser_SkipsBroker()
    {
        _scenario.Settings.Current.Returns(UserSettings.Default with { UseSystemBrowserForAuthentication = true });
        _scenario.SetUpInteractionRequired();
        _scenario.SetUpInteractiveSignIn(SignInMethod.SystemBrowser, _scenario.SuccessfulAttempt);

        var account = await SignInAsync();

        Assert.Equal(_scenario.Account, account);
        await _scenario.SignInClient.DidNotReceive().SignInSilentlyAsync(
            Arg.Any<ServiceEnvironment>(), Arg.Any<string>(), SignInMethod.Broker, Arg.Any<CancellationToken>());
        await _scenario.SignInClient.DidNotReceive().SignInInteractivelyAsync(
            Arg.Any<ServiceEnvironment>(), Arg.Any<string>(), SignInMethod.Broker, Arg.Any<string?>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task SignInAsync_PolicyRequiresSystemBrowser_OverridesUserSetting()
    {
        var policies = new ApplicationPolicies { UseSystemBrowserForAuthentication = true };
        _scenario.SetUpInteractionRequired();
        _scenario.SetUpInteractiveSignIn(SignInMethod.SystemBrowser, _scenario.SuccessfulAttempt);

        var account = await _scenario.CreateSignIn(policies)
            .SignInAsync(Email, EnvironmentName, TestContext.Current.CancellationToken);

        Assert.Equal(_scenario.Account, account);
    }

    [Fact]
    public async Task SignInAsync_UnknownEnvironment_ThrowsSignInFailed()
    {
        var exception = await Assert.ThrowsAsync<BravoException>(
            () => _scenario.CreateSignIn().SignInAsync(Email, "AnotherCloud", TestContext.Current.CancellationToken));

        Assert.Equal(ErrorCode.SignInFailed, exception.Code);
        await _scenario.AssertNoSilentSignInAsync();
    }

    [Fact]
    public async Task SignInAsync_SilentAttemptHitsNetworkError_RethrowsWithoutInteractiveSignIn()
    {
        var failure = new BravoException(ErrorCode.ServerUnreachable, "The server cannot be reached.");
        _scenario.SignInClient
            .SignInSilentlyAsync(_scenario.Environment, Email, SignInMethod.Broker, Arg.Any<CancellationToken>())
            .ThrowsAsync(failure);

        var exception = await Assert.ThrowsAsync<BravoException>(SignInAsync);

        Assert.Same(failure, exception);
        await _scenario.AssertNoInteractiveSignInAsync();
    }

    [Fact]
    public async Task SignInAsync_ClusterLookupFails_ThrowsAndKeepsSession()
    {
        var existingSession = _scenario.SetUpExistingSession();
        var failure = new BravoException(ErrorCode.ServiceRequestFailed, "The Power BI service returned status 500.");
        _scenario.SetUpSilentSignIn(SignInMethod.Broker, _scenario.SuccessfulAttempt);
        _scenario.Discovery.GetClusterAddressAsync(_scenario.Environment, _scenario.AccessToken, Arg.Any<CancellationToken>())
            .ThrowsAsync(failure);

        var exception = await Assert.ThrowsAsync<BravoException>(SignInAsync);

        Assert.Same(failure, exception);
        Assert.Same(existingSession, _scenario.SessionStore.Current);
    }

    [Fact]
    public async Task SignInAsync_NotCompletedWithinFiveMinutes_ThrowsSignInTimedOut()
    {
        var pendingSignIn = new TaskCompletionSource<SignInAttempt>();
        _scenario.SetUpInteractionRequired();
        _scenario.SetUpInteractiveSignIn(SignInMethod.Broker, pendingSignIn.Task);

        var signInTask = SignInAsync();
        _scenario.TimeProvider.Advance(TimeSpan.FromMinutes(5));

        var exception = await Assert.ThrowsAsync<BravoException>(() => signInTask);
        Assert.Equal(ErrorCode.SignInTimedOut, exception.Code);
        Assert.Null(_scenario.SessionStore.Current);
    }

    // The sign-in library can keep its window open after the request is canceled. The request must still end,
    // and a second sign-in must not open another window on top of the first.
    [Fact]
    public async Task SignInAsync_CanceledWhileWindowIsOpen_ThrowsAndBlocksSignInUntilWindowCloses()
    {
        var pendingSignIn = new TaskCompletionSource<SignInAttempt>();
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        _scenario.SetUpInteractionRequired();
        _scenario.SetUpInteractiveSignIn(SignInMethod.Broker, pendingSignIn.Task);

        var signInTask = _scenario.CreateSignIn().SignInAsync(Email, EnvironmentName, cancellation.Token);
        await cancellation.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => signInTask);
        var rejected = await Assert.ThrowsAsync<BravoException>(SignInAsync);
        Assert.Equal(ErrorCode.SignInInProgress, rejected.Code);

        pendingSignIn.SetResult(SignInAttempt.Canceled);
        _scenario.SetUpInteractiveSignIn(SignInMethod.Broker, _scenario.SuccessfulAttempt);
        var account = await SignInAsync();

        Assert.Equal(_scenario.Account, account);
    }

    [Fact]
    public async Task SignInAsync_CompletesAfterCancellation_DoesNotStoreSession()
    {
        var pendingSignIn = new TaskCompletionSource<SignInAttempt>();
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        _scenario.SetUpInteractionRequired();
        _scenario.SetUpInteractiveSignIn(SignInMethod.Broker, pendingSignIn.Task);

        var signInTask = _scenario.CreateSignIn().SignInAsync(Email, EnvironmentName, cancellation.Token);
        await cancellation.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => signInTask);
        pendingSignIn.SetResult(_scenario.SuccessfulAttempt);

        Assert.Null(_scenario.SessionStore.Current);

        // BeginUpdate throws while the abandoned sign-in still holds the update.
        using var nextUpdate = _scenario.SessionStore.BeginUpdate();
    }

    private Task<SignedInAccount?> SignInAsync()
    {
        return _scenario.CreateSignIn().SignInAsync(Email, EnvironmentName, TestContext.Current.CancellationToken);
    }
}
