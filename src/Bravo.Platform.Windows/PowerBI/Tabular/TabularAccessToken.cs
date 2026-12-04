using System.Threading;
using Bravo.Core.PowerBI.Service;
using Microsoft.AnalysisServices.Tabular;
using AccessToken = Microsoft.AnalysisServices.AccessToken;

namespace Bravo.Platform.Windows.PowerBI.Tabular;

/// <summary>
/// Supplies a signed-in account's access token to an Analysis Services client library connection.
/// </summary>
internal static class TabularAccessToken
{
    /// <summary>
    /// Sets <paramref name="accessToken"/> on <paramref name="server"/>, which must not be connected yet, and
    /// makes the library request a new token from <paramref name="credential"/> before the current one expires.
    /// </summary>
    public static void Attach(Server server, ServiceAccessToken accessToken, IServiceCredential credential)
    {
        // The token is a property of the connection. It's never the Password of the connection string, which the
        // library can't refresh and Microsoft discourages:
        // https://learn.microsoft.com/analysis-services/instances/connection-string-properties-analysis-services#authentication-and-security-properties
        server.AccessToken = new AccessToken(accessToken.Value, accessToken.ExpiresOn);

        server.OnAccessTokenExpired = _ =>
        {
            // The library calls back synchronously, on the thread of the operation that needs the token. Use
            // cases run on threads without a synchronization context, so blocking here can't deadlock. The
            // credential refreshes silently, or throws the error that asks the user to sign in again.
            var refreshed = credential.RefreshAccessTokenAsync(CancellationToken.None).GetAwaiter().GetResult();

            return new AccessToken(refreshed.Value, refreshed.ExpiresOn);
        };
    }
}
