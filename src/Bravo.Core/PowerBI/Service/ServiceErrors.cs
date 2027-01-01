using System;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using Microsoft.AnalysisServices;
using Microsoft.AnalysisServices.AdomdClient;
using Microsoft.Identity.Client;

namespace Bravo.Core.PowerBI.Service;

internal static class ServiceErrors
{
    public const string XmlaDisabledCode = "power-bi/service/xmla-disabled";
    public const string XmlaRefusedCode = "power-bi/service/xmla-refused";

    /// <summary>
    /// Gets the error for an email address that the Power BI service doesn't know.
    /// </summary>
    public static Error AccountNotFound { get; } =
        new("power-bi/service/account-not-found", "The Power BI service doesn't know this account.");

    /// <summary>
    /// Gets the error for a user who tries to sign out or change account while an operation is using the current one.
    /// </summary>
    public static Error OperationInProgress { get; } =
        new("power-bi/service/operation-in-progress", "An operation is using the account.");

    /// <summary>
    /// Gets the error for a semantic model of an organization that the account doesn't belong to.
    /// </summary>
    public static Error OtherOrganization { get; } =
        new("power-bi/service/other-organization", "The semantic model belongs to another organization.");

    public static Error SemanticModelNameNotUnique { get; } = new(
        "power-bi/service/semantic-model-name-not-unique",
        "The workspace has several semantic models with this name.");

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

    /// <summary>
    /// Creates the error for an export that lasted longer than its token, over a connection that can't get a new one.
    /// </summary>
    /// <param name="error">The error that stopped the export.</param>
    public static Error AccessExpired(Error error)
    {
        return new(
            "power-bi/service/access-expired",
            "The access to the semantic model expired before the end of the export.",
            error.Exception)
        {
            Detail = error.Detail,
        };
    }

    /// <summary>
    /// Creates the error for a service that refuses the account or its token.
    /// </summary>
    public static Error AccessDenied(Exception exception)
    {
        return new("power-bi/service/access-denied", "The Power BI service denied access.", exception);
    }

    public static Error AccountNotDeleted(Exception exception)
    {
        return new("power-bi/service/account-not-deleted", "Bravo can't delete the account from the disk.", exception);
    }

    public static Error AccountNotSaved(Exception exception)
    {
        return new("power-bi/service/account-not-saved", "Bravo can't save the account.", exception);
    }

    public static Error ConnectionFailed(Exception exception)
    {
        return new("power-bi/service/connection-failed", "Bravo can't connect to the semantic model.", exception);
    }

    /// <summary>
    /// Returns the error that matches an exception from the Analysis Services client libraries, which don't document
    /// all the exceptions that they throw.
    /// </summary>
    public static Error FromEngineException(Exception exception)
    {
        return exception is ConnectionException or AdomdConnectionException
            ? ConnectionFailed(exception)
            : ReadFailed(exception);
    }

    public static Error FromRequestException(HttpRequestException exception)
    {
        return exception.StatusCode switch
        {
            null => NotConnected(exception),
            HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden => AccessDenied(exception),
            HttpStatusCode.ProxyAuthenticationRequired => ProxyAuthenticationRequired(exception),
            _ => ServiceUnavailable(exception),
        };
    }

    /// <summary>
    /// Returns the error that matches an exception of the sign-in library.
    /// </summary>
    public static Error FromSignInException(Exception exception)
    {
        return exception switch
        {
            HttpRequestException requestException => FromRequestException(requestException),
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

    public static Error ReadFailed(Exception exception)
    {
        return new("power-bi/service/read-failed", "Bravo can't read the semantic model.", exception);
    }

    /// <summary>
    /// Creates the error for a semantic model that was deleted or that the account has no access to.
    /// </summary>
    public static Error SemanticModelNotFound(Exception? exception = null)
    {
        return new(
            "power-bi/service/semantic-model-not-found",
            "The Power BI service can't find the semantic model.",
            exception);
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

    /// <summary>
    /// Creates the error for a response that isn't in the expected format. Microsoft doesn't document these calls and
    /// can change them at any time, so the exception's message says exactly what's wrong.
    /// </summary>
    public static Error UnexpectedResponse(Exception exception)
    {
        return new(
            "power-bi/service/unexpected-response",
            "The Power BI service returned an unexpected response.",
            exception);
    }

    /// <summary>
    /// Creates the error for changes that the service refuses, for example because the XMLA endpoint is read-only. The
    /// exception's message gives the reason.
    /// </summary>
    public static Error UpdateFailed(Exception exception)
    {
        return new("power-bi/service/update-failed", "The Power BI service didn't accept the changes.", exception);
    }

    /// <summary>
    /// Creates the error for an XMLA endpoint that an administrator has turned off. Bravo can still read the tables
    /// without it.
    /// </summary>
    public static Error XmlaDisabled(Exception? exception = null)
    {
        return new(XmlaDisabledCode, "The XMLA endpoint is turned off.", exception);
    }

    /// <summary>
    /// Creates the error for an XMLA endpoint that doesn't give access to the definition of a semantic model. Bravo can
    /// still read the tables without it.
    /// </summary>
    public static Error XmlaRefused(Exception? exception = null)
    {
        return new(
            XmlaRefusedCode,
            "The XMLA endpoint doesn't give access to the definition of the semantic model.",
            exception);
    }

    private static bool IsWindowError(MsalException exception)
    {
        return exception.ErrorCode is MsalError.UnknownBrokerError or "wam_runtime_init_failed"
            || exception.ErrorCode.StartsWith("WAM_provider_error", StringComparison.Ordinal);
    }
}
