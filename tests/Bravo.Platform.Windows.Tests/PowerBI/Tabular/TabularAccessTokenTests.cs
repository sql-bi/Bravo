using System;
using System.Threading.Tasks;
using Bravo.Core.Errors;
using Bravo.Core.PowerBI.Service;
using Bravo.Platform.Windows.PowerBI.Tabular;
using Bravo.Platform.Windows.Tests.PowerBI.Service;
using Microsoft.AnalysisServices.Tabular;
using Xunit;

namespace Bravo.Platform.Windows.Tests.PowerBI.Tabular;

// The tests configure a Server and never connect it.
public sealed class TabularAccessTokenTests
{
    private static readonly DateTimeOffset s_expiresOn = new(2999, 1, 1, 0, 0, 0, TimeSpan.Zero);

    private readonly FakeServiceCredential _credential = new();

    [Fact]
    public async Task Attach_AccountToken_SetsServerAccessToken()
    {
        using var server = new Server();
        var accessToken = await _credential.GetAccessTokenAsync(TestContext.Current.CancellationToken);

        TabularAccessToken.Attach(server, accessToken, _credential);

        Assert.Equal(FakeServiceCredential.AccessToken, server.AccessToken.Token);
        Assert.Equal(accessToken.ExpiresOn, server.AccessToken.ExpirationTime);
    }

    // The client library invokes the callback when the token of an open connection is about to expire.
    [Fact]
    public void Attach_TokenAboutToExpire_RefreshesItWithAccountCredential()
    {
        using var server = new Server();
        TabularAccessToken.Attach(server, new ServiceAccessToken("first-token", s_expiresOn), _credential);

        var refreshed = server.OnAccessTokenExpired(server.AccessToken);

        Assert.Equal($"{FakeServiceCredential.AccessToken}-1", refreshed.Token);
        Assert.Equal(1, _credential.RefreshCount);
    }

    // A refresh never shows a window. The error tells the user to sign in again, and reaches the web UI inside
    // the exception that the client library throws.
    [Fact]
    public void Attach_RefreshRequiresSignIn_ThrowsCredentialException()
    {
        using var server = new Server();
        TabularAccessToken.Attach(server, new ServiceAccessToken("first-token", s_expiresOn), _credential);
        _credential.TokenException = new BravoException(ErrorCode.SignInRequired, "The account must sign in again.");

        var exception = Assert.Throws<BravoException>(() => server.OnAccessTokenExpired(server.AccessToken));

        Assert.Same(_credential.TokenException, exception);
    }
}
