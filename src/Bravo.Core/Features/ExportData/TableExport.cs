using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Bravo.Core.AnalysisServices;
using Bravo.Core.Files;
using Bravo.Core.PowerBI;

namespace Bravo.Core.Features.ExportData;

/// <summary>
/// Exports tables of a model. This is the base class for the exports to each format. Run an export only once.
/// </summary>
internal abstract class TableExport(IModelProvider modelProvider, string modelId, IReadOnlyList<string> tableNames)
{
    private readonly List<ExportedTable> _exportedTables = [];
    private readonly string _modelId = modelId;
    private readonly IModelProvider _modelProvider = modelProvider;
    private readonly IReadOnlyList<string> _tableNames = tableNames;
    private volatile ExportedTable? _currentTable;

    /// <summary>
    /// Gets the table that is being exported, or <see langword="null"/> before the first one. Other threads can read it
    /// while the export is running.
    /// </summary>
    public ExportedTable? CurrentTable
    {
        get => _currentTable;
        protected set => _currentTable = value;
    }

    protected int ExportedCount => _exportedTables.Count;

    /// <summary>
    /// Returns an error that names the tables that are no longer in the model, if any.
    /// </summary>
    public static Result CheckTables(IEnumerable<string> tableNames, IEnumerable<string> allTableNames)
    {
        var missingNames = tableNames.Except(allTableNames).ToList();

        return missingNames.Count > 0 ? ExportDataErrors.TablesNotFound(missingNames) : Result.Success;
    }

    /// <summary>
    /// Shows the user what was exported.
    /// </summary>
    public abstract Result Open(IFileLauncher launcher);

    /// <summary>
    /// Exports the tables one after the other, and stops at the first error.
    /// </summary>
    public async Task<Result<ExportedTable[]>> RunAsync(CancellationToken cancellationToken)
    {
        var result = await _modelProvider.ReadTablesAsync(
            _modelId,
            reader => Run(reader, cancellationToken),
            cancellationToken);

        if (result.IsSuccess)
        {
            return result;
        }

        // The engine reports a canceled query as an error.
        cancellationToken.ThrowIfCancellationRequested();

        return AddProgress(result.Error);
    }

    /// <summary>
    /// Describes in one sentence what was exported before an error. The user sees it below the error message.
    /// </summary>
    protected abstract string DescribeProgress();

    /// <summary>
    /// Exports the tables one by one and stops at the first error. Also returns an error if the data has changed in the
    /// meantime.
    /// </summary>
    protected Result<ExportedTable[]> ExportEach<T>(
        IEnumerable<T> targets,
        TableReader reader,
        Func<T, Result<ExportedTable>> exportTable,
        CancellationToken cancellationToken)
    {
        foreach (var target in targets)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var table = exportTable(target);
            if (!table.IsSuccess)
            {
                return table.Error;
            }

            _exportedTables.Add(table.Value);
        }

        // Each table is correct on its own, but tables read before and after a refresh don't match each other.
        var check = reader.CheckForChanges(_tableNames);

        return check.IsSuccess ? _exportedTables.ToArray() : check.Error;
    }

    protected abstract Result<ExportedTable[]> ExportTables(
        TableReader reader,
        CancellationToken cancellationToken);

    /// <summary>
    /// Reads a table in batches, and updates <see cref="CurrentTable"/> after each one.
    /// </summary>
    protected Result<ExportedTable> ReadTable(
        TableReader reader,
        string tableName,
        long? maxRowCount,
        Func<IDataReader, int> writeRows)
    {
        var table = new ExportedTable(tableName, RowCount: 0);
        CurrentTable = table;
        var result = reader.ReadTable(tableName, maxRowCount, batch =>
        {
            var rowCount = writeRows(batch);
            table = table with
            {
                RowCount = table.RowCount + rowCount,
            };
            CurrentTable = table;

            return rowCount;
        });

        return result.IsSuccess ? table : result.Error;
    }

    private Error AddProgress(Error error)
    {
        // The export hasn't reached the first table yet.
        if (CurrentTable is null)
        {
            return error;
        }

        var progress = DescribeProgress();

        return error with
        {
            Detail = string.IsNullOrEmpty(error.Detail) ? progress : $"{error.Detail}\n{progress}",
        };
    }

    private Result<ExportedTable[]> Run(TableReader reader, CancellationToken cancellationToken)
    {
        // The model can change while the user answers the dialogs.
        var check = CheckTables(_tableNames, reader.TableNames);

        return check.IsSuccess ? ExportTables(reader, cancellationToken) : check.Error;
    }
}
