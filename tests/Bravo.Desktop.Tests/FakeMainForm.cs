using System;
using System.Threading;

namespace Bravo.Desktop.Tests;

/// <summary>
/// An <see cref="IMainForm"/> without a window. Its message loop simply waits until the form is closed.
/// </summary>
internal sealed class FakeMainForm : IMainForm, IDisposable
{
    private readonly ManualResetEventSlim _closed = new();
    private int _closeRequests;
    private int _messageLoops;

    /// <summary>
    /// Gets or sets the action that runs while the form is open. It stands in for the user or the host acting
    /// on the form.
    /// </summary>
    public Action WhileOpen { get; set; } = () => { };

    public int CloseRequests => Volatile.Read(ref _closeRequests);

    public int MessageLoops => Volatile.Read(ref _messageLoops);

    public void RunMessageLoop()
    {
        Interlocked.Increment(ref _messageLoops);
        WhileOpen();

        if (!_closed.Wait(TimeSpan.FromSeconds(30)))
        {
            throw new TimeoutException("Nothing closed the form.");
        }
    }

    public void RequestClose()
    {
        Interlocked.Increment(ref _closeRequests);
        _closed.Set();
    }

    /// <summary>
    /// Closes the form, as a user does to exit the application.
    /// </summary>
    public void Close()
    {
        _closed.Set();
    }

    public void Dispose()
    {
        _closed.Dispose();
    }
}
