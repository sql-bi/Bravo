using Bravo.Core.Activation;

namespace Bravo.Api.Events;

/// <summary>
/// Publishes host events to the web UI.
/// </summary>
/// <remarks>
/// Publishing an event completes any <c>GET /events</c> requests that are waiting. The host also keeps the
/// event for a web UI that reads it later.
/// </remarks>
public interface IHostEventPublisher
{
    void PublishActivation(AppActivationArguments arguments);

    void PublishSettingsReadFailed();
}
