using System.Threading;
using System.Threading.Tasks;
using Bravo.Core.Errors;
using Bravo.Core.Policies;
using Bravo.Core.PowerBI.Service;
using NSubstitute;
using Xunit;

namespace Bravo.Core.Tests.PowerBI.Service;

public sealed class ServiceSilentSignInTests
{
    private const string Email = SignInScenario.Email;
    private const string EnvironmentName = SignInScenario.EnvironmentName;

    private readonly SignInScenario _scenario = new();

    [Fact]
    public async Task SignInSilentlyAsync_CachedTokensValid_StoresSessionWithClusterAddress()
    {
        _scenario.SetUpSilentSignIn(SignInMethod.Broker, _scenario.SuccessfulAttempt);

        var account = await SignInSilentlyAsync();

        Assert.Equal(_scenario.Account, account);
        var session = _scenario.SessionStore.GetRequiredSession();
        Assert.Equal(_scenario.Account, session.Account);
        Assert.Equal(_scenario.ClusterAddress, session.ClusterAddress);
        Assert.Same(_scenario.Credential, session.Credential);
    }

    [Fact]
    public async Task SignInSilentlyAsync_InteractionRequired_ReturnsNullAndKeepsSession()
    {
        var existingSession = _scenario.SetUpExistingSession();
        _scenario.SetUpInteractionRequired();

        var account = await SignInSilentlyAsync();

        Assert.Null(account);
        Assert.Same(existingSession, _scenario.SessionStore.Current);
        await _scenario.AssertNoInteractiveSignInAsync();
    }

    // When the broker doesn't work on the computer, the last sign-in used the system browser, and only that
    // method finds the cached tokens.
    [Fact]
    public async Task SignInSilentlyAsync_TokensCachedBySystemBrowserOnly_SucceedsAfterBrokerAttempt()
    {
        _scenario.SetUpSilentSignIn(SignInMethod.Broker, SignInAttempt.InteractionRequired(claims: null));
        _scenario.SetUpSilentSignIn(SignInMethod.SystemBrowser, _scenario.SuccessfulAttempt);

        var account = await SignInSilentlyAsync();

        Assert.Equal(_scenario.Account, account);
    }

    [Fact]
    public async Task SignInSilentlyAsync_PolicyRequiresSystemBrowser_SkipsBroker()
    {
        var policies = new ApplicationPolicies { UseSystemBrowserForAuthentication = true };
        _scenario.SetUpSilentSignIn(SignInMethod.SystemBrowser, _scenario.SuccessfulAttempt);

        var account = await _scenario.CreateSignIn(policies)
            .SignInSilentlyAsync(Email, EnvironmentName, TestContext.Current.CancellationToken);

        Assert.Equal(_scenario.Account, account);
        await _scenario.SignInClient.DidNotReceive().SignInSilentlyAsync(
            Arg.Any<ServiceEnvironment>(), Arg.Any<string>(), SignInMethod.Broker, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task SignInSilentlyAsync_SignInAlreadyInProgress_ThrowsSignInInProgress()
    {
        using var activeUpdate = _scenario.SessionStore.BeginUpdate();

        var exception = await Assert.ThrowsAsync<BravoException>(SignInSilentlyAsync);

        Assert.Equal(ErrorCode.SignInInProgress, exception.Code);
    }

    private Task<SignedInAccount?> SignInSilentlyAsync()
    {
        return _scenario.CreateSignIn().SignInSilentlyAsync(Email, EnvironmentName, TestContext.Current.CancellationToken);
    }
}
