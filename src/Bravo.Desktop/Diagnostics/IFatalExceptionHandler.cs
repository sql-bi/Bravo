using System;

namespace Bravo.Desktop.Diagnostics;

/// <summary>
/// Handles an unhandled exception before the process terminates.
/// </summary>
internal interface IFatalExceptionHandler
{
    /// <summary>
    /// Called at most once, on the thread where the exception was unhandled.
    /// </summary>
    /// <remarks>
    /// The runtime terminates the process when it returns.
    /// </remarks>
    void Handle(Exception exception);
}
