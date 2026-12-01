using System;
using System.Drawing;
using System.Runtime.ExceptionServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Xunit;

namespace Bravo.Desktop.Tests.WebView;

/// <summary>
/// A window on a dedicated thread with a message loop, like the main window of the application. A WebView2 must
/// be created and used on the UI thread of its window, and a test does not stay on one thread.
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
    /// Runs an action on the UI thread of the window, passes the window to it and returns its result. The
    /// continuations of the awaits in the action run on that thread.
    /// </summary>
    public async Task<T> InvokeAsync<T>(Func<Form, Task<T>> action)
    {
        var form = await _shown.Task.WaitAsync(TestContext.Current.CancellationToken);
        var completion = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        form.BeginInvoke(() => CompleteAsync(action, form, completion));

        // An event handler that throws ends the message loop, and the action with it.
        var first = await Task.WhenAny(completion.Task, _loopEnded.Task).WaitAsync(TestContext.Current.CancellationToken);
        if (first != completion.Task)
        {
            _loopFailure?.Throw();
            throw new InvalidOperationException("The message loop of the window ended before the action did.");
        }

        return await completion.Task;
    }

    public async Task InvokeAsync(Action<Form> action)
    {
        _ = await InvokeAsync(form =>
        {
            action(form);
            return Task.FromResult(true);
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

    private static async void CompleteAsync<T>(Func<Form, Task<T>> action, Form form, TaskCompletionSource<T> completion)
    {
        try
        {
            completion.TrySetResult(await action(form));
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
            // As in the application, an exception thrown by an event handler propagates out of the message loop.
            // Here it fails the test.
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException, threadScope: true);

            // The window is positioned outside every screen: it is a real window, and nobody sees it.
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
