using System;
using System.Threading;
using System.Threading.Tasks;

namespace Bravo.Desktop;

/// <summary>
/// Defines the operations that the host performs on the main form.
/// </summary>
/// <remarks>
/// A form belongs to the thread that creates it. For this reason, only <c>BravoApplication.Run</c> resolves
/// this interface from the container, and it does so on the STA thread. A service that needs the form depends
/// on <see cref="MainFormDispatcher"/> instead.
/// </remarks>
internal interface IMainForm
{
    /// <summary>
    /// Shows the form and runs its message loop on the calling thread. This method returns after the form closes.
    /// </summary>
    /// <returns>
    /// The process exit code, which is <see cref="ExitCode.Success"/> unless a WebView2 failure closed the form.
    /// </returns>
    int RunMessageLoop();

    /// <summary>
    /// Requests that the form close. This method is thread-safe and can be called before the form is shown or
    /// after it has closed.
    /// </summary>
    void RequestClose();

    /// <summary>
    /// Restores the form if it's minimized and brings it to the foreground. This method is thread-safe, and it
    /// does nothing if the form has no window handle.
    /// </summary>
    void BringToForeground();

    /// <summary>
    /// Invokes the specified callback on the form's UI thread, with the window handle as its argument. This
    /// method is thread-safe.
    /// </summary>
    /// <returns>
    /// The callback result, or <see langword="null"/> without invoking the callback if the form has no
    /// window handle, because it isn't shown yet or it has closed, or if the form closes before the callback
    /// runs.
    /// </returns>
    Task<T?> InvokeAsync<T>(Func<nint, T?> callback, CancellationToken cancellationToken)
        where T : class;
}
