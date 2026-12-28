using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using System.Threading;
using Bravo.Core;
using Bravo.Core.PowerBI.Desktop;

namespace Bravo.Tests.Shared;

/// <summary>
/// Reads the tables of a <see cref="FakeDesktopEngineClient"/>.
/// </summary>
internal sealed class FakeDesktopTableReader(FakeDesktopEngineClient engineClient, CancellationToken cancellationToken)
    : IDesktopTableReader
{
    private const int BatchSize = 1000;

    private readonly CancellationToken _cancellationToken = cancellationToken;
    private readonly FakeDesktopEngineClient _engineClient = engineClient;

    public IReadOnlyList<string> TableNames => [.. _engineClient.Tables.Select(table => table.TableName)];

    public Result<long> CountRows(string tableName)
    {
        return _engineClient.RowCountFailure is { } error ? error : FindTable(tableName).Rows.Count;
    }

    public string? FindRefreshedTable(IEnumerable<string> tableNames)
    {
        _engineClient.OnRefreshCheck?.Invoke();

        return tableNames.FirstOrDefault(name => name == _engineClient.RefreshedTable);
    }

    public Result ReadTable(string tableName, long? maxRowCount, Func<IDataReader, int> readBatch)
    {
        var table = FindTable(tableName);
        var rowCount = (int)Math.Min(table.Rows.Count, maxRowCount ?? long.MaxValue);
        var batches = table.Rows.Cast<DataRow>().Take(rowCount).Chunk(BatchSize).DefaultIfEmpty([]);
        foreach (var rows in batches)
        {
            using var batch = table.Clone();
            foreach (var row in rows)
            {
                batch.ImportRow(row);
            }

            using var reader = batch.CreateDataReader();
            readBatch(reader);
            _engineClient.WaitWhileReading(tableName, _cancellationToken);
        }

        return _engineClient.QueryFailures.TryGetValue(tableName, out var error) ? error : Result.Success;
    }

    private DataTable FindTable(string tableName)
    {
        return _engineClient.Tables.Single(table => table.TableName == tableName);
    }
}
