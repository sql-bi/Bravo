using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Bravo.Core;
using Bravo.Core.AnalysisServices;
using Microsoft.AnalysisServices;
using Microsoft.AnalysisServices.Tabular;
using Action = System.Action;
using Database = Microsoft.AnalysisServices.Tabular.Database;
using MeasureCollection = Microsoft.AnalysisServices.Tabular.MeasureCollection;

namespace Bravo.Tests.Shared;

/// <summary>
/// Stands in for the engines of a source. Every engine has the same model and the same data.
/// </summary>
internal abstract class FakeEngineClient
{
    private readonly ConcurrentQueue<string> _queries = new();
    private readonly TaskCompletionSource _tableReadCanceled =
        new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TaskCompletionSource _tableReadStarted = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TaskCompletionSource _updateCanceled = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TaskCompletionSource _updateStarted = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>
    /// The definition of the model. The updates change it, and a test can change it too, as if the user or someone
    /// else did.
    /// </summary>
    public Database TomDatabase { get; private set; } = SampleVpaxFile.CreateDatabase();

    /// <summary>
    /// The measures of <see cref="TomDatabase"/>.
    /// </summary>
    public MeasureCollection Measures => TomDatabase.Model.Tables["Sales"].Measures;

    /// <summary>
    /// The data of the model. As in the engine, the name of each column includes the table.
    /// </summary>
    public IReadOnlyList<DataTable> Tables { get; set; } = [SampleTable.Create("Sales", rowCount: 2)];

    /// <summary>
    /// The tables that the engine can't read in batches.
    /// </summary>
    public IReadOnlyList<string> DirectQueryTables { get; set; } = [];

    /// <summary>
    /// The queries on the data so far.
    /// </summary>
    public IReadOnlyList<string> Queries => [.. _queries];

    /// <summary>
    /// The errors that the engine returns after the rows of a table, by the name of the table.
    /// </summary>
    public IReadOnlyDictionary<string, Exception> QueryFailures { get; set; } = new Dictionary<string, Exception>();

    /// <summary>
    /// The table that is refreshed while its rows are being read, if any.
    /// </summary>
    public string? RefreshedTable { get; set; }

    /// <summary>
    /// What happens when the caller has read all the tables and looks for refreshed ones.
    /// </summary>
    public Action? OnRefreshCheck { get; set; }

    /// <summary>
    /// Why the engine can't count the rows of a table, if it can't.
    /// </summary>
    public Exception? RowCountFailure { get; set; }

    /// <summary>
    /// The tables whose engine stops after each batch of rows until a test removes them from this list.
    /// </summary>
    public IReadOnlyList<string> SlowTables { get; set; } = [];

    /// <summary>
    /// Makes the updates wait, as during a data refresh, until a test sets it to <see langword="false"/>.
    /// </summary>
    public bool IsRefreshing { get; set; }

    /// <summary>
    /// Makes the engine complete an update even if the caller cancels it.
    /// </summary>
    public bool IgnoresUpdateCancellation { get; set; }

    /// <summary>
    /// The error that each measure gets from an update, by the name of the measure.
    /// </summary>
    public IReadOnlyDictionary<string, string> UpdateErrors { get; set; } = new Dictionary<string, string>();

    /// <summary>
    /// Why the engine refuses an update, if it does.
    /// </summary>
    public Error? UpdateFailure { get; set; }

    public Task TableReadCanceled => _tableReadCanceled.Task;

    public Task TableReadStarted => _tableReadStarted.Task;

    public Task UpdateCanceled => _updateCanceled.Task;

    public Task UpdateStarted => _updateStarted.Task;

    public void AddQuery(string query)
    {
        _queries.Enqueue(query);
    }

    /// <summary>
    /// Waits as long as a table is in <see cref="SlowTables"/>, and then throws the error in
    /// <see cref="QueryFailures"/>, if any. A canceled read ends with an error of the engine, as with the real one.
    /// </summary>
    public void CompleteQuery(string tableName, CancellationToken cancellationToken)
    {
        _tableReadStarted.TrySetResult();
        while (SlowTables.Contains(tableName))
        {
            if (cancellationToken.WaitHandle.WaitOne(TimeSpan.FromMilliseconds(10)))
            {
                _tableReadCanceled.TrySetResult();

                throw new AmoException("The operation was cancelled by the user.");
            }
        }

        if (QueryFailures.TryGetValue(tableName, out var exception))
        {
            throw exception;
        }
    }

    protected Task<Result<T>> ReadTablesAsync<T>(
        Func<TableReader, Result<T>> read,
        CancellationToken cancellationToken)
        where T : notnull
    {
        return Task.Run(() => read(new FakeTableReader(this, cancellationToken)), cancellationToken);
    }

    protected async Task<Result<T>> UpdateModelAsync<T>(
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

    protected static async Task WaitWhileAsync(Func<bool> condition, CancellationToken cancellationToken)
    {
        while (condition())
        {
            await Task.Delay(TimeSpan.FromMilliseconds(10), cancellationToken);
        }
    }
}
