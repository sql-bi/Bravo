using System;
using System.Threading;
using System.Windows.Forms;

namespace Bravo.Desktop.Diagnostics;

/// <summary>
/// Passes the first unhandled exception of the process, on any thread, to one
/// <see cref="IFatalExceptionHandler"/>.
/// </summary>
/// <remarks>
/// When the handler returns, the runtime terminates the process as it does for any unhandled exception: the
/// application never continues after an exception that no code handled.
/// </remarks>
internal sealed class LastChanceExceptionHandling
{
    private const int NoThread = 0;

    private readonly IFatalExceptionHandler _handler;
    private readonly Action _waitForTheEnd;
    private int _handlingThreadId;

    /// <summary>
    /// <paramref name="waitForTheEnd"/> is called on any other thread that has an unhandled exception while the
    /// handler runs.
    /// </summary>
    /// <remarks>
    /// It must never return: the runtime would otherwise terminate the process before the handler has finished.
    /// </remarks>
    internal LastChanceExceptionHandling(IFatalExceptionHandler handler, Action waitForTheEnd)
    {
        _handler = handler;
        _waitForTheEnd = waitForTheEnd;
    }

    /// <summary>
    /// Installs <paramref name="handler"/> for the unhandled exceptions of the process.
    /// </summary>
    /// <remarks>
    /// Call it before the first window is created: Windows Forms does not allow changing its unhandled exception
    /// mode after that.
    /// </remarks>
    public static void Install(IFatalExceptionHandler handler)
    {
        var handling = new LastChanceExceptionHandling(handler, static () => Thread.Sleep(Timeout.Infinite));

        // With ThrowException, Windows Forms lets an exception of an event handler propagate out of the message
        // loop, instead of showing its own dialog, where the user can choose to continue. threadScope: false
        // applies the mode to every thread.
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException, threadScope: false);
        AppDomain.CurrentDomain.UnhandledException += handling.OnUnhandledException;
    }

    internal void OnUnhandledException(object sender, UnhandledExceptionEventArgs e)
    {
        // The runtime raises this event on every thread that has an unhandled exception, possibly on several
        // threads at the same time.
        var threadId = Environment.CurrentManagedThreadId;
        var handlingThreadId = Interlocked.CompareExchange(ref _handlingThreadId, threadId, NoThread);
        if (handlingThreadId == threadId)
        {
            // A second unhandled exception on the thread that is already handling one. The process is
            // terminating: do not handle it again.
            return;
        }

        if (handlingThreadId != NoThread)
        {
            _waitForTheEnd();
            return;
        }

        var exception = e.ExceptionObject as Exception
            ?? new InvalidOperationException($"An object that is not an exception was thrown: {e.ExceptionObject}.");
        try
        {
            _handler.Handle(exception);
        }
        catch (Exception handlerException)
        {
            Environment.FailFast($"The handler failed for the fatal exception: {exception}", handlerException);
        }
    }
}
