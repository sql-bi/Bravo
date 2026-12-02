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
/// exceptions.
/// </summary>
/// <remarks>
/// A use case therefore does not log the <see cref="BravoException"/> that it throws. Any other exception is left
/// to the exception handler middleware of ASP.NET Core, which logs it as an error and responds with status 500
/// and no detail of the exception.
/// </remarks>
internal sealed partial class BravoExceptionHandler(
    IProblemDetailsService problemDetails,
    ILogger<BravoExceptionHandler> logger) : IExceptionHandler
{
    // Every expected error has status 409: the request is valid, but the application cannot carry it out in its
    // current state. The web UI tells the errors apart by the code member of the response, not by the status.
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

        // TryWriteAsync returns false when the Accept header of the request allows neither JSON nor problem
        // details. The response then has the status and no body.
        _ = await _problemDetails.TryWriteAsync(context).ConfigureAwait(false);

        return true;
    }
}
