using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Hosting;

namespace Bravo.Desktop.Hosting;

/// <summary>
/// An <see cref="IHostLifetime"/> that does nothing.
/// </summary>
/// <remarks>
/// It replaces <c>ConsoleLifetime</c>, which stops the host on Ctrl+C or SIGTERM: this process has no console, and
/// <c>MainWindowRunner</c> ties the host to the main window.
/// </remarks>
internal sealed class DesktopHostLifetime : IHostLifetime
{
    public Task WaitForStartAsync(CancellationToken cancellationToken)
    {
        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken)
    {
        return Task.CompletedTask;
    }
}
