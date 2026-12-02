using System;
using System.Threading;
using System.Threading.Tasks;

namespace Bravo.Desktop.Shell;

/// <summary>
/// The operations on the main window that the host needs.
/// </summary>
/// <remarks>
/// The implementation is a Windows Forms form, which belongs to the thread that creates it: only
/// <c>DesktopHost.Run</c> resolves this interface from the container, on the STA thread. A service that needs the
/// window takes <see cref="MainWindowDispatcher"/>.
/// </remarks>
internal interface IMainWindow
{
    /// <summary>
    /// Raised once, on the UI thread, when the window is first shown.
    /// </summary>
    event EventHandler? Shown;

    /// <summary>
    /// Shows the window and runs its message loop on the calling thread.
    /// </summary>
    /// <remarks>
    /// Returns when the window has closed.
    /// </remarks>
    void RunMessageLoop();

    /// <summary>
    /// Asks the window to close.
    /// </summary>
    /// <remarks>
    /// Can be called from any thread, also before the window is shown and after it has closed.
    /// </remarks>
    void RequestClose();

    /// <summary>
    /// Restores the window if it is minimized and brings it to the foreground.
    /// </summary>
    /// <remarks>
    /// Can be called from any thread. Does nothing when the window has no handle: it is not shown yet, or it has
    /// closed.
    /// </remarks>
    void BringToForeground();

    /// <summary>
    /// Runs <paramref name="action"/> on the UI thread with the window handle, and returns its result.
    /// </summary>
    /// <remarks>
    /// Can be called from any thread. An action that shows a modal dialog returns when the dialog closes.
    /// </remarks>
    /// <returns>
    /// The result of the action, or <see langword="null"/>, without running the action, when the window has no
    /// handle: it is not shown yet, or it has closed.
    /// </returns>
    Task<T?> RunOnWindowAsync<T>(Func<nint, T?> action, CancellationToken cancellationToken)
        where T : class;
}
