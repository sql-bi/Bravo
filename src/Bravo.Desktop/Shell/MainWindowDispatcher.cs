using System;
using System.Threading;
using System.Threading.Tasks;

namespace Bravo.Desktop.Shell;

/// <summary>
/// Gives a service access to the main window from any thread, such as the thread of an API request.
/// </summary>
/// <remarks>
/// A service takes this class as a dependency, never <see cref="IMainWindow"/>. <see cref="MainWindowRunner"/>
/// attaches the window while its message loop runs.
/// </remarks>
internal sealed class MainWindowDispatcher
{
    private volatile IMainWindow? _window;

    /// <summary>
    /// Runs <paramref name="action"/> on the UI thread with the window handle, and returns its result.
    /// </summary>
    /// <returns>
    /// The result of the action, or <see langword="null"/>, without running the action, when no window is attached
    /// or the window has no handle.
    /// </returns>
    public Task<T?> RunAsync<T>(Func<nint, T?> action, CancellationToken cancellationToken)
        where T : class
    {
        if (_window is not { } window)
        {
            return Task.FromResult<T?>(null);
        }

        return window.RunOnWindowAsync(action, cancellationToken);
    }

    /// <summary>
    /// Returns the main window's handle, for a window that the main window must own, such as a sign-in window.
    /// </summary>
    /// <returns>
    /// The handle, or <see langword="null"/> if no window is attached or the window has no handle.
    /// </returns>
    public async Task<nint?> GetWindowHandleAsync(CancellationToken cancellationToken)
    {
        // Windows Forms requires reading the handle on the UI thread. It can also recreate the handle later, so
        // callers must read it each time they need it instead of caching it.
        var handle = await RunAsync<object>(windowHandle => windowHandle, cancellationToken).ConfigureAwait(false);

        return handle is nint value ? value : null;
    }

    public void Attach(IMainWindow window)
    {
        _window = window;
    }

    public void Detach()
    {
        _window = null;
    }
}
