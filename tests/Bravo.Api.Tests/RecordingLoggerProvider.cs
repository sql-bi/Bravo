using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using Microsoft.Extensions.Logging;

namespace Bravo.Api.Tests;

/// <summary>
/// Records every log entry, regardless of level or category.
/// </summary>
internal sealed class RecordingLoggerProvider : ILoggerProvider
{
    private readonly ConcurrentQueue<RecordedLog> _records = new();

    public IReadOnlyList<RecordedLog> Records => [.. _records];

    public ILogger CreateLogger(string categoryName)
    {
        return new RecordingLogger(categoryName, _records);
    }

    public void Dispose()
    {
    }

    private sealed class RecordingLogger(string category, ConcurrentQueue<RecordedLog> records) : ILogger
    {
        private readonly string _category = category;
        private readonly ConcurrentQueue<RecordedLog> _records = records;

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
            var traceId = Activity.Current?.TraceId.ToHexString();
            _records.Enqueue(new RecordedLog(logLevel, _category, eventId, formatter(state, exception), exception, traceId));
        }
    }
}

// TraceId is the current trace ID at the time the entry was logged, or null if no activity was current.
internal sealed record RecordedLog(
    LogLevel Level,
    string Category,
    EventId EventId,
    string Message,
    Exception? Exception,
    string? TraceId);
