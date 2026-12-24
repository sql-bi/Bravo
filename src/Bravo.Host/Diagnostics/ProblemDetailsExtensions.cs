using System;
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
}
