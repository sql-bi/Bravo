using System;
using System.Threading;
using System.Threading.Tasks;

namespace Bravo.Desktop;

/// <summary>
/// Lets a service invoke a callback on the main form's UI thread from any thread, such as the thread of an API
/// request.
/// </summary>
/// <remarks>
/// A service depends on this class and never on <see cref="IMainForm"/>, because resolving the form creates it
/// on the calling thread. <c>BravoApplication.Run</c> attaches the form while its message loop runs.
/// </remarks>
internal sealed class MainFormDispatcher
{
    private volatile IMainForm? _mainForm;

    /// <inheritdoc cref="IMainForm.InvokeAsync"/>
    /// <returns>
    /// The callback result, or <see langword="null"/> without invoking the callback if no form is
    /// attached or the form has no window handle.
    /// </returns>
    public Task<T?> InvokeAsync<T>(Func<nint, T?> callback, CancellationToken cancellationToken)
        where T : class
    {
        return _mainForm is { } mainForm
            ? mainForm.InvokeAsync(callback, cancellationToken)
            : Task.FromResult<T?>(null);
    }

    /// <summary>
    /// Returns the main form's window handle, for a window that another thread shows and that the form must
    /// own, such as the Windows credential dialog.
    /// </summary>
    /// <returns>
    /// The handle, or <see langword="null"/> if no form is attached or the form has no window handle.
    /// </returns>
    public async Task<nint?> GetWindowHandleAsync(CancellationToken cancellationToken)
    {
        // Windows Forms requires that the handle is read on the UI thread. It can also create the handle again
        // later, so a caller gets the handle each time it needs it and doesn't keep it.
        var handle = await InvokeAsync<object>(static handle => handle, cancellationToken).ConfigureAwait(false);

        return handle is nint value ? value : null;
    }

    public void Attach(IMainForm mainForm)
    {
        _mainForm = mainForm;
    }

    public void Detach()
    {
        _mainForm = null;
    }
}
