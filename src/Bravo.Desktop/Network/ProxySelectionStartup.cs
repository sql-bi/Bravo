using System.Threading;
using System.Threading.Tasks;
using Bravo.Platform.Windows.Network;
using Microsoft.Extensions.Hosting;

namespace Bravo.Desktop.Network;

/// <summary>
/// Forces the host to read the proxy settings at startup instead of on the first HTTP request.
/// </summary>
internal sealed class ProxySelectionStartup : IHostedService
{
    // ProxySelection is a singleton that reads the settings when it is constructed, and the container
    // constructs a singleton lazily, on first resolution. Injecting it here makes the host construct it at
    // startup, together with this hosted service.
    //
    // The application does not depend on this: DesktopHost.Run resolves ProxySelection before it starts the
    // host. This service covers a host that is started without Run, as the tests start it. Without it,
    // ProxySelection would be constructed on the first HTTP request and would pick up a proxy change that the
    // user saved before that request. A proxy change must apply only after a restart, as the options dialog
    // tells the user.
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
