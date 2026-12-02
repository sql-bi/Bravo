using System;
using Bravo.Core.Activation;

namespace Bravo.Platform.Windows.SingleInstance;

/// <summary>
/// Decodes the payload of a second process and posts the request to <see cref="IActivationChannel"/>.
/// </summary>
/// <remarks>
/// <see cref="HandOverReply.Accepted"/> means that the request is in the queue, not that it has been processed.
/// </remarks>
public sealed class ActivationHandOverReceiver(IActivationChannel channel) : IHandOverReceiver
{
    private readonly IActivationChannel _channel = channel;

    public HandOverReply Receive(ReadOnlyMemory<byte> payload)
    {
        if (!ActivationPayload.TryDecode(payload.Span, out var request))
        {
            return HandOverReply.InvalidRequest;
        }

        return _channel.Post(request) switch
        {
            ActivationPostResult.Accepted => HandOverReply.Accepted,
            ActivationPostResult.Full => HandOverReply.Busy,
            _ => HandOverReply.ShuttingDown,
        };
    }
}
