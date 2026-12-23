using System;
using Microsoft.AspNetCore.Mvc;

namespace Bravo.Host.Diagnostics;

internal static class ExceptionExtensions
{
    /// <summary>
    /// Creates the problem details of an expected error, with the exception for the web UI's diagnostics. Use them only
    /// in an answer to a caller with the API key.
    /// </summary>
    public static ProblemDetails ToProblemDetails(this Exception exception, string type, string title)
    {
        return new ProblemDetails
        {
            Type = type,
            Title = title,
            Detail = GetDetail(exception),
            Extensions =
            {
                ["exception"] = new ExceptionDetails(exception),
            },
        };
    }

    /// <summary>
    /// Returns the message of the inner exception, if any, because it's more specific. An
    /// <see cref="AggregateException"/> isn't: it only collects others.
    /// </summary>
    private static string GetDetail(Exception exception)
    {
        return exception.InnerException is null or AggregateException
            ? exception.Message
            : exception.InnerException.Message;
    }
}
