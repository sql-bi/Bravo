using System.Collections.Generic;
using Bravo.Desktop.Telemetry;

namespace Bravo.Desktop.Diagnostics;

/// <summary>
/// The exception in a crash report.
/// </summary>
internal sealed record CrashReportError
{
    /// <summary>
    /// The full name of the exception type.
    /// </summary>
    public required string Type { get; init; }

    public required string Message { get; init; }

    /// <summary>
    /// The lines of <see cref="System.Exception.ToString"/>: the type, the message, the inner exceptions and all
    /// their stack traces.
    /// </summary>
    public required IReadOnlyList<string> Text { get; init; }

    /// <summary>
    /// The exception and its inner exceptions in the form that telemetry sends, or <see langword="null"/> in a
    /// report of format 1.
    /// </summary>
    public IReadOnlyList<ExceptionLink>? Chain { get; init; }
}
