using System;
using System.Diagnostics;
using System.Globalization;
using Microsoft.Extensions.Logging;

namespace Bravo.Desktop.Logging;

/// <summary>
/// A logger that formats a log record as text and writes it to the log file.
/// </summary>
/// <remarks>
/// A record starts with a line that has the UTC time, the level, the trace ID or <c>-</c>, the category with the
/// event ID in brackets, and the message. The remaining message lines and the exception lines follow, each
/// indented by four spaces, so a line that isn't indented starts a record:
/// <code>
/// 2026-11-22T09:30:15.123Z Warning 4bf92f3577b34da6a3ce929d0e0e4736 Bravo.Api.Problems.BravoExceptionHandler[1] Request GET /releases/latest failed with error code UpdateCheckFailed.
///     Bravo.Core.Errors.BravoException: The update feed can't be read.
/// </code>
/// </remarks>
internal sealed class FileLogger(string categoryName, FileLoggerProvider provider, TimeProvider timeProvider) : ILogger
{
    private const string Indent = "    ";

    private readonly string _categoryName = categoryName;
    private readonly FileLoggerProvider _provider = provider;
    private readonly TimeProvider _timeProvider = timeProvider;

    public IDisposable? BeginScope<TState>(TState state)
        where TState : notnull
    {
        return null;
    }

    public bool IsEnabled(LogLevel logLevel)
    {
        return logLevel != LogLevel.None && _provider.IsEnabled;
    }

    public void Log<TState>(
        LogLevel logLevel,
        EventId eventId,
        TState state,
        Exception? exception,
        Func<TState, Exception?, string> formatter)
    {
        ArgumentNullException.ThrowIfNull(formatter);

        if (!IsEnabled(logLevel))
        {
            return;
        }

        var time = _timeProvider.GetUtcNow().UtcDateTime;

        // Only an activity in the W3C format has a trace ID. A record without one has a hyphen in its place so
        // that every record starts with the same fields.
        var traceId = Activity.Current is { IdFormat: ActivityIdFormat.W3C } activity
            ? activity.TraceId.ToHexString()
            : "-";

        var message = formatter(state, exception);
        var text = exception is null ? message : $"{message}{FileLoggerProvider.NewLine}{exception}";
        var indentedText = text.ReplaceLineEndings(FileLoggerProvider.NewLine + Indent);

        _provider.WriteMessage(string.Create(
            CultureInfo.InvariantCulture,
            $"{time:yyyy-MM-dd'T'HH:mm:ss.fff'Z'} {logLevel} {traceId} {_categoryName}[{eventId.Id}] {indentedText}"));
    }
}
