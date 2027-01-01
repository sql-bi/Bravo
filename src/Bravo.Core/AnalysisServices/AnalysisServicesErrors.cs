using System;
using Microsoft.AnalysisServices;
using Microsoft.AnalysisServices.AdomdClient;
using Microsoft.Identity.Client;

namespace Bravo.Core.AnalysisServices;

/// <summary>
/// Defines the errors for models on Analysis Services servers, and those that every engine has in common.
/// </summary>
internal static class AnalysisServicesErrors
{
    /// <summary>
    /// Gets the error for a user who isn't an administrator of the database and so can't read the definition of the
    /// model. The user may still be able to query it.
    /// </summary>
    public static Error AdministratorRequired { get; } = new(
        "analysis-services/administrator-required",
        "Only an administrator of the database can read the definition of the model.");

    /// <summary>
    /// Gets the error for a user who closed the sign-in window for a server in Azure.
    /// </summary>
    public static Error SignInCanceled { get; } =
        new("analysis-services/sign-in-canceled", "The sign-in to the server was canceled.");

    /// <summary>
    /// Gets the error for a multidimensional model, or for a tabular one that is too old for the client library.
    /// </summary>
    public static Error UnsupportedModel { get; } =
        new("analysis-services/unsupported-model", "Bravo doesn't support this type of model.");

    /// <summary>
    /// Creates the error for a server that refuses the user's account.
    /// </summary>
    public static Error AccessDenied(Exception exception)
    {
        return new("analysis-services/access-denied", "The server denied access.", exception);
    }

    public static Error ConnectionFailed(Exception exception)
    {
        return new("analysis-services/connection-failed", "Bravo can't connect to the server.", exception);
    }

    /// <summary>
    /// Creates the error for a database that doesn't exist or that the user can't query. The engine doesn't say which.
    /// </summary>
    public static Error DatabaseNotFound(Exception? exception = null)
    {
        return new("analysis-services/database-not-found", "The server can't find the database.", exception);
    }

    /// <summary>
    /// Creates the error for a model whose data was refreshed, or whose columns changed, while Bravo was reading it.
    /// </summary>
    /// <param name="tableName">The table that changed, if it's known.</param>
    public static Error DataChanged(string? tableName = null)
    {
        return new("analysis-services/data-changed", "The data changed while Bravo was reading it.")
        {
            Detail = tableName is null ? null : $"Table: {tableName}",
        };
    }

    /// <summary>
    /// Returns the error that matches an exception thrown while connecting.
    /// </summary>
    public static Error FromConnectException(Exception exception)
    {
        return exception switch
        {
            // The library can't parse the address.
            ArgumentException or NotSupportedException => ConnectionFailed(exception),
            // The engine refused to open a session on the database.
            OperationException => DatabaseNotFound(exception),
            _ => FromException(exception),
        };
    }

    /// <summary>
    /// Returns the error that matches an exception from the client libraries, which don't document all the exceptions
    /// that they throw.
    /// </summary>
    public static Error FromException(Exception exception)
    {
        // The libraries wrap the MSAL exception of an interactive sign-in, but not that of a silent one.
        var signInException = exception as MsalException ?? exception.InnerException as MsalException;

        return (signInException ?? exception) switch
        {
            MsalException { ErrorCode: MsalError.AuthenticationCanceledError } => SignInCanceled,
            MsalException { IsRetryable: true } => ConnectionFailed(exception),
            MsalException => AccessDenied(exception),
            ConnectionException { ExceptionCause: ConnectionExceptionCause.AuthenticationFailed } =>
                AccessDenied(exception),
            AdomdConnectionException { ExceptionCause: ConnectionExceptionCause.AuthenticationFailed } =>
                AccessDenied(exception),
            ConnectionException or AdomdConnectionException => ConnectionFailed(exception),
            _ => ReadFailed(exception),
        };
    }

    public static Error QueryFailed(string tableName, Exception exception)
    {
        return new("analysis-services/query-failed", "The data of a table can't be read.", exception)
        {
            Detail = $"Table: {tableName}\n{exception.Message}",
        };
    }

    public static Error ReadFailed(Exception exception)
    {
        return new("analysis-services/read-failed", "Bravo can't read the model.", exception);
    }

    /// <summary>
    /// Creates the error for changes that the server refuses. The exception's message gives the reason.
    /// </summary>
    public static Error UpdateFailed(Exception exception)
    {
        return new("analysis-services/update-failed", "The server didn't accept the changes.", exception);
    }

    /// <summary>
    /// Creates the error for a connection that was lost before the engine said whether it had saved the changes.
    /// </summary>
    public static Error UpdateUnconfirmed(Exception exception)
    {
        return new(
            "analysis-services/update-unconfirmed",
            "The engine didn't confirm whether it saved the changes.",
            exception);
    }
}
