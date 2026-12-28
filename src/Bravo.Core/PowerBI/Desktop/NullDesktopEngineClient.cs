using System;
using System.Threading;
using System.Threading.Tasks;
using Dax.Vpax.Tools;
using Microsoft.AnalysisServices.Tabular;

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

    public Task<Result<T>> ReadTablesAsync<T>(
        DesktopInstance instance,
        Func<IDesktopTableReader, Result<T>> read,
        CancellationToken cancellationToken)
        where T : notnull
    {
        return Task.FromResult<Result<T>>(DesktopReportErrors.ReportClosed);
    }

    public Task<Result<T>> UpdateModelAsync<T>(
        DesktopInstance instance,
        Func<Model, Result<T>> update,
        CancellationToken cancellationToken)
        where T : notnull
    {
        return Task.FromResult<Result<T>>(DesktopReportErrors.ReportClosed);
    }
}
