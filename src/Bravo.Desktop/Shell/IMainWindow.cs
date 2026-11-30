using System;
using System.Threading;
using System.Threading.Tasks;

namespace Bravo.Desktop.Shell;

/// <summary>
/// The operations on the main window that the host needs. The implementation is a Windows Forms form, which
/// belongs to the thread that creates it: only <c>DesktopHost.Run</c> resolves this interface from the
/// container, on the STA thread. A service that needs the window takes <see cref="MainWindowDispatcher"/>.
/// </summary>
internal interface IMainWindow
{
    /// <summary>
    /// Raised once, on the UI thread, when the window is first shown.
    /// </summary>
    event EventHandler? Shown;

    /// <summary>
    /// Shows the window and runs its message loop on the calling thread. Returns when the window has closed.
    /// </summary>
    void RunMessageLoop();

    /// <summary>
    /// Asks the window to close. Can be called from any thread, also before the window is shown and after it has
    /// closed.
    /// </summary>
    void RequestClose();

    /// <summary>
    /// Restores the window if it is minimized and brings it to the foreground. Can be called from any thread.
    /// Does nothing when the window has no handle: it is not shown yet, or it has closed.
    /// </summary>
    void BringToForeground();

    /// <summary>
    /// Runs <paramref name="action"/> on the UI thread with the window handle, and returns its result. Can be
    /// called from any thread. An action that shows a modal dialog returns when the dialog closes. Returns
    /// <see langword="null"/> without running the action when the window has no handle: it is not shown yet, or
    /// it has closed.
    /// </summary>
    Task<T?> RunOnWindowAsync<T>(Func<nint, T?> action, CancellationToken cancellationToken)
        where T : class;
}
