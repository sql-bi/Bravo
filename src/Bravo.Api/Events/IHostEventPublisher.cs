using Bravo.Core.Activation;

namespace Bravo.Api.Events;

/// <summary>
/// Publishes host events to the web UI.
/// </summary>
/// <remarks>
/// A published event completes the <c>GET /events</c> requests that are waiting, and the host holds it for a web
/// UI that reads later.
/// </remarks>
public interface IHostEventPublisher
{
    void PublishActivation(ActivationRequest request);

    void PublishSettingsReadFailed();
}
