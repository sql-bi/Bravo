using System;
using System.Threading;
using System.Threading.Tasks;
using Bravo.Core.Errors;
using Bravo.Core.PowerBI.Service;

namespace Bravo.Platform.Windows.Tests.PowerBI.Service;

/// <summary>
/// The credential of a signed-in account. The test controls the tokens that it returns.
/// </summary>
internal sealed class FakeServiceCredential : IServiceCredential
{
    public const string AccessToken = "test-access-token";

    // Far in the future: the Analysis Services client library rejects a token that has already expired
    // according to the system clock.
    private static readonly DateTimeOffset s_expiresOn = new(2999, 1, 1, 0, 0, 0, TimeSpan.Zero);

    /// <summary>
    /// The test environment of the Power BI service, with test addresses.
    /// </summary>
    public static ServiceEnvironment Environment { get; } = new()
    {
        Name = "GlobalCloud",
        Description = "Power BI",
        Authority = new Uri("https://login.bravo.test/common"),
        ClientId = "11111111-2222-3333-4444-555555555555",
        Resource = "https://analysis.bravo.test/powerbi/api",
        ServiceAddress = new Uri("https://api.bravo.test"),
    };

    /// <summary>
    /// The exception that a token request throws, as for an account that must sign in again. When
    /// <see langword="null"/>, the credential returns tokens.
    /// </summary>
    public BravoException? TokenException { get; set; }

    public int RefreshCount { get; private set; }

    public Task<ServiceAccessToken> GetAccessTokenAsync(CancellationToken cancellationToken)
    {
        return TokenException is null
            ? Task.FromResult(new ServiceAccessToken(AccessToken, s_expiresOn))
            : Task.FromException<ServiceAccessToken>(TokenException);
    }

    public Task<ServiceAccessToken> RefreshAccessTokenAsync(CancellationToken cancellationToken)
    {
        RefreshCount++;

        return TokenException is null
            ? Task.FromResult(new ServiceAccessToken($"{AccessToken}-{RefreshCount}", s_expiresOn))
            : Task.FromException<ServiceAccessToken>(TokenException);
    }

    public Task SignOutAsync(CancellationToken cancellationToken)
    {
        return Task.CompletedTask;
    }

    /// <summary>
    /// Creates a session for a test account that uses this credential, in <see cref="Environment"/> and on a test
    /// cluster.
    /// </summary>
    public ServiceSession CreateSession()
    {
        return new ServiceSession
        {
            Account = new SignedInAccount { Id = "account-id", UserPrincipalName = "user+tag@bravo.test", DisplayName = "Test User" },
            Environment = Environment,
            ClusterAddress = new Uri("https://cluster.bravo.test/"),
            Credential = this,
        };
    }

    /// <summary>
    /// Makes the session of <see cref="CreateSession"/> the current session of <paramref name="sessions"/>.
    /// </summary>
    public void SignInTo(ServiceSessionStore sessions)
    {
        using var update = sessions.BeginUpdate();
        update.SetSession(CreateSession());
    }
}
