using System.Threading;
using System.Threading.Tasks;
using Bravo.Platform.Windows.Network;
using Microsoft.Extensions.Hosting;

namespace Bravo.Desktop.Network;

/// <summary>
/// Makes the host read the proxy settings when it starts, and not at its first request.
/// </summary>
internal sealed class ProxySelectionStartup : IHostedService
{
    // ProxySelection is a singleton that reads the settings when it is created, and the host creates a
    // singleton when something first asks for it. The host creates this service when it starts, and with it
    // the selection that the constructor asks for. Created at the first request instead, the selection would
    // have a change of the proxy options that the user saved before that request: a change must apply at the
    // next start, as the options tell the user.
    public ProxySelectionStartup(ProxySelection selection)
    {
        _ = selection;
    }

    public Task StartAsync(CancellationToken cancellationToken)
    {
        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken)
    {
        return Task.CompletedTask;
    }
}
