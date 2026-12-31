using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;

namespace Bravo.Core.Startup;

/// <summary>
/// Holds the requests that the page hasn't handled yet: first the one from Bravo's own start, then one for each
/// instance that started later.
/// </summary>
internal sealed class StartupQueue
{
    private readonly Channel<StartupRequest> _channel = Channel.CreateUnbounded<StartupRequest>();

    public void Enqueue(StartupRequest request)
    {
        _channel.Writer.TryWrite(request);
    }

    public ValueTask<StartupRequest> DequeueAsync(CancellationToken cancellationToken)
    {
        return _channel.Reader.ReadAsync(cancellationToken);
    }
}
