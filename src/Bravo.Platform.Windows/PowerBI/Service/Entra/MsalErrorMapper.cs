using System;
using System.Globalization;
using Bravo.Core.Errors;
using Bravo.Core.Network;
using Bravo.Core.PowerBI.Service;
using Microsoft.Identity.Client;

namespace Bravo.Platform.Windows.PowerBI.Service.Entra;

// A sign-in library exception never becomes the inner exception of a BravoException. Its text contains the
// Microsoft Entra ID response, with the account and tenant names, and the API logs the exception that it responds
// with. The error that reaches the web UI and the log carries only the library's error code, the Microsoft Entra
// ID error numbers, and the correlation ID, which lets an administrator find the sign-in in the tenant's sign-in
// log.
/// <summary>
/// Maps a sign-in library exception to a sign-in outcome or to an error.
/// </summary>
internal static class MsalErrorMapper
{
    /// <summary>
    /// Returns the outcome that <paramref name="exception"/> represents for a sign-in with
    /// <paramref name="method"/>, or <see langword="null"/> if it's an error to report with
    /// <see cref="ToBravoException"/>.
    /// </summary>
    public static SignInAttempt? ToSignInAttempt(MsalException exception, SignInMethod method, bool isInteractive)
    {
        // A request that didn't reach Microsoft Entra ID is an error with its cause's code, whatever the method:
        // no other method would get through either.
        if (FindBravoException(exception) is not null || IsTimeout(exception))
        {
            return null;
        }

        if (!isInteractive)
        {
            // Any other silent failure means that this method can't sign the account in on its own, so the next
            // method or the sign-in window gets a turn. A claims challenge, such as an organization policy that
            // requires multi-factor authentication, is passed on to the window.
            var claims = (exception as MsalServiceException)?.Claims;

            return SignInAttempt.InteractionRequired(string.IsNullOrEmpty(claims) ? null : claims);
        }

        if (exception is MsalClientException { ErrorCode: MsalError.AuthenticationCanceledError })
        {
            return SignInAttempt.Canceled;
        }

        // The broker failed, but Microsoft Entra ID didn't reject the account. The broker on this computer
        // doesn't work, and the sign-in can still succeed in the system browser.
        if (method == SignInMethod.Broker && !IsEntraError(exception))
        {
            return SignInAttempt.BrokerFailed(CreateMessage(exception));
        }

        return null;
    }

    /// <summary>
    /// Returns the error to report for <paramref name="exception"/>, thrown by a request to
    /// <paramref name="authority"/>: a sign-in library exception, or an <c>HttpRequestException</c> that the
    /// library let through.
    /// </summary>
    public static BravoException ToBravoException(Exception exception, Uri authority)
    {
        if (FindBravoException(exception) is { } networkError)
        {
            return networkError;
        }

        if (exception is not MsalException msalException)
        {
            return new BravoException(ErrorCode.SignInFailed, "The request to Microsoft Entra ID failed.", exception);
        }

        if (IsTimeout(msalException))
        {
            // The library reports the timeout of the host's HTTP client with this error code. The inner exception
            // is the client's cancellation, which contains no response.
            return NetworkFailure.TimedOut(authority, msalException.InnerException ?? new TimeoutException());
        }

        return new BravoException(ErrorCode.SignInFailed, CreateMessage(msalException));
    }

    /// <summary>
    /// Returns the error that the host's HTTP client threw inside the library, such as a proxy that requires
    /// credentials, if the library wrapped it.
    /// </summary>
    private static BravoException? FindBravoException(Exception exception)
    {
        for (var current = exception.InnerException; current is not null; current = current.InnerException)
        {
            if (current is BravoException bravoException)
            {
                return bravoException;
            }
        }

        return null;
    }

    private static bool IsTimeout(MsalException exception)
    {
        return exception.ErrorCode == MsalError.RequestTimeout;
    }

    private static bool IsEntraError(MsalException exception)
    {
        // A Microsoft Entra ID error has a number, as in AADSTS50076.
        return exception is MsalServiceException service
            && (service.ErrorCodesForLogging is { Count: > 0 } || service.Message.Contains("AADSTS", StringComparison.Ordinal));
    }

    private static string CreateMessage(MsalException exception)
    {
        var message = $"The sign-in to Microsoft Entra ID failed with the error {exception.ErrorCode}";
        if (exception is MsalServiceException { ErrorCodesForLogging: { Count: > 0 } numbers })
        {
            message += string.Create(CultureInfo.InvariantCulture, $" (AADSTS{string.Join(", AADSTS", numbers)})");
        }

        return string.IsNullOrEmpty(exception.CorrelationId)
            ? $"{message}."
            : $"{message}. Correlation ID: {exception.CorrelationId}.";
    }
}
