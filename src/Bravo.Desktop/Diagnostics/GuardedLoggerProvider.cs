using Microsoft.Extensions.Logging;

namespace Bravo.Desktop.Diagnostics;

/// <summary>
/// Wraps a logger provider and swallows the exceptions that its loggers throw, so that a log record that cannot
/// be written never fails the code that logs.
/// </summary>
/// <remarks>
/// It forwards the scope provider of the logger factory to the wrapped provider, if that provider supports external
/// scopes: the scopes carry the trace ID.
/// </remarks>
internal sealed class GuardedLoggerProvider(ILoggerProvider inner) : ILoggerProvider, ISupportExternalScope
{
    private readonly ILoggerProvider _inner = inner;

    public ILogger CreateLogger(string categoryName)
    {
        return new GuardedLogger(_inner.CreateLogger(categoryName));
    }

    public void Dispose()
    {
        _inner.Dispose();
    }

    public void SetScopeProvider(IExternalScopeProvider scopeProvider)
    {
        if (_inner is ISupportExternalScope inner)
        {
            inner.SetScopeProvider(scopeProvider);
        }
    }
}
