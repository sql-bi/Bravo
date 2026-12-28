using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using Bravo.Core;
using Bravo.Core.PowerBI.Desktop;
using Dax.Model.Extractor.Data;
using Microsoft.AnalysisServices;
using Microsoft.AnalysisServices.Tabular;
using Database = Microsoft.AnalysisServices.Tabular.Database;
using Table = Microsoft.AnalysisServices.Tabular.Table;

namespace Bravo.Platform.Windows.PowerBI.Desktop;

internal sealed class DesktopTableReader(Database database) : IDesktopTableReader
{
    // The engine keeps the whole result of a query in memory. It also makes every change to the report wait for the
    // queries that are running, and cancels them after 30 seconds. Small batches avoid both problems.
    private const int BatchSize = 10_000;

    private readonly Database _database = database;
    private readonly Dictionary<string, DateTime> _refreshTimes =
        database.Model.Tables.ToDictionary(table => table.Name, GetRefreshTime);

    public IReadOnlyList<string> TableNames { get; } = [.. database.Model.Tables.Select(table => table.Name)];

    public Result<long> CountRows(string tableName)
    {
        try
        {
            // COUNTROWS returns a blank for an empty table.
            using var reader = RunQuery($"EVALUATE {{COUNTROWS({GetDaxName(tableName)}) + 0}}");
            reader.Read();

            return reader.GetInt64(0);
        }
        catch (AmoException exception)
        {
            return DesktopReportErrors.QueryFailed(tableName, exception);
        }
    }

    public string? FindRefreshedTable(IEnumerable<string> tableNames)
    {
        _database.Model.Sync();

        return tableNames.FirstOrDefault(IsRefreshed);
    }

    public Result ReadTable(string tableName, long? maxRowCount, Func<IDataReader, int> readBatch)
    {
        // The user can rename or delete a table while Bravo is reading another one.
        if (_database.Model.Tables.Find(tableName) is not { } table)
        {
            return DesktopReportErrors.DataChanged(tableName);
        }

        try
        {
            return SupportsBatches(table)
                ? ReadInBatches(tableName, maxRowCount ?? long.MaxValue, readBatch)
                : ReadAtOnce(tableName, maxRowCount, readBatch);
        }
        // The engine refused the query, or canceled it.
        catch (AmoException exception)
        {
            return DesktopReportErrors.QueryFailed(tableName, exception);
        }
    }

    /// <summary>
    /// Determines whether the engine can skip rows of a table. The engines before SQL Server 2016 don't have the
    /// TOPNSKIP function, and DirectQuery doesn't support it: https://github.com/sql-bi/Bravo/issues/907
    /// </summary>
    private static bool SupportsBatches(Table table)
    {
        var engineVersion = Version.Parse(table.Model.Server.Version);

        return engineVersion.Major >= 13 && !IsDirectQuery(table);
    }

    private static string[] GetColumnNames(IDataReader reader)
    {
        return [.. Enumerable.Range(0, reader.FieldCount).Select(reader.GetName)];
    }

    private static string GetDaxName(string tableName)
    {
        return $"'{tableName.Replace("'", "''")}'";
    }

    private static DateTime GetRefreshTime(Table table)
    {
        var partitionTimes = table.Partitions.Select(partition => partition.RefreshedTime);
        // Refreshing a table also recalculates the columns of other tables that depend on it, and changes only the time
        // of those columns.
        var columnTimes = table.Columns.Select(column => column.RefreshedTime);

        return partitionTimes.Concat(columnTimes).Max();
    }

    private static bool IsDirectQuery(Table table)
    {
        var modes = table.Partitions
            .Select(partition => partition.Mode == ModeType.Default ? table.Model.DefaultMode : partition.Mode);

        return modes.Any(mode => mode is ModeType.DirectQuery or ModeType.Dual);
    }

    private bool IsRefreshed(string tableName)
    {
        // There's no way to tell for a table that the user has renamed or deleted in the meantime.
        return _database.Model.Tables.Find(tableName) is { } table && GetRefreshTime(table) != _refreshTimes[tableName];
    }

    private Result ReadAtOnce(string tableName, long? maxRowCount, Func<IDataReader, int> readBatch)
    {
        var table = GetDaxName(tableName);
        var query = maxRowCount is null ? $"EVALUATE {table}" : $"EVALUATE TOPN({maxRowCount}, {table})";
        using var reader = RunQuery(query);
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
            using var reader = RunQuery($"EVALUATE TOPNSKIP({batchSize}, {rowCount}, {GetDaxName(tableName)})");
            // The user can delete a column at any time, and the times of the other columns stay the same.
            var batchColumnNames = GetColumnNames(reader);
            columnNames ??= batchColumnNames;
            if (!batchColumnNames.SequenceEqual(columnNames))
            {
                return DesktopReportErrors.DataChanged(tableName);
            }

            batchRowCount = readBatch(reader);
            rowCount += batchRowCount;
        }
        while (batchRowCount >= batchSize && rowCount < maxRowCount);

        // A refresh matters only if it falls between two batches, and only a full batch has another one after it.
        var hasMultipleBatches = rowCount >= BatchSize;

        return hasMultipleBatches && FindRefreshedTable([tableName]) is not null
            ? DesktopReportErrors.DataChanged(tableName)
            : Result.Success;
    }

    private IDataReader RunQuery(string query)
    {
        // Don't dispose the command, because that closes the reader. The connection belongs to this class's caller.
        var command = new TomConnection(_database.Server, _database.Name).CreateCommand();
        command.CommandText = query;

        return command.ExecuteReader();
    }
}
