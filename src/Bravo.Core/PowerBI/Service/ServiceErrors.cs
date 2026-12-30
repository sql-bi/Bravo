using System;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using Microsoft.Identity.Client;

namespace Bravo.Core.PowerBI.Service;

internal static class ServiceErrors
{
    /// <summary>
    /// Gets the error for an email address that the Power BI service doesn't know.
    /// </summary>
    public static Error AccountNotFound { get; } =
        new("power-bi/service/account-not-found", "The Power BI service doesn't know this account.");

    /// <summary>
    /// Gets the error for a canceled sign-in. It also covers a sign-in that Microsoft refused in its own window,
    /// because the library reports only that the user closed it.
    /// </summary>
    public static Error SignInCanceled { get; } =
        new("power-bi/service/sign-in-canceled", "The sign-in was canceled.");

    public static Error SignInRequired { get; } =
        new("power-bi/service/sign-in-required", "The user has to sign in to the Power BI service.");

    public static Error SignInTimedOut { get; } =
        new("power-bi/service/sign-in-timed-out", "The sign-in wasn't completed in time.");

    public static Error AccountNotDeleted(Exception exception)
    {
        return new("power-bi/service/account-not-deleted", "Bravo can't delete the account from the disk.", exception);
    }

    public static Error AccountNotSaved(Exception exception)
    {
        return new("power-bi/service/account-not-saved", "Bravo can't save the account.", exception);
    }

    /// <summary>
    /// Returns the error that matches an exception of the sign-in library.
    /// </summary>
    public static Error AuthenticationFailed(Exception exception)
    {
        return exception switch
        {
            HttpRequestException requestException => RequestFailed(requestException),
            JsonException => ServiceUnavailable(exception),
            // The browser returns AccessDenied when the user declines.
            MsalException { ErrorCode: MsalError.AuthenticationCanceledError or MsalError.AccessDenied } =>
                SignInCanceled,
            MsalServiceException { IsRetryable: true, StatusCode: not 0 } => ServiceUnavailable(exception),
            MsalException { IsRetryable: true } => NotConnected(exception),
            MsalException msalException when IsWindowError(msalException) => SignInWindowFailed(exception),
            _ => SignInFailed(exception),
        };
    }

    public static Error NotConnected(Exception exception)
    {
        return new("power-bi/service/not-connected", "Bravo can't connect to the Power BI service.", exception);
    }

    public static Error NotResponding(Exception exception)
    {
        return new("power-bi/service/not-responding", "The Power BI service didn't respond in time.", exception);
    }

    public static Error ProxyAuthenticationRequired(Exception exception)
    {
        return new(
            "power-bi/service/proxy-authentication-required",
            "The proxy server requires credentials.",
            exception);
    }

    public static Error RequestFailed(HttpRequestException exception)
    {
        return exception.StatusCode switch
        {
            null => NotConnected(exception),
            HttpStatusCode.ProxyAuthenticationRequired => ProxyAuthenticationRequired(exception),
            _ => ServiceUnavailable(exception),
        };
    }

    public static Error ServiceUnavailable(Exception exception)
    {
        return new("power-bi/service/service-unavailable", "The Power BI service isn't available.", exception);
    }

    /// <summary>
    /// Creates the error for a sign-in that failed for any other reason, which the exception's message gives.
    /// </summary>
    public static Error SignInFailed(Exception exception)
    {
        return new("power-bi/service/sign-in-failed", "The sign-in can't be completed.", exception);
    }

    /// <summary>
    /// Creates the error for a fault in the Windows sign-in window. The user can sign in with the system browser
    /// instead.
    /// </summary>
    public static Error SignInWindowFailed(Exception exception)
    {
        return new("power-bi/service/sign-in-window-failed", "The Windows sign-in window isn't working.", exception);
    }

    private static bool IsWindowError(MsalException exception)
    {
        return exception.ErrorCode is MsalError.UnknownBrokerError or "wam_runtime_init_failed"
            || exception.ErrorCode.StartsWith("WAM_provider_error", StringComparison.Ordinal);
    }
}
