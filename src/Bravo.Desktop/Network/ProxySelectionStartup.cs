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
    // the selection that the constructor asks for. The application has the selection before that:
    // DesktopHost.Run asks for it before it starts the host. This service is for a host that is started
    // without Run, as the tests start it. There the selection would otherwise be created at the first request,
    // with a change of the proxy options that the user saved before that request: a change must apply at the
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
