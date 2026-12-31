using System;
using System.Threading;
using System.Threading.Tasks;
using Bravo.Core.AnalysisServices;
using Dax.Template.Model;
using Dax.Vpax.Tools;
using Model = Microsoft.AnalysisServices.Tabular.Model;

namespace Bravo.Core.PowerBI.Desktop;

/// <summary>
/// An implementation of <see cref="IDesktopEngineClient"/> that finds no models. Use it together with
/// <see cref="NullDesktopInstanceDiscovery"/>.
/// </summary>
internal sealed class NullDesktopEngineClient : IDesktopEngineClient
{
    public Task<Result> CheckModelAsync(DesktopInstance instance, CancellationToken cancellationToken)
    {
        return Task.FromResult<Result>(DesktopReportErrors.ReportClosed);
    }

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

    public Task<Result<ModelChanges>> PreviewModelAsync(
        DesktopInstance instance,
        Func<Model, Result<ModelChanges>> change,
        int rowCount,
        CancellationToken cancellationToken)
    {
        return Task.FromResult<Result<ModelChanges>>(DesktopReportErrors.ReportClosed);
    }

    public Task<Result<T>> ReadModelAsync<T>(
        DesktopInstance instance,
        Func<Model, Result<T>> read,
        CancellationToken cancellationToken)
        where T : notnull
    {
        return Task.FromResult<Result<T>>(DesktopReportErrors.ReportClosed);
    }

    public Task<Result<T>> ReadTablesAsync<T>(
        DesktopInstance instance,
        Func<TableReader, Result<T>> read,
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
