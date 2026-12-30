using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Bravo.Core;
using Bravo.Core.PowerBI.Desktop;
using Dax.Template.Model;
using Dax.Vpax.Tools;
using Microsoft.AnalysisServices.Tabular;
using DaxExpression = Dax.Metadata.DaxExpression;

namespace Bravo.Tests.Shared;

/// <summary>
/// Stands in for the engines of Power BI Desktop. Every engine has the same model.
/// </summary>
internal sealed class FakeDesktopEngineClient : IDesktopEngineClient
{
    private readonly TaskCompletionSource _extractionCanceled = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TaskCompletionSource _extractionStarted = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TaskCompletionSource _previewCanceled = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TaskCompletionSource _previewStarted = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TaskCompletionSource _tableReadCanceled =
        new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TaskCompletionSource _tableReadStarted = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TaskCompletionSource _updateCanceled = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TaskCompletionSource _updateStarted = new(TaskCreationOptions.RunContinuationsAsynchronously);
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
    /// The Tabular database that goes with <see cref="DaxModel"/>. The updates change it, and a test can change it too,
    /// as if the user changed the report.
    /// </summary>
    public Database TomDatabase { get; private set; } = SampleVpaxFile.CreateDatabase();

    /// <summary>
    /// The measures of <see cref="TomDatabase"/>.
    /// </summary>
    public MeasureCollection Measures => TomDatabase.Model.Tables["Sales"].Measures;

    /// <summary>
    /// Why the engine can't calculate the tables of a preview, if it can't.
    /// </summary>
    public Error? PreviewFailure { get; set; }

    /// <summary>
    /// The errors that the engine returns after the rows of a table, by the name of the table.
    /// </summary>
    public IReadOnlyDictionary<string, Error> QueryFailures { get; set; } = new Dictionary<string, Error>();

    /// <summary>
    /// The table that Power BI Desktop refreshes while its rows are being read, if any.
    /// </summary>
    public string? RefreshedTable { get; set; }

    /// <summary>
    /// What happens when the caller has read all the tables and looks for refreshed ones.
    /// </summary>
    public Action? OnRefreshCheck { get; set; }

    /// <summary>
    /// Why the engine can't count the rows of a table, if it can't.
    /// </summary>
    public Error? RowCountFailure { get; set; }

    /// <summary>
    /// The data of the report. As in the engine, the name of each column includes the table.
    /// </summary>
    public IReadOnlyList<DataTable> Tables { get; set; } = [SampleTable.Create("Sales", rowCount: 2)];

    /// <summary>
    /// The error that each measure gets from an update, by the name of the measure.
    /// </summary>
    public IReadOnlyDictionary<string, string> UpdateErrors { get; set; } = new Dictionary<string, string>();

    /// <summary>
    /// Why the engine refuses an update, if it does.
    /// </summary>
    public Error? UpdateFailure { get; set; }

    /// <summary>
    /// What the extraction with the statistics returns.
    /// </summary>
    public Result<VpaxTools.VpaxContent> VpaxContent { get; set; } = SampleVpaxFile.CreateContent();

    public Task ExtractionCanceled => _extractionCanceled.Task;

    public Task ExtractionStarted => _extractionStarted.Task;

    public Task PreviewCanceled => _previewCanceled.Task;

    public Task PreviewStarted => _previewStarted.Task;

    public Task TableReadCanceled => _tableReadCanceled.Task;

    public Task TableReadStarted => _tableReadStarted.Task;

    public Task UpdateCanceled => _updateCanceled.Task;

    public Task UpdateStarted => _updateStarted.Task;

    public Task VpaxExtractionCanceled => _vpaxExtractionCanceled.Task;

    public Task VpaxExtractionStarted => _vpaxExtractionStarted.Task;

    /// <summary>
    /// The number of extractions without the statistics that have started.
    /// </summary>
    public int ExtractionCount { get; private set; }

    public bool HasModel { get; set; } = true;

    /// <summary>
    /// The instances whose engine doesn't answer until a test removes them from this list.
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
    /// Makes the updates wait, as during a data refresh, until a test sets it to <see langword="false"/>.
    /// </summary>
    public bool IsRefreshing { get; set; }

    /// <summary>
    /// Makes the engine complete an update even if the caller cancels it.
    /// </summary>
    public bool IgnoresUpdateCancellation { get; set; }

    /// <summary>
    /// The tables whose engine stops after each batch of rows until a test removes them from this list.
    /// </summary>
    public IReadOnlyList<string> SlowTables { get; set; } = [];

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

    public async Task<bool> HasModelAsync(DesktopInstance instance, CancellationToken cancellationToken)
    {
        await WaitWhileAsync(() => FrozenInstances.Contains(instance), cancellationToken);

        return HasModel;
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

        foreach (var table in changes.Value.ModifiedObjects.Where(table => table.Columns.Count > 0))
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
        Func<IDesktopTableReader, Result<T>> read,
        CancellationToken cancellationToken)
        where T : notnull
    {
        return Task.Run(() => read(new FakeDesktopTableReader(this, cancellationToken)), cancellationToken);
    }

    public async Task<Result<T>> UpdateModelAsync<T>(
        DesktopInstance instance,
        Func<Model, Result<T>> update,
        CancellationToken cancellationToken)
        where T : notnull
    {
        _updateStarted.TrySetResult();
        using var registration = cancellationToken.Register(() => _updateCanceled.TrySetResult());
        await WaitWhileAsync(
            () => IsRefreshing,
            IgnoresUpdateCancellation ? CancellationToken.None : cancellationToken);

        var model = TomDatabase.CreateTrackedModel();
        var result = update(model);
        if (!result.IsSuccess)
        {
            return result;
        }

        if (UpdateFailure is not null)
        {
            return UpdateFailure;
        }

        foreach (var measure in model.Tables["Sales"].Measures)
        {
            measure.SetErrorMessage(UpdateErrors.GetValueOrDefault(measure.Name, ""));
        }

        TomDatabase = ((Database)model.Database).CloneWithErrors();

        return result;
    }

    /// <summary>
    /// Waits as long as a table is in <see cref="SlowTables"/>. As with the real client library, a canceled read fails
    /// in the middle of the rows.
    /// </summary>
    public void WaitWhileReading(string tableName, CancellationToken cancellationToken)
    {
        _tableReadStarted.TrySetResult();
        while (SlowTables.Contains(tableName))
        {
            if (cancellationToken.WaitHandle.WaitOne(TimeSpan.FromMilliseconds(10)))
            {
                _tableReadCanceled.TrySetResult();
                cancellationToken.ThrowIfCancellationRequested();
            }
        }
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

    private static async Task WaitWhileAsync(Func<bool> condition, CancellationToken cancellationToken)
    {
        while (condition())
        {
            await Task.Delay(TimeSpan.FromMilliseconds(10), cancellationToken);
        }
    }
}
