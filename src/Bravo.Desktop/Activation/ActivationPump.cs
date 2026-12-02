using System;
using System.Threading;
using System.Threading.Tasks;
using Bravo.Api.Events;
using Bravo.Core.Activation;
using Bravo.Desktop.Shell;

namespace Bravo.Desktop.Activation;

/// <summary>
/// The single consumer of <see cref="IActivationChannel"/>.
/// </summary>
/// <remarks>
/// For each activation request, including the request of this process, it publishes an activation event for the web
/// UI and brings the main window to the foreground.
/// </remarks>
internal sealed class ActivationPump(IActivationChannel channel, IHostEventPublisher events)
{
    private readonly IActivationChannel _channel = channel;
    private readonly IHostEventPublisher _events = events;

    /// <summary>
    /// Processes the requests until <paramref name="cancellationToken"/> is canceled or the channel is completed.
    /// </summary>
    public async Task RunAsync(IMainWindow window, CancellationToken cancellationToken)
    {
        try
        {
            // ConfigureAwait(false): after the loop has waited for a request, it resumes on the thread pool, not
            // on the UI thread that started it. It must not depend on the message loop, which ends when the
            // window closes. IMainWindow.BringToForeground can be called from any thread.
            await foreach (var request in _channel.ReadAllAsync(cancellationToken).ConfigureAwait(false))
            {
                // The event is published first, so that the web UI can process the request while Windows
                // brings the window to the foreground.
                _events.PublishActivation(request);
                window.BringToForeground();
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
        }
    }
}
