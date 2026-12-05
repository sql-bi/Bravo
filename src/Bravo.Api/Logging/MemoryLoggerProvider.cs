using System;
using Microsoft.Extensions.Logging;

namespace Bravo.Api.Logging;

/// <summary>
/// A logger provider that writes log records to the <see cref="LogBuffer"/>.
/// </summary>
internal sealed class MemoryLoggerProvider(LogBuffer buffer, TimeProvider timeProvider) : ILoggerProvider
{
    private readonly LogBuffer _buffer = buffer;
    private readonly TimeProvider _timeProvider = timeProvider;

    public ILogger CreateLogger(string categoryName)
    {
        return new MemoryLogger(categoryName, _buffer, _timeProvider);
    }

    public void Dispose()
    {
    }
}
