using System;
using System.Threading;
using System.Threading.Tasks;
using Bravo.Core.Errors;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;

namespace Bravo.Api.Problems;

/// <summary>
/// Handles a <see cref="BravoException"/>, an error that a use case expected: responds with a problem details
/// object that carries its error code and its message, and logs it as a warning with the exception and its inner
/// exceptions. A use case therefore does not log the <see cref="BravoException"/> that it throws. Any other
/// exception is left to the exception handler middleware of ASP.NET Core, which logs it as an error and responds
/// with status 500 and no detail of the exception.
/// </summary>
internal sealed partial class BravoExceptionHandler(
    IProblemDetailsService problemDetails,
    ILogger<BravoExceptionHandler> logger) : IExceptionHandler
{
    // One status for every foreseen error: the request was right, and the application cannot carry it out
    // as things stand. The client chooses what to do by the code.
    public const int StatusCode = StatusCodes.Status409Conflict;

    private readonly IProblemDetailsService _problemDetails = problemDetails;
    private readonly ILogger<BravoExceptionHandler> _logger = logger;

    public async ValueTask<bool> TryHandleAsync(
        HttpContext httpContext,
        Exception exception,
        CancellationToken cancellationToken)
    {
        if (exception is not BravoException known)
        {
            return false;
        }

        // The response carries only the error code and the message. The exception and its inner exceptions go to
        // the log, in a record that has the trace ID of the response. The path is logged without the query string,
        // which can carry a value that must not be logged.
        LogForeseenError(known, httpContext.Request.Method, httpContext.Request.Path, known.Code);

        var problem = new ProblemDetails { Status = StatusCode, Detail = known.Message };
        problem.Extensions[ProblemCodes.MemberName] = known.Code.ToString();
        var context = new ProblemDetailsContext
        {
            HttpContext = httpContext,
            ProblemDetails = problem,
            Exception = known,
        };

        httpContext.Response.StatusCode = StatusCode;

        // False when the client accepts no JSON: the status alone is the answer then.
        _ = await _problemDetails.TryWriteAsync(context).ConfigureAwait(false);

        return true;
    }
}
