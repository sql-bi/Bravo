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
/// Handles a <see cref="BravoException"/> by responding with a problem details object that contains the error
/// code and message, and by logging the exception as a warning.
/// </summary>
/// <remarks>
/// Any other exception is left to the exception handler middleware, which logs it as an error and responds
/// with status 500 without any details about the exception.
/// </remarks>
internal sealed partial class BravoExceptionHandler(
    IProblemDetailsService problemDetails,
    ILogger<BravoExceptionHandler> logger) : IExceptionHandler
{
    // The request is valid, but the application can't complete it in its current state. The web UI distinguishes
    // between errors by the code in the response, not by the status.
    public const int StatusCode = StatusCodes.Status409Conflict;

    private readonly IProblemDetailsService _problemDetails = problemDetails;
    private readonly ILogger<BravoExceptionHandler> _logger = logger;

    public async ValueTask<bool> TryHandleAsync(
        HttpContext httpContext,
        Exception exception,
        CancellationToken cancellationToken)
    {
        if (exception is not BravoException bravoException)
        {
            return false;
        }

        // Log the path without the query string, which might contain values that must not be logged.
        var request = httpContext.Request;
        Log.RequestFailed(_logger, bravoException, request.Method, request.Path, bravoException.Code);

        var problem = new ProblemDetails { Status = StatusCode, Detail = bravoException.Message };
        problem.Extensions[ProblemCodes.MemberName] = bravoException.Code.ToString();
        var context = new ProblemDetailsContext
        {
            HttpContext = httpContext,
            ProblemDetails = problem,
            Exception = bravoException,
        };

        httpContext.Response.StatusCode = StatusCode;

        // TryWriteAsync returns false if the request's Accept header allows neither JSON nor problem
        // details. In that case the response has a status but no body.
        _ = await _problemDetails.TryWriteAsync(context).ConfigureAwait(false);

        return true;
    }

    private static partial class Log
    {
        [LoggerMessage(EventId = 1, Level = LogLevel.Warning, Message = "Request {Method} {Path} failed with error code {Code}.")]
        public static partial void RequestFailed(ILogger logger, Exception exception, string method, PathString path, ErrorCode code);
    }
}
