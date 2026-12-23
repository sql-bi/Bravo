using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Bravo.Core.PowerBI.Desktop;

/// <summary>
/// Provides the reports that are open in Power BI Desktop, except those that are still loading.
/// </summary>
internal sealed class DesktopReportProvider(IDesktopInstanceDiscovery instanceDiscovery)
{
    private readonly DesktopEngineClient _engineClient = new();
    private readonly IDesktopInstanceDiscovery _instanceDiscovery = instanceDiscovery;

    public async Task<IReadOnlyList<DesktopReport>> GetReportsAsync(CancellationToken cancellationToken)
    {
        var instances = _instanceDiscovery.GetInstances();
        // Ask all of them at once, so that a slow instance doesn't hold up the others.
        var reports = await Task.WhenAll(instances.Select(instance => GetReportAsync(instance, cancellationToken)));

        return [.. reports.OfType<DesktopReport>()];
    }

    private async Task<DesktopReport?> GetReportAsync(
        DesktopInstance instance,
        CancellationToken cancellationToken)
    {
        var databases = await _engineClient.GetDatabaseNamesAsync(instance.Server, cancellationToken);

        return DesktopReport.Create(instance, databases);
    }
}
