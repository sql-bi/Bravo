using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Bravo.Core;
using Bravo.Core.PowerBI.Desktop;
using Dax.Vpax.Tools;
using Microsoft.AnalysisServices.Tabular;

namespace Bravo.Tests.Shared;

/// <summary>
/// Stands in for the engines of Power BI Desktop. Every engine has the same model.
/// </summary>
internal sealed class FakeDesktopEngineClient : IDesktopEngineClient
{
    private readonly TaskCompletionSource _extractionCanceled = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TaskCompletionSource _extractionStarted = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TaskCompletionSource _vpaxExtractionCanceled =
        new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TaskCompletionSource _vpaxExtractionStarted =
        new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>
    /// What the extraction without the statistics returns. A test can replace it, as if the user changed the report.
    /// </summary>
    public Result<Dax.Metadata.Model> DaxModel { get; set; } = SampleDaxModel.Create();

    /// <summary>
    /// The Tabular database that goes with <see cref="DaxModel"/>.
    /// </summary>
    public Database TomDatabase { get; } = SampleVpaxFile.CreateDatabase();

    /// <summary>
    /// What the extraction with the statistics returns.
    /// </summary>
    public Result<VpaxTools.VpaxContent> VpaxContent { get; set; } = SampleVpaxFile.CreateContent();

    public Task ExtractionCanceled => _extractionCanceled.Task;

    public Task ExtractionStarted => _extractionStarted.Task;

    public Task VpaxExtractionCanceled => _vpaxExtractionCanceled.Task;

    public Task VpaxExtractionStarted => _vpaxExtractionStarted.Task;

    public bool HasModel { get; set; } = true;

    /// <summary>
    /// The instances whose engine doesn't answer until a test removes them from this list.
    /// </summary>
    public IReadOnlyList<DesktopInstance> FrozenInstances { get; set; } = [];

    /// <summary>
    /// Keeps the engines working on the statistics for a VPAX file until a test sets it to <see langword="false"/>. They
    /// still answer the other calls.
    /// </summary>
    public bool IsReadingStatistics { get; set; }

    public async Task<Result<VpaxTools.VpaxContent>> GetVpaxContentAsync(
        DesktopInstance instance,
        CancellationToken cancellationToken)
    {
        _extractionStarted.TrySetResult();
        using var registration = cancellationToken.Register(() => _extractionCanceled.TrySetResult());
        await WaitWhileAsync(() => FrozenInstances.Contains(instance), cancellationToken);

        if (!DaxModel.IsSuccess)
        {
            return DaxModel.Error;
        }

        return new VpaxTools.VpaxContent
        {
            DaxModel = DaxModel.Value,
            TomDatabase = TomDatabase,
        };
    }

    public async Task<Result<VpaxTools.VpaxContent>> GetVpaxContentWithStatisticsAsync(
        DesktopInstance instance,
        CancellationToken cancellationToken)
    {
        _vpaxExtractionStarted.TrySetResult();
        using var registration = cancellationToken.Register(() => _vpaxExtractionCanceled.TrySetResult());
        await WaitWhileAsync(() => IsReadingStatistics, cancellationToken);

        return VpaxContent;
    }

    public async Task<bool> HasModelAsync(DesktopInstance instance, CancellationToken cancellationToken)
    {
        await WaitWhileAsync(() => FrozenInstances.Contains(instance), cancellationToken);

        return HasModel;
    }

    private static async Task WaitWhileAsync(Func<bool> condition, CancellationToken cancellationToken)
    {
        while (condition())
        {
            await Task.Delay(TimeSpan.FromMilliseconds(10), cancellationToken);
        }
    }
}
