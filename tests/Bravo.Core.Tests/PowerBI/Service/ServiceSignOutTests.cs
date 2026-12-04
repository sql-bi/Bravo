using System.Threading;
using System.Threading.Tasks;
using Bravo.Core.Errors;
using Bravo.Core.PowerBI.Service;
using NSubstitute;
using Xunit;

namespace Bravo.Core.Tests.PowerBI.Service;

public sealed class ServiceSignOutTests
{
    private readonly SignInScenario _scenario = new();

    [Fact]
    public async Task SignOutAsync_SignedIn_ClearsSessionAndSignsOutCredential()
    {
        var session = _scenario.SetUpExistingSession();

        await new ServiceSignOut(_scenario.SessionStore).SignOutAsync(TestContext.Current.CancellationToken);

        Assert.Null(_scenario.SessionStore.Current);
        await session.Credential.Received(1).SignOutAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task SignOutAsync_NotSignedIn_DoesNothing()
    {
        await new ServiceSignOut(_scenario.SessionStore).SignOutAsync(TestContext.Current.CancellationToken);

        Assert.Null(_scenario.SessionStore.Current);
    }

    [Fact]
    public async Task SignOutAsync_SignInInProgress_ThrowsSignInInProgressAndKeepsSession()
    {
        var session = _scenario.SetUpExistingSession();
        using var activeUpdate = _scenario.SessionStore.BeginUpdate();

        var exception = await Assert.ThrowsAsync<BravoException>(
            () => new ServiceSignOut(_scenario.SessionStore).SignOutAsync(TestContext.Current.CancellationToken));

        Assert.Equal(ErrorCode.SignInInProgress, exception.Code);
        Assert.Same(session, _scenario.SessionStore.Current);
    }
}
