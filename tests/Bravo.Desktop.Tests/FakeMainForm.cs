using System;
using System.Threading;
using System.Threading.Tasks;

namespace Bravo.Desktop.Tests;

/// <summary>
/// An <see cref="IMainForm"/> without a window. Its message loop simply waits until the form is closed.
/// </summary>
internal sealed class FakeMainForm : IMainForm, IDisposable
{
    /// <summary>
    /// The window handle that <see cref="InvokeAsync"/> passes to the callback.
    /// </summary>
    public const nint Handle = 0x1234;

    private readonly ManualResetEventSlim _closed = new();
    private int _closeRequests;
    private int _foregroundRequests;
    private int _messageLoops;

    /// <summary>
    /// Gets or sets the action that runs while the form is open. It stands in for the user or the host acting
    /// on the form.
    /// </summary>
    public Action WhileOpen { get; set; } = () => { };

    public int CloseRequests => Volatile.Read(ref _closeRequests);

    public int ForegroundRequests => Volatile.Read(ref _foregroundRequests);

    public int MessageLoops => Volatile.Read(ref _messageLoops);

    /// <summary>
    /// Gets or sets the exit code that the message loop returns.
    /// </summary>
    public int ExitCode { get; set; } = Desktop.ExitCode.Success;

    public int RunMessageLoop()
    {
        Interlocked.Increment(ref _messageLoops);
        WhileOpen();

        if (!_closed.Wait(TimeSpan.FromSeconds(30)))
        {
            throw new TimeoutException("Nothing closed the form.");
        }

        return ExitCode;
    }

    public void RequestClose()
    {
        Interlocked.Increment(ref _closeRequests);
        _closed.Set();
    }

    public void BringToForeground()
    {
        Interlocked.Increment(ref _foregroundRequests);
    }

    public Task<T?> InvokeAsync<T>(Func<nint, T?> callback, CancellationToken cancellationToken)
        where T : class
    {
        return Task.FromResult(callback(Handle));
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
