using System;
using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;

namespace Bravo.Platform.Windows.Tests.Fakes;

internal sealed class FakeLogger : ILogger
{
    public ConcurrentQueue<string> Entries { get; } = new();

    public IDisposable? BeginScope<TState>(TState state)
        where TState : notnull
    {
        return null;
    }

    public bool IsEnabled(LogLevel logLevel) => true;

    public void Log<TState>(
        LogLevel logLevel,
        EventId eventId,
        TState state,
        Exception? exception,
        Func<TState, Exception?, string> formatter)
    {
        Entries.Enqueue($"{logLevel}: {formatter(state, exception)} {exception}");
    }
}
