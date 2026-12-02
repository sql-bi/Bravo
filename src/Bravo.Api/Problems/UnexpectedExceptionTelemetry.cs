using System;
using System.Threading;
using System.Threading.Tasks;
using Bravo.Core.Telemetry;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Http;

namespace Bravo.Api.Problems;

/// <summary>
/// Sends the unexpected exception of a request as telemetry: an exception that
/// <see cref="BravoExceptionHandler"/> did not handle.
/// </summary>
/// <remarks>
/// It returns <see langword="false"/>, so the exception handler middleware of ASP.NET Core still logs the
/// exception and responds with status 500.
/// </remarks>
internal sealed class UnexpectedExceptionTelemetry(IExceptionTelemetry telemetry) : IExceptionHandler
{
    private readonly IExceptionTelemetry _telemetry = telemetry;

    // The exception handler middleware calls no handler when the response has already started: it logs such an
    // exception, which is therefore not sent as telemetry. No route can fail that way today, because every route
    // handler returns a typed result that ASP.NET Core writes after the handler has returned. A route that writes
    // to the response body itself, such as a file download, must send its own exceptions as telemetry.
    public ValueTask<bool> TryHandleAsync(
        HttpContext httpContext,
        Exception exception,
        CancellationToken cancellationToken)
    {
        _telemetry.Track(exception);

        return ValueTask.FromResult(false);
    }
}
