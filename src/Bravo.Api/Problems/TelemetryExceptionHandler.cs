using System;
using System.Threading;
using System.Threading.Tasks;
using Bravo.Core.Errors;
using Bravo.Core.Telemetry;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Http;

namespace Bravo.Api.Problems;

/// <summary>
/// Sends the exception of a request as telemetry, unless it's a <see cref="BravoException"/>, which is an
/// error that a use case anticipated.
/// </summary>
/// <remarks>
/// This handler never handles the exception. The exception handler middleware still logs it and responds with
/// status 500.
/// </remarks>
internal sealed class TelemetryExceptionHandler(ITelemetryClient telemetry) : IExceptionHandler
{
    private readonly ITelemetryClient _telemetry = telemetry;

    // The exception handler middleware calls no handler after the response has started, so it only logs such an
    // exception. No route can fail that way today, because ASP.NET Core writes a route handler's typed
    // result after the handler returns. A route that writes to the response body itself, such as a file
    // download, must track its own exceptions.
    public ValueTask<bool> TryHandleAsync(
        HttpContext httpContext,
        Exception exception,
        CancellationToken cancellationToken)
    {
        if (exception is not BravoException)
        {
            _telemetry.TrackException(exception);
        }

        return ValueTask.FromResult(false);
    }
}
