using System;
using System.Diagnostics;
using Microsoft.Extensions.Logging;

namespace Bravo.Api.Logging;

internal sealed class MemoryLogger(string categoryName, LogBuffer buffer, TimeProvider timeProvider) : ILogger
{
    private readonly string _categoryName = categoryName;
    private readonly LogBuffer _buffer = buffer;
    private readonly TimeProvider _timeProvider = timeProvider;

    public IDisposable? BeginScope<TState>(TState state)
        where TState : notnull
    {
        return null;
    }

    public bool IsEnabled(LogLevel logLevel)
    {
        return logLevel != LogLevel.None;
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

        var time = _timeProvider.GetUtcNow();
        var message = formatter(state, exception);
        var exceptionText = exception?.ToString();

        // Only an activity in the W3C format has a trace ID.
        var traceId = Activity.Current is { IdFormat: ActivityIdFormat.W3C } activity
            ? activity.TraceId.ToHexString()
            : null;

        _buffer.Append(number => new LogRecord
        {
            Number = number,
            Time = time,
            Level = GetRecordLevel(logLevel),
            Category = _categoryName,
            EventId = eventId.Id,
            EventName = eventId.Name,
            Message = message,
            TraceId = traceId,
            Exception = exceptionText,
        });
    }

    private static LogRecordLevel GetRecordLevel(LogLevel logLevel)
    {
        return logLevel switch
        {
            LogLevel.Trace => LogRecordLevel.Trace,
            LogLevel.Debug => LogRecordLevel.Debug,
            LogLevel.Information => LogRecordLevel.Information,
            LogLevel.Warning => LogRecordLevel.Warning,
            LogLevel.Error => LogRecordLevel.Error,
            _ => LogRecordLevel.Critical,
        };
    }
}
