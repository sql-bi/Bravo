using System;
using Microsoft.AspNetCore.Mvc;

namespace Bravo.Host.Diagnostics;

internal static class ProblemDetailsExtensions
{
    public static void AddException(this ProblemDetails problemDetails, Exception exception)
    {
        problemDetails.Extensions["exception"] = new ExceptionDetails(exception);
    }
}
