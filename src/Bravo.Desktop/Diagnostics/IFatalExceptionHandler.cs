using System;

namespace Bravo.Desktop.Diagnostics;

/// <summary>
/// Handles an unhandled exception before the process terminates.
/// </summary>
internal interface IFatalExceptionHandler
{
    /// <summary>
    /// Called at most once, on the thread where the exception was unhandled. The runtime terminates the process
    /// when it returns.
    /// </summary>
    void Handle(Exception exception);
}
