using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;

namespace Bravo.Core.Startup;

/// <summary>
/// Holds the command-line arguments that the page hasn't handled yet: first Bravo's own, then those of each later
/// start.
/// </summary>
internal sealed class StartupQueue
{
    private readonly Channel<CommandLineArguments> _channel = Channel.CreateUnbounded<CommandLineArguments>();

    public void Enqueue(CommandLineArguments arguments)
    {
        _channel.Writer.TryWrite(arguments);
    }

    public ValueTask<CommandLineArguments> DequeueAsync(CancellationToken cancellationToken)
    {
        return _channel.Reader.ReadAsync(cancellationToken);
    }
}
