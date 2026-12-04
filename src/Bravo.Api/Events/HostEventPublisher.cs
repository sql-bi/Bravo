using System;
using Bravo.Core.Activation;

namespace Bravo.Api.Events;

internal sealed class HostEventPublisher(HostEventBuffer buffer) : IHostEventPublisher
{
    private readonly HostEventBuffer _buffer = buffer;

    public void PublishActivation(AppActivationArguments arguments)
    {
        ArgumentNullException.ThrowIfNull(arguments);

        var activation = ActivationEvent.FromArguments(arguments);
        _buffer.Append(number => new HostEvent
        {
            Number = number,
            Kind = HostEventKind.Activation,
            Activation = activation,
        });
    }

    public void PublishSettingsReadFailed()
    {
        _buffer.Append(number => new HostEvent { Number = number, Kind = HostEventKind.SettingsReadFailed });
    }
}
