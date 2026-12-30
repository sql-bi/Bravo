using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using Microsoft.AnalysisServices;
using Microsoft.AnalysisServices.AdomdClient;

namespace Bravo.Core.AnalysisServices;

/// <summary>
/// Reads the data of a model's tables over an open connection. This is the base class for the readers that use each
/// client library.
/// </summary>
internal abstract class TableReader(int batchSize)
{
    /// <summary>
    /// Gets the names of the tables. A connection that can only query the model may not list them all.
    /// </summary>
    public abstract IReadOnlyList<string> TableNames { get; }

    /// <summary>
    /// Gets the number of rows to read with each query, if the engine can skip rows.
    /// </summary>
    /// <remarks>
    /// The engine keeps the whole result of a query in memory. It also makes every change to the model wait for the
    /// queries that are running, and cancels them after 30 seconds. Batches avoid both problems.
    /// </remarks>
    protected int BatchSize { get; } = batchSize;

    /// <summary>
    /// Returns an error if the data of the given tables may have changed since this reader was created. A new
    /// calculated column counts as a change.
    /// </summary>
    public abstract Result CheckForChanges(IEnumerable<string> tableNames);

    /// <summary>
    /// Returns the number of rows that a table has now.
    /// </summary>
    public Result<long> CountRows(string tableName)
    {
        try
        {
            // COUNTROWS returns a blank for an empty table.
            using var reader = ExecuteReader($"EVALUATE {{COUNTROWS({GetDaxName(tableName)}) + 0}}");
            reader.Read();

            return reader.GetInt64(0);
        }
        catch (Exception exception) when (IsEngineError(exception))
        {
            return AnalysisServicesErrors.QueryFailed(tableName, exception);
        }
    }

    /// <summary>
    /// Reads the rows of a table, one batch at a time. Returns an error if the table is gone, or if its data or its
    /// columns change between two batches. The rows read until then can be wrong.
    /// </summary>
    /// <param name="tableName">The name of a table in <see cref="TableNames"/>.</param>
    /// <param name="maxRowCount">
    /// The number of rows to stop at, or <see langword="null"/> to read them all. The engine refuses to return more
    /// than a million rows of a DirectQuery table, so set this to read the first million of a larger one.
    /// </param>
    /// <param name="readBatch">
    /// Reads the rows of a batch and returns their number. A table without rows has one empty batch. The name of each
    /// column includes the table, as in <c>Sales[Amount]</c>.
    /// </param>
    public Result ReadTable(string tableName, long? maxRowCount, Func<IDataReader, int> readBatch)
    {
        // Someone can rename or delete a table while Bravo is reading another one.
        if (!HasTable(tableName))
        {
            return AnalysisServicesErrors.DataChanged(tableName);
        }

        try
        {
            return SupportsBatches(tableName)
                ? ReadInBatches(tableName, maxRowCount ?? long.MaxValue, readBatch)
                : ReadAtOnce(tableName, maxRowCount, readBatch);
        }
        // The engine refused the query or canceled it.
        catch (Exception exception) when (IsEngineError(exception))
        {
            return AnalysisServicesErrors.QueryFailed(tableName, exception);
        }
    }

    /// <summary>
    /// Asks the engine whether it can skip rows of a table. Use this if nothing else says how the table stores its
    /// data.
    /// </summary>
    protected bool CanSkipRows(string tableName)
    {
        try
        {
            using var reader = ExecuteReader($"EVALUATE TOPNSKIP(1, 1, {GetDaxName(tableName)})");

            return true;
        }
        catch (Exception exception) when (IsEngineError(exception))
        {
            return false;
        }
    }

    /// <summary>
    /// Runs a DAX query. Disposing the reader must leave the connection open.
    /// </summary>
    protected abstract IDataReader ExecuteReader(string query);

    protected abstract bool HasTable(string tableName);

    /// <summary>
    /// Determines whether the engine can skip rows of a table. DirectQuery doesn't support it:
    /// https://github.com/sql-bi/Bravo/issues/907
    /// </summary>
    protected abstract bool SupportsBatches(string tableName);

    private static string GetDaxName(string tableName)
    {
        return $"'{tableName.Replace("'", "''")}'";
    }

    private static string[] GetColumnNames(IDataReader reader)
    {
        return [.. Enumerable.Range(0, reader.FieldCount).Select(reader.GetName)];
    }

    /// <summary>
    /// Determines whether an exception reports an error that the engine returned. If the connection was lost, the
    /// caller gets the exception, because the error isn't about a table.
    /// </summary>
    private static bool IsEngineError(Exception exception)
    {
        return exception is AmoException or AdomdErrorResponseException;
    }

    private Result ReadAtOnce(string tableName, long? maxRowCount, Func<IDataReader, int> readBatch)
    {
        var table = GetDaxName(tableName);
        var query = maxRowCount is null ? $"EVALUATE {table}" : $"EVALUATE TOPN({maxRowCount}, {table})";
        using var reader = ExecuteReader(query);
        readBatch(reader);

        return Result.Success;
    }

    private Result ReadInBatches(string tableName, long maxRowCount, Func<IDataReader, int> readBatch)
    {
        string[]? columnNames = null;
        var rowCount = 0L;
        long batchSize;
        int batchRowCount;
        do
        {
            batchSize = Math.Min(BatchSize, maxRowCount - rowCount);
            using var reader = ExecuteReader($"EVALUATE TOPNSKIP({batchSize}, {rowCount}, {GetDaxName(tableName)})");
            // A column can be deleted at any time, and the refresh times of the others stay the same.
            var batchColumnNames = GetColumnNames(reader);
            columnNames ??= batchColumnNames;
            if (!batchColumnNames.SequenceEqual(columnNames))
            {
                return AnalysisServicesErrors.DataChanged(tableName);
            }

            batchRowCount = readBatch(reader);
            rowCount += batchRowCount;
        }
        while (batchRowCount >= batchSize && rowCount < maxRowCount);

        // A change matters only if it falls between two batches, and only a full batch has another one after it.
        var hasMultipleBatches = rowCount >= BatchSize;

        return hasMultipleBatches ? CheckForChanges([tableName]) : Result.Success;
    }
}
