using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Bravo.Core;
using Bravo.Core.AnalysisServices;
using Bravo.Core.PowerBI.Desktop;
using Dax.Template.Model;
using Dax.Vpax.Tools;
using Microsoft.AnalysisServices.Tabular;
using DaxExpression = Dax.Metadata.DaxExpression;

namespace Bravo.Tests.Shared;

/// <summary>
/// Stands in for the engines of Power BI Desktop. Every engine has the same model.
/// </summary>
internal sealed class FakeDesktopEngineClient : FakeEngineClient, IDesktopEngineClient
{
    private readonly TaskCompletionSource _extractionCanceled = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TaskCompletionSource _extractionStarted = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TaskCompletionSource _previewCanceled = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TaskCompletionSource _previewStarted = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TaskCompletionSource _vpaxExtractionCanceled =
        new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TaskCompletionSource _vpaxExtractionStarted =
        new(TaskCreationOptions.RunContinuationsAsynchronously);
    private int _runningPreviewCount;

    /// <summary>
    /// What the extraction without the statistics returns. A test can replace it, as if the user changed the report.
    /// The measures get their expressions from <see cref="TomDatabase"/>, as in a real extraction.
    /// </summary>
    public Result<Dax.Metadata.Model> DaxModel { get; set; } = SampleDaxModel.Create();

    /// <summary>
    /// Why the engine can't calculate the tables of a preview, if it can't.
    /// </summary>
    public Error? PreviewFailure { get; set; }

    /// <summary>
    /// What the extraction with the statistics returns.
    /// </summary>
    public Result<VpaxTools.VpaxContent> VpaxContent { get; set; } = SampleVpaxFile.CreateContent();

    public Task ExtractionCanceled => _extractionCanceled.Task;

    public Task ExtractionStarted => _extractionStarted.Task;

    public Task PreviewCanceled => _previewCanceled.Task;

    public Task PreviewStarted => _previewStarted.Task;

    public Task VpaxExtractionCanceled => _vpaxExtractionCanceled.Task;

    public Task VpaxExtractionStarted => _vpaxExtractionStarted.Task;

    /// <summary>
    /// The number of extractions without the statistics that have started.
    /// </summary>
    public int ExtractionCount { get; private set; }

    /// <summary>
    /// The result of <see cref="CheckModelAsync"/>.
    /// </summary>
    public Result ModelCheck { get; set; } = Result.Success;

    /// <summary>
    /// The instances whose engine doesn't finish reading the model until a test removes them from this list.
    /// </summary>
    public IReadOnlyList<DesktopInstance> FrozenInstances { get; set; } = [];

    /// <summary>
    /// Keeps the engines working on the tables of a preview until a test sets it to <see langword="false"/>.
    /// </summary>
    public bool IsCalculating { get; set; }

    /// <summary>
    /// The number of previews whose tables the engines are calculating.
    /// </summary>
    public int RunningPreviewCount => _runningPreviewCount;

    /// <summary>
    /// Keeps the engines working on the statistics for a VPAX file until a test sets it to <see langword="false"/>. They
    /// still answer the other calls.
    /// </summary>
    public bool IsReadingStatistics { get; set; }

    public async Task<Result<VpaxTools.VpaxContent>> GetVpaxContentAsync(
        DesktopInstance instance,
        CancellationToken cancellationToken)
    {
        ExtractionCount++;
        _extractionStarted.TrySetResult();
        using var registration = cancellationToken.Register(() => _extractionCanceled.TrySetResult());
        // An extraction reads the measures first, so it misses the updates that arrive while it goes on.
        var expressions = Measures.ToDictionary(measure => measure.Name, measure => measure.Expression);
        await WaitWhileAsync(() => FrozenInstances.Contains(instance), cancellationToken);

        if (!DaxModel.IsSuccess)
        {
            return DaxModel.Error;
        }

        foreach (var measure in DaxModel.Value.Tables.SelectMany(table => table.Measures))
        {
            if (expressions.TryGetValue(measure.MeasureName.Name, out var expression))
            {
                measure.MeasureExpression = DaxExpression.GetExpression(expression);
            }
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

    public Task<Result> CheckModelAsync(DesktopInstance instance, CancellationToken cancellationToken)
    {
        return Task.FromResult(ModelCheck);
    }

    public async Task<Result<ModelChanges>> PreviewModelAsync(
        DesktopInstance instance,
        Func<Model, Result<ModelChanges>> change,
        int rowCount,
        CancellationToken cancellationToken)
    {
        _previewStarted.TrySetResult();
        using var registration = cancellationToken.Register(() => _previewCanceled.TrySetResult());
        Interlocked.Increment(ref _runningPreviewCount);
        try
        {
            await WaitWhileAsync(() => IsCalculating, cancellationToken);
        }
        finally
        {
            Interlocked.Decrement(ref _runningPreviewCount);
        }

        var changes = change(TomDatabase.CreateTrackedModel());
        if (!changes.IsSuccess)
        {
            return changes;
        }

        if (PreviewFailure is not null)
        {
            return PreviewFailure;
        }

        foreach (var table in changes.Value.ModifiedObjects.Where(table => table.Columns.Count > 0 && rowCount > 0))
        {
            table.Preview = CreateRows(table, rowCount);
        }

        return changes;
    }

    public async Task<Result<T>> ReadModelAsync<T>(
        DesktopInstance instance,
        Func<Model, Result<T>> read,
        CancellationToken cancellationToken)
        where T : notnull
    {
        await WaitWhileAsync(() => FrozenInstances.Contains(instance), cancellationToken);

        return read(TomDatabase.Model);
    }

    public Task<Result<T>> ReadTablesAsync<T>(
        DesktopInstance instance,
        Func<TableReader, Result<T>> read,
        CancellationToken cancellationToken)
        where T : notnull
    {
        return ReadTablesAsync(read, cancellationToken);
    }

    public Task<Result<T>> UpdateModelAsync<T>(
        DesktopInstance instance,
        Func<Model, Result<T>> update,
        CancellationToken cancellationToken)
        where T : notnull
    {
        return UpdateModelAsync(update, cancellationToken);
    }

    /// <summary>
    /// Creates rows with values such as "Year 1", in the same types as the library.
    /// </summary>
    private static List<object> CreateRows(ModelChanges.TableChanges table, int rowCount)
    {
        return
        [
            .. Enumerable.Range(1, rowCount).Select(
                row => table.Columns.ToDictionary(column => column.Name, column => (object)$"{column.Name} {row}")),
        ];
    }
}
