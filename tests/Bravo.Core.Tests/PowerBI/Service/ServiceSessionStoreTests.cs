using System;
using Bravo.Core.Errors;
using Xunit;

namespace Bravo.Core.Tests.PowerBI.Service;

public sealed class ServiceSessionStoreTests
{
    private readonly SignInScenario _scenario = new();

    [Fact]
    public void GetRequiredSession_NotSignedIn_ThrowsSignInRequired()
    {
        var exception = Assert.Throws<BravoException>(() => _scenario.SessionStore.GetRequiredSession());

        Assert.Equal(ErrorCode.SignInRequired, exception.Code);
    }

    [Fact]
    public void GetRequiredSession_SignedIn_ReturnsSession()
    {
        var session = _scenario.SetUpExistingSession();

        Assert.Same(session, _scenario.SessionStore.GetRequiredSession());
    }

    [Fact]
    public void BeginUpdate_UpdateAlreadyInProgress_ThrowsSignInInProgress()
    {
        using var activeUpdate = _scenario.SessionStore.BeginUpdate();

        var exception = Assert.Throws<BravoException>(() => _scenario.SessionStore.BeginUpdate());

        Assert.Equal(ErrorCode.SignInInProgress, exception.Code);
    }

    [Fact]
    public void BeginUpdate_PreviousUpdateDisposedTwice_KeepsNewUpdateActive()
    {
        var first = _scenario.SessionStore.BeginUpdate();
        first.Dispose();

        // Disposing the first update again must not release the second one.
        using var second = _scenario.SessionStore.BeginUpdate();
        first.Dispose();

        Assert.Throws<BravoException>(() => _scenario.SessionStore.BeginUpdate());
    }

    [Fact]
    public void SetSession_UpdateDisposed_ThrowsObjectDisposedException()
    {
        var update = _scenario.SessionStore.BeginUpdate();
        update.Dispose();

        Assert.Throws<ObjectDisposedException>(() => update.SetSession(null));
    }
}
