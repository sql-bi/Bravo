using System.Threading;
using Bravo.Core.Activation;
using Bravo.Desktop.Activation;
using Microsoft.Extensions.Hosting;

namespace Bravo.Desktop.Shell;

/// <summary>
/// Runs the main window and ties it to the lifetime of the host.
/// </summary>
/// <remarks>
/// If the host stops first, the window closes. If the window closes first, <see cref="Run"/> returns and the
/// caller stops the host. Activation requests are processed from the moment the window is shown until it closes.
/// </remarks>
internal sealed class MainWindowRunner(
    IHostApplicationLifetime lifetime,
    IActivationChannel activations,
    ActivationPump pump,
    MainWindowDispatcher dispatcher)
{
    private readonly IHostApplicationLifetime _lifetime = lifetime;
    private readonly IActivationChannel _activations = activations;
    private readonly ActivationPump _pump = pump;
    private readonly MainWindowDispatcher _dispatcher = dispatcher;

    /// <summary>
    /// Runs the message loop of <paramref name="window"/> on the calling thread and returns when the window has
    /// closed.
    /// </summary>
    /// <remarks>
    /// Returns immediately, without showing the window, when the host is already stopping.
    /// </remarks>
    public void Run(IMainWindow window)
    {
        using var closed = new CancellationTokenSource();
        try
        {
            if (_lifetime.ApplicationStopping.IsCancellationRequested)
            {
                return;
            }

            // The pump starts when the window is shown: the requests posted before that wait in the channel. The
            // handler is async void, so an exception of the pump is unhandled and ends the process like any other
            // unhandled exception.
            window.Shown += async (_, _) => await _pump.RunAsync(window, closed.Token).ConfigureAwait(false);

            // The registration is disposed when the message loop ends. The caller then stops the host, and that
            // stop no longer calls RequestClose.
            using (_lifetime.ApplicationStopping.Register(window.RequestClose))
            {
                _dispatcher.Attach(window);
                window.RunMessageLoop();
            }
        }
        finally
        {
            _dispatcher.Detach();

            // Stop the pump and complete the channel. From now on Post returns Closed, and HandOverListener
            // answers a second process with ShuttingDown: that process retries until this one has released the
            // single-instance ownership.
            closed.Cancel();
            _activations.Complete();
        }
    }
}
