using System;
using System.Threading;
using System.Threading.Tasks;
using Bravo.Desktop.Shell;

namespace Bravo.Desktop.Tests.Shell;

/// <summary>
/// An <see cref="IMainWindow"/> without a real window: its message loop is a wait that ends when the window is
/// closed.
/// </summary>
internal sealed class FakeMainWindow : IMainWindow, IDisposable
{
    /// <summary>
    /// The window handle that <c>RunOnWindowAsync</c> passes to the function that it runs.
    /// </summary>
    public const nint Handle = 0x1234;

    private readonly ManualResetEventSlim _closed = new();
    private int _closeRequests;
    private int _foregroundRequests;
    private int _messageLoops;

    public event EventHandler? Shown;

    /// <summary>
    /// The action that runs while the window is open. It simulates the user or the host acting on the window.
    /// </summary>
    public Action WhileOpen { get; set; } = () => { };

    public int CloseRequests => Volatile.Read(ref _closeRequests);

    public int ForegroundRequests => Volatile.Read(ref _foregroundRequests);

    public int MessageLoops => Volatile.Read(ref _messageLoops);

    public void RunMessageLoop()
    {
        Interlocked.Increment(ref _messageLoops);
        Shown?.Invoke(this, EventArgs.Empty);
        WhileOpen();

        if (!_closed.Wait(TimeSpan.FromSeconds(30)))
        {
            throw new TimeoutException("Nothing closed the window.");
        }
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

    public Task<T?> RunOnWindowAsync<T>(Func<nint, T?> action, CancellationToken cancellationToken)
        where T : class
    {
        return Task.FromResult(action(Handle));
    }

    /// <summary>
    /// Closes the window, as the user does to exit the application.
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
