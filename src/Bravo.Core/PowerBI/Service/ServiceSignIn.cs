using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Bravo.Core.Errors;

namespace Bravo.Core.PowerBI.Service;

/// <summary>
/// Signs an account in to the Power BI service and makes it the application's session.
/// </summary>
public sealed class ServiceSignIn(
    IServiceDiscovery discovery,
    IEntraSignInClient entra,
    ServiceSessionStore sessions,
    SignInMethodSelector methods,
    TimeProvider time)
{
    // The sign-in library can't detect that the user closed the system browser without signing in. Microsoft
    // recommends a timeout of a few minutes, enough for multi-factor authentication or a password change:
    // https://learn.microsoft.com/entra/msal/dotnet/acquiring-tokens/using-web-browsers#how-to-use-the-default-system-browser
    // Five minutes is the 1.0.x value.
    private static readonly TimeSpan s_interactiveTimeout = TimeSpan.FromMinutes(5);

    private readonly IServiceDiscovery _discovery = discovery;
    private readonly IEntraSignInClient _entra = entra;
    private readonly ServiceSessionStore _sessions = sessions;
    private readonly SignInMethodSelector _methods = methods;
    private readonly TimeProvider _time = time;

    /// <summary>
    /// Signs the account in silently. The web UI calls this at startup for the account it remembers.
    /// </summary>
    /// <returns>
    /// The account, or <see langword="null"/> if signing in requires user interaction. In that case the session
    /// is left unchanged.
    /// </returns>
    /// <exception cref="BravoException">
    /// <see cref="ErrorCode.SignInInProgress"/>: another sign-in or sign-out is still running.
    /// <see cref="ErrorCode.SignInFailed"/>: the account has no environment named
    /// <paramref name="environmentName"/>.
    /// <see cref="ErrorCode.ServiceRequestFailed"/>: the Power BI service returned an unexpected status or body.
    /// A <see cref="Network.NetworkFailure"/> error code: a request didn't reach its server.
    /// </exception>
    public async Task<SignedInAccount?> SignInSilentlyAsync(
        string email,
        string environmentName,
        CancellationToken cancellationToken)
    {
        using var update = _sessions.BeginUpdate();

        var environment = await GetEnvironmentAsync(email, environmentName, cancellationToken).ConfigureAwait(false);
        var attempt = await TrySilentMethodsAsync(environment, email, cancellationToken).ConfigureAwait(false);

        return await CompleteSignInAsync(update, environment, attempt, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Signs the account in, showing the Windows broker or system browser sign-in window if user interaction is
    /// required. This is the only method in the application that shows a sign-in window.
    /// </summary>
    /// <remarks>
    /// Canceling <paramref name="cancellationToken"/> stops the wait. A sign-in window that stays open afterward
    /// no longer signs the application in, and no other sign-in can start until the user closes it.
    /// </remarks>
    /// <returns>
    /// The account, or <see langword="null"/> if the user closed the sign-in window without signing in. In that
    /// case the session is left unchanged.
    /// </returns>
    /// <exception cref="BravoException">
    /// The same errors as <see cref="SignInSilentlyAsync"/>, and:
    /// <see cref="ErrorCode.SignInFailed"/>: Microsoft Entra ID or the Windows broker rejected the sign-in.
    /// <see cref="ErrorCode.SignInTimedOut"/>: the user didn't complete the sign-in within five minutes.
    /// </exception>
    public async Task<SignedInAccount?> SignInAsync(
        string email,
        string environmentName,
        CancellationToken cancellationToken)
    {
        var timeout = new CancellationTokenSource(s_interactiveTimeout, _time);
        var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeout.Token);

        // The sign-in library may not return until the user closes the sign-in window, even after cancellation.
        // So this method stops waiting when the request is aborted or the timeout elapses, and lets the sign-in
        // finish on its own. Until then the sign-in keeps the session update open, so no second window can open.
        var stopToken = linked.Token;
        var signIn = SignInAndStoreSessionAsync(email, environmentName, stopToken);
        var signInOrStop = signIn.WaitAsync(stopToken);
        _ = DisposeWhenCompletedAsync(signIn, timeout, linked);

        try
        {
            return await signInOrStop.ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (timeout.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
        {
            throw new BravoException(ErrorCode.SignInTimedOut, "The sign-in was not completed within five minutes.");
        }
    }

    private async Task<SignedInAccount?> SignInAndStoreSessionAsync(
        string email,
        string environmentName,
        CancellationToken cancellationToken)
    {
        using var update = _sessions.BeginUpdate();

        var environment = await GetEnvironmentAsync(email, environmentName, cancellationToken).ConfigureAwait(false);

        // As in 1.0.x, an account with valid cached tokens signs in without a window.
        var attempt = await TrySilentMethodsAsync(environment, email, cancellationToken).ConfigureAwait(false);
        if (attempt.Outcome != SignInOutcome.Succeeded)
        {
            attempt = await TryInteractiveMethodsAsync(environment, email, attempt.Claims, cancellationToken).ConfigureAwait(false);
        }

        return await CompleteSignInAsync(update, environment, attempt, cancellationToken).ConfigureAwait(false);
    }

    private async Task<ServiceEnvironment> GetEnvironmentAsync(
        string email,
        string environmentName,
        CancellationToken cancellationToken)
    {
        // Discover the environments again at every sign-in instead of trusting the request. The authority, the
        // client ID, and the addresses that receive an access token must come from the Power BI service only.
        var environments = await _discovery.DiscoverEnvironmentsAsync(email, cancellationToken).ConfigureAwait(false);
        var environment = environments.FirstOrDefault(
            candidate => string.Equals(candidate.Name, environmentName, StringComparison.OrdinalIgnoreCase));

        return environment ?? throw new BravoException(
            ErrorCode.SignInFailed,
            "The Power BI service has no environment with the requested name for this account.");
    }

    private async Task<SignInAttempt> TrySilentMethodsAsync(
        ServiceEnvironment environment,
        string email,
        CancellationToken cancellationToken)
    {
        // Try every method, not just the first. On a computer where the broker doesn't work, the account last
        // signed in through the system browser, and only that method finds its tokens.
        SignInAttempt? firstFailure = null;
        foreach (var method in _methods.PreferredMethods)
        {
            var attempt = await _entra.SignInSilentlyAsync(environment, email, method, cancellationToken).ConfigureAwait(false);
            if (attempt.Outcome == SignInOutcome.Succeeded)
            {
                return attempt;
            }

            // The interactive sign-in starts with the first method, so it must answer that method's claims
            // challenge.
            firstFailure ??= attempt;
        }

        return firstFailure ?? SignInAttempt.InteractionRequired(claims: null);
    }

    private async Task<SignInAttempt> TryInteractiveMethodsAsync(
        ServiceEnvironment environment,
        string email,
        string? claims,
        CancellationToken cancellationToken)
    {
        var failureDetail = "No sign-in method is available.";
        foreach (var method in _methods.PreferredMethods)
        {
            var attempt = await _entra
                .SignInInteractivelyAsync(environment, email, method, claims, cancellationToken)
                .ConfigureAwait(false);
            if (attempt.Outcome != SignInOutcome.BrokerFailed)
            {
                return attempt;
            }

            // The broker failed before Microsoft Entra ID responded, for example because it's broken on this
            // computer. Fall back to the next method, the system browser, within the same request, so the user
            // still signs in on the first try.
            failureDetail = attempt.FailureDetail ?? failureDetail;
        }

        throw new BravoException(ErrorCode.SignInFailed, failureDetail);
    }

    private async Task<SignedInAccount?> CompleteSignInAsync(
        ServiceSessionUpdate update,
        ServiceEnvironment environment,
        SignInAttempt attempt,
        CancellationToken cancellationToken)
    {
        if (attempt is not { Outcome: SignInOutcome.Succeeded, Credential: { } credential, Account: { } account })
        {
            return null;
        }

        var accessToken = await credential.GetAccessTokenAsync(cancellationToken).ConfigureAwait(false);
        var clusterAddress = await _discovery
            .GetClusterAddressAsync(environment, accessToken, cancellationToken)
            .ConfigureAwait(false);

        // If the request was canceled, the web UI still shows the user as signed out, so don't replace the
        // session. The account stays in the token cache, and the next sign-in succeeds silently.
        cancellationToken.ThrowIfCancellationRequested();

        update.SetSession(new ServiceSession
        {
            Account = account,
            Environment = environment,
            ClusterAddress = clusterAddress,
            Credential = credential,
        });

        return account;
    }

    private static async Task DisposeWhenCompletedAsync(
        Task signIn,
        CancellationTokenSource timeout,
        CancellationTokenSource linked)
    {
        // Nobody is left to report a failure to once the request stops waiting. Awaiting without throwing also
        // marks the task's exception as observed.
        await signIn.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);

        linked.Dispose();
        timeout.Dispose();
    }
}
