using System;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;

namespace Bravo.Host.Diagnostics;

internal static class ProblemDetailsExtensions
{
    /// <summary>
    /// Adds the <c>exception</c> member, which the web UI shows in its diagnostics.
    /// </summary>
    public static void AddException(this ProblemDetails problemDetails, Exception exception)
    {
        problemDetails.Extensions["exception"] = new ExceptionDetails(exception);
    }

    /// <summary>
    /// Creates a 400 response with the problem details of an expected error.
    /// </summary>
    public static ProblemHttpResult ToBadRequest(this ProblemDetails problemDetails)
    {
        problemDetails.Status = StatusCodes.Status400BadRequest;

        return TypedResults.Problem(problemDetails);
    }
}
