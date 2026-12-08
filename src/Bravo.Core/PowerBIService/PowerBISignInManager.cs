using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Bravo.Core.Errors;
using Bravo.Core.Policies;
using Bravo.Core.Settings;

namespace Bravo.Core.PowerBIService;

/// <summary>
/// Signs accounts in to the Power BI service and holds the profile of the signed-in account.
/// </summary>
/// <remarks>
/// One sign-in or sign-out runs at a time. Another one fails with <see cref="ErrorCode.SignInInProgress"/> instead
/// of waiting, because a sign-in can last as long as its window stays open, and a request that waited would open a
/// second window as soon as the first one closed.
/// </remarks>
public sealed class PowerBISignInManager(
    IPowerBIGlobalServiceClient globalServiceClient,
    IEntraSignInClient signInClient,
    ApplicationPolicies policies,
    IUserSettingsStore settingsStore,
    TimeProvider timeProvider)
{
    // The sign-in library can't detect that the user closed the system browser without signing in. Microsoft
    // recommends a timeout of a few minutes, which is enough for multifactor authentication or a password change:
    // https://learn.microsoft.com/entra/msal/dotnet/acquiring-tokens/using-web-browsers
    private static readonly TimeSpan s_signInTimeout = TimeSpan.FromMinutes(5);

    private readonly IPowerBIGlobalServiceClient _globalServiceClient = globalServiceClient;
    private readonly IEntraSignInClient _signInClient = signInClient;
    private readonly ApplicationPolicies _policies = policies;
    private readonly IUserSettingsStore _settingsStore = settingsStore;
    private readonly TimeProvider _timeProvider = timeProvider;

    private volatile PowerBIProfile? _profile;

    // Orders the change of the profile at the end of a sign-in with the request that stops waiting for it.
    private readonly Lock _profileLock = new();

    // 1 while a sign-in or a sign-out runs.
    private int _isUpdating;

    /// <summary>
    /// Returns the profile of the signed-in account.
    /// </summary>
    /// <exception cref="BravoException">
    /// No account is signed in. The error code is <see cref="ErrorCode.SignInRequired"/>.
    /// </exception>
    public PowerBIProfile GetRequiredProfile()
    {
        return _profile ?? throw new BravoException(ErrorCode.SignInRequired, "No account is signed in to the Power BI service.");
    }

    /// <summary>
    /// Signs an account in to the Power BI service, in a window if the account can't sign in without one, and makes
    /// its profile the current one. This is the only method in the application that shows a sign-in window.
    /// </summary>
    /// <remarks>
    /// Canceling <paramref name="cancellationToken"/> stops the wait. A sign-in window that stays open afterward
    /// no longer changes the profile, and no other sign-in can start until the user closes it.
    /// </remarks>
    /// <param name="email">The email address of the account, which the sign-in window suggests.</param>
    /// <param name="environmentName">The name of one of the account's environments.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>
    /// The profile, or <see langword="null"/> if the user closed the sign-in window without signing in, in which
    /// case the current profile is unchanged.
    /// </returns>
    /// <exception cref="BravoException">
    /// The sign-in failed, and the current profile is unchanged. The error code is
    /// <see cref="ErrorCode.SignInInProgress"/> if another sign-in or sign-out is running,
    /// <see cref="ErrorCode.SignInTimedOut"/> if the user didn't complete the sign-in within five minutes,
    /// <see cref="ErrorCode.SignInFailed"/> if the account has no environment with that name or Microsoft Entra ID
    /// rejected the sign-in, <see cref="ErrorCode.ServiceRequestFailed"/> if the Power BI service returned an
    /// unexpected response, or a network error code if a request didn't reach its server.
    /// </exception>
    public async Task<PowerBIProfile?> SignInAsync(string email, string environmentName, CancellationToken cancellationToken)
    {
        BeginUpdate();

        var timeout = new CancellationTokenSource(s_signInTimeout, _timeProvider);
        var stop = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeout.Token);

        // The sign-in library might not return until the user closes the sign-in window, even after cancellation.
        // So the request stops waiting when it's aborted or the timeout elapses, and the sign-in finishes on its
        // own. Until then, it keeps the update running, so that no second window can open.
        var stopToken = stop.Token;
        PowerBIProfile? signedIn = null;
        var signIn = SignInAndSetProfileAsync();
        _ = EndUpdateWhenCompletedAsync(signIn, timeout, stop);

        try
        {
            return await signIn.WaitAsync(stopToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (stopToken.IsCancellationRequested)
        {
            lock (_profileLock)
            {
                // The sign-in made its profile current just before the request stopped waiting.
                if (signedIn is not null)
                {
                    return signedIn;
                }
            }

            if (timeout.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
            {
                throw new BravoException(ErrorCode.SignInTimedOut, "The sign-in wasn't completed within five minutes.");
            }

            throw;
        }

        // If the request stopped waiting, the web UI was told that nothing changed, so the sign-in keeps the previous
        // profile. Its tokens stay in the cache, and the next sign-in doesn't need a window.
        async Task<PowerBIProfile?> SignInAndSetProfileAsync()
        {
            var profile = await SignInCoreAsync(email, environmentName, isInteractive: true, stopToken).ConfigureAwait(false);
            lock (_profileLock)
            {
                stopToken.ThrowIfCancellationRequested();
                if (profile is not null)
                {
                    _profile = signedIn = profile;
                }
            }

            return profile;
        }
    }

    /// <summary>
    /// Signs an account in to the Power BI service with the tokens that an earlier sign-in cached, without showing
    /// a window, and makes its profile the current one. The web UI calls this method at startup for the account
    /// that it remembers.
    /// </summary>
    /// <param name="email">The email address of the account.</param>
    /// <param name="environmentName">The name of one of the account's environments.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>
    /// The profile, or <see langword="null"/> if the account can't sign in without a window, in which case the
    /// current profile is unchanged.
    /// </returns>
    /// <exception cref="BravoException">
    /// The sign-in failed, and the current profile is unchanged. The error codes are those of
    /// <see cref="SignInAsync"/>, except <see cref="ErrorCode.SignInTimedOut"/>.
    /// </exception>
    public async Task<PowerBIProfile?> SignInSilentlyAsync(string email, string environmentName, CancellationToken cancellationToken)
    {
        BeginUpdate();
        try
        {
            var profile = await SignInCoreAsync(email, environmentName, isInteractive: false, cancellationToken).ConfigureAwait(false);
            if (profile is not null)
            {
                // As in SignInAsync, a request that was aborted leaves the previous profile.
                cancellationToken.ThrowIfCancellationRequested();
                _profile = profile;
            }

            return profile;
        }
        finally
        {
            EndUpdate();
        }
    }

    /// <summary>
    /// Signs the account out of the Power BI service and removes it from the token cache, so that the next sign-in
    /// shows a window. Does nothing if no account is signed in.
    /// </summary>
    /// <exception cref="BravoException">
    /// Another sign-in or sign-out is running. The error code is <see cref="ErrorCode.SignInInProgress"/>.
    /// </exception>
    public async Task SignOutAsync(CancellationToken cancellationToken)
    {
        BeginUpdate();
        try
        {
            if (_profile is not { } profile)
            {
                return;
            }

            // End the profile first, so that the application is signed out even if the token cache can't be
            // updated.
            _profile = null;

            // An account that signed in through the broker signs out of it too, even if the policy or the option
            // has selected the system browser since.
            var method = profile.SignInMethod == SignInMethod.Broker ? SignInMethod.Broker : GetSignInMethod();
            await _signInClient.SignOutAsync(profile.Environment, method, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            EndUpdate();
        }
    }

    private async Task<PowerBIProfile?> SignInCoreAsync(
        string email,
        string environmentName,
        bool isInteractive,
        CancellationToken cancellationToken)
    {
        // Discover the environments again at every sign-in instead of trusting the request. The authority, the
        // client ID, and every address that receives an access token come from the Power BI service only.
        var environments = await _globalServiceClient.DiscoverEnvironmentsAsync(email, cancellationToken).ConfigureAwait(false);
        var environment = environments.FirstOrDefault(
            candidate => string.Equals(candidate.Name, environmentName, StringComparison.OrdinalIgnoreCase));
        if (environment is null)
        {
            throw new BravoException(
                ErrorCode.SignInFailed, "The Power BI service has no environment with the requested name for this account.");
        }

        var method = GetSignInMethod();
        var credential = isInteractive
            ? await _signInClient.SignInAsync(environment, email, method, cancellationToken).ConfigureAwait(false)
            : await _signInClient.SignInSilentlyAsync(environment, email, method, cancellationToken).ConfigureAwait(false);
        if (credential is null)
        {
            return null;
        }

        var accessToken = await credential.GetAccessTokenAsync(cancellationToken).ConfigureAwait(false);
        var clusterAddress = await _globalServiceClient
            .GetClusterAddressAsync(environment, accessToken, cancellationToken)
            .ConfigureAwait(false);

        return new PowerBIProfile
        {
            Environment = environment,
            ClusterAddress = clusterAddress,
            Credential = credential,
            SignInMethod = method,
        };
    }

    // A policy that an administrator configured takes precedence over the user option, in both directions. Both
    // are read at each sign-in, so a changed option applies to the next one.
    private SignInMethod GetSignInMethod()
    {
        var useSystemBrowser = _policies.UseSystemBrowserForAuthentication
            ?? _settingsStore.Current.UseSystemBrowserForAuthentication;

        return useSystemBrowser ? SignInMethod.SystemBrowser : SignInMethod.Broker;
    }

    private void BeginUpdate()
    {
        if (Interlocked.CompareExchange(ref _isUpdating, 1, 0) != 0)
        {
            throw new BravoException(
                ErrorCode.SignInInProgress,
                "A sign-in to the Power BI service is already in progress. Its window might still be open.");
        }
    }

    private void EndUpdate()
    {
        Volatile.Write(ref _isUpdating, 0);
    }

    private async Task EndUpdateWhenCompletedAsync(Task signIn, CancellationTokenSource timeout, CancellationTokenSource stop)
    {
        // Nobody is left to report a failure to once the request has stopped waiting. Awaiting without throwing
        // also marks the exception of the task as observed.
        await signIn.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);

        stop.Dispose();
        timeout.Dispose();
        EndUpdate();
    }
}
