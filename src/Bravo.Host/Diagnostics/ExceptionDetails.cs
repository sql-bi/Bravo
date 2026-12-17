namespace Bravo.Host.Diagnostics;

/// <summary>
/// The exception behind a 500 response, as the web UI receives it in the problem's <c>exception</c> member. The names
/// follow OpenTelemetry's <c>exception.type</c>, <c>exception.message</c> and <c>exception.stacktrace</c>.
/// </summary>
internal sealed record ExceptionDetails(string Type, string Message, string StackTrace);
