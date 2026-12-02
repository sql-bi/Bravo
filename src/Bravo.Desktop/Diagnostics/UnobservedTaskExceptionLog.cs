using System;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;

namespace Bravo.Desktop.Diagnostics;

/// <summary>
/// Logs unobserved task exceptions: the exceptions of faulted tasks that no code awaited or otherwise observed.
/// </summary>
/// <remarks>
/// Unlike an unhandled exception, an unobserved task exception does not end the process. The runtime raises
/// <see cref="TaskScheduler.UnobservedTaskException"/> only when the garbage collector finalizes the task, which
/// can be long after the failure, and on the finalizer thread, which must not block.
/// </remarks>
internal sealed partial class UnobservedTaskExceptionLog : IDisposable
{
    private readonly ILogger _logger;

    internal UnobservedTaskExceptionLog(ILogger logger)
    {
        _logger = logger;
    }

    /// <summary>
    /// Starts logging unobserved task exceptions to a logger of <paramref name="loggerFactory"/>.
    /// </summary>
    /// <remarks>
    /// Dispose the returned object to stop, before the log itself is disposed.
    /// </remarks>
    public static UnobservedTaskExceptionLog Attach(ILoggerFactory loggerFactory)
    {
        ArgumentNullException.ThrowIfNull(loggerFactory);

        var log = new UnobservedTaskExceptionLog(loggerFactory.CreateLogger<UnobservedTaskExceptionLog>());
        TaskScheduler.UnobservedTaskException += log.OnUnobservedTaskException;
        return log;
    }

    public void Dispose()
    {
        TaskScheduler.UnobservedTaskException -= OnUnobservedTaskException;
    }

    internal void OnUnobservedTaskException(object? sender, UnobservedTaskExceptionEventArgs e)
    {
        LogUnobservedTaskException(_logger, e.Exception);
    }
}
