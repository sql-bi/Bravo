using System;
using System.Drawing;
using System.Runtime.ExceptionServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Xunit;

namespace Bravo.Desktop.Tests.WebView;

/// <summary>
/// A form on its own STA thread with a message loop, like the application's main form. WebView2 must be created
/// and used on the UI thread of its window, and a test doesn't stay on one thread.
/// </summary>
internal sealed class WebViewTestWindow : IAsyncDisposable
{
    private readonly TaskCompletionSource<Form> _shown = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TaskCompletionSource _loopEnded = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly Thread _thread;
    private ExceptionDispatchInfo? _loopFailure;

    public WebViewTestWindow()
    {
        _thread = new Thread(RunMessageLoop) { IsBackground = true, Name = nameof(WebViewTestWindow) };
        _thread.SetApartmentState(ApartmentState.STA);
        _thread.Start();
    }

    /// <summary>
    /// Invokes the callback on the UI thread with the form, and returns its result. The continuations of the
    /// awaits in the callback run on that thread.
    /// </summary>
    public async Task<T> InvokeAsync<T>(Func<Form, Task<T>> callback)
    {
        var form = await _shown.Task.WaitAsync(TestContext.Current.CancellationToken);
        var completion = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        form.BeginInvoke(() => CompleteAsync(callback, form, completion));

        // An event handler that throws ends the message loop, and the callback with it.
        var first = await Task.WhenAny(completion.Task, _loopEnded.Task).WaitAsync(TestContext.Current.CancellationToken);
        if (first != completion.Task)
        {
            _loopFailure?.Throw();
            throw new InvalidOperationException("The message loop ended before the callback completed.");
        }

        return await completion.Task;
    }

    /// <summary>
    /// Gets a value on the UI thread.
    /// </summary>
    public Task<T> GetAsync<T>(Func<Form, T> getter)
    {
        return InvokeAsync(form => Task.FromResult(getter(form)));
    }

    public async Task InvokeAsync(Func<Form, Task> callback)
    {
        _ = await InvokeAsync(async form =>
        {
            await callback(form);
            return true;
        });
    }

    public Task InvokeAsync(Action<Form> callback)
    {
        return InvokeAsync(form =>
        {
            callback(form);
            return Task.CompletedTask;
        });
    }

    public async ValueTask DisposeAsync()
    {
        if (_shown.Task.IsCompletedSuccessfully)
        {
            var form = await _shown.Task;
            try
            {
                form.BeginInvoke(form.Close);
            }
            catch (InvalidOperationException)
            {
                // The message loop has already ended.
            }
        }

        _thread.Join();
        _loopFailure?.Throw();
    }

    private static async void CompleteAsync<T>(Func<Form, Task<T>> callback, Form form, TaskCompletionSource<T> completion)
    {
        try
        {
            completion.TrySetResult(await callback(form));
        }
        catch (Exception exception)
        {
            completion.TrySetException(exception);
        }
    }

    private void RunMessageLoop()
    {
        try
        {
            // As in the application, an exception that an event handler throws propagates out of the message
            // loop. Here it fails the test.
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException, threadScope: true);

            // The form is a real window that is positioned off every screen, so nobody sees it.
            using var form = new Form
            {
                ShowInTaskbar = false,
                StartPosition = FormStartPosition.Manual,
                Location = new Point(-20000, -20000),
                Size = new Size(800, 600),
            };
            form.Shown += (_, _) => _shown.TrySetResult(form);
            Application.Run(form);
        }
        catch (Exception exception)
        {
            _loopFailure = ExceptionDispatchInfo.Capture(exception);
            _shown.TrySetException(exception);
        }
        finally
        {
            _loopEnded.TrySetResult();
        }
    }
}
