using System.Threading;
using System.Threading.Tasks;
using Dax.Vpax.Tools;

namespace Bravo.Core.PowerBI.Desktop;

/// <summary>
/// An implementation of <see cref="IDesktopEngineClient"/> that finds no models. Use it together with
/// <see cref="NullDesktopInstanceDiscovery"/>.
/// </summary>
internal sealed class NullDesktopEngineClient : IDesktopEngineClient
{
    public Task<Result<VpaxTools.VpaxContent>> GetVpaxContentAsync(
        DesktopInstance instance,
        CancellationToken cancellationToken)
    {
        return Task.FromResult<Result<VpaxTools.VpaxContent>>(DesktopReportErrors.ReportClosed);
    }

    public Task<Result<VpaxTools.VpaxContent>> GetVpaxContentWithStatisticsAsync(
        DesktopInstance instance,
        CancellationToken cancellationToken)
    {
        return Task.FromResult<Result<VpaxTools.VpaxContent>>(DesktopReportErrors.ReportClosed);
    }

    public Task<bool> HasModelAsync(DesktopInstance instance, CancellationToken cancellationToken)
    {
        return Task.FromResult(false);
    }
}
