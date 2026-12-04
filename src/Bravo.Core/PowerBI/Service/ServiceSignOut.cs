using System.Threading;
using System.Threading.Tasks;
using Bravo.Core.Errors;

namespace Bravo.Core.PowerBI.Service;

/// <summary>
/// Signs the account out of the Power BI service.
/// </summary>
public sealed class ServiceSignOut(ServiceSessionStore sessions)
{
    private readonly ServiceSessionStore _sessions = sessions;

    /// <summary>
    /// Ends the session and removes the account from the token cache. Does nothing if no account is signed in.
    /// </summary>
    /// <exception cref="BravoException">
    /// <see cref="ErrorCode.SignInInProgress"/>: a sign-in or another sign-out is still running.
    /// </exception>
    public async Task SignOutAsync(CancellationToken cancellationToken)
    {
        using var update = _sessions.BeginUpdate();

        if (update.Current is not { } session)
        {
            return;
        }

        // End the session first, so the application is signed out even if the token cache can't be updated.
        update.SetSession(null);

        await session.Credential.SignOutAsync(cancellationToken).ConfigureAwait(false);
    }
}
