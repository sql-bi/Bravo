using System;

namespace Bravo.Host.Diagnostics;

/// <summary>
/// Represents the exception behind a problem, for the web UI's diagnostics. The names follow the <c>exception</c>
/// attributes of OpenTelemetry.
/// </summary>
/// <param name="Type">The full name of the exception's type.</param>
/// <param name="Message">The exception's message.</param>
/// <param name="StackTrace">
/// The text of the whole exception, including its inner exceptions, as .NET records it for OpenTelemetry.
/// </param>
internal sealed record ExceptionDetails(string Type, string Message, string StackTrace)
{
    public ExceptionDetails(Exception exception)
        : this(exception.GetType().ToString(), exception.Message, exception.ToString())
    {
    }
}
