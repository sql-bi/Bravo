using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using System.Threading;
using Bravo.Core.AnalysisServices;
using Microsoft.AnalysisServices.AdomdClient;

namespace Bravo.Core.PowerBI.Service;

/// <summary>
/// Reads the data of a semantic model over a connection that can only query it. Without the model's definition, it
/// can't tell how a table stores its data or which tables were refreshed.
/// </summary>
internal sealed class ServiceTableReader : TableReader
{
    private const string UpdateTimeQuery =
        "SELECT [LAST_DATA_UPDATE] FROM $SYSTEM.MDSCHEMA_CUBES WHERE [CATALOG_NAME] = @database";

    private readonly AdomdConnection _connection;
    private readonly Dictionary<string, long> _rowCounts;
    private readonly DateTime _updateTime;

    private ServiceTableReader(AdomdConnection connection, int batchSize, DateTime updateTime, ServiceTable[] tables)
        : base(batchSize)
    {
        _connection = connection;
        _rowCounts = tables.ToDictionary(table => table.Name, table => table.RowCount);
        _updateTime = updateTime;
        TableNames = [.. tables.Select(table => table.Name)];
    }

    public override IReadOnlyList<string> TableNames { get; }

    /// <summary>
    /// Reads the list of the tables and creates a reader for them.
    /// </summary>
    public static ServiceTableReader Create(
        AdomdConnection connection,
        int batchSize,
        CancellationToken cancellationToken)
    {
        // Read the time first, so that a refresh that ends in the meantime counts as a change.
        var updateTime = ReadUpdateTime(connection);
        var tables = new ServiceTableListReader(connection).Read(cancellationToken);

        return new ServiceTableReader(connection, batchSize, updateTime, tables);
    }

    /// <summary>
    /// Returns an error after any change to the semantic model, even one that has nothing to do with the tables, such
    /// as a new measure. The engine reports only the time of the last change.
    /// </summary>
    public override Result CheckForChanges(IEnumerable<string> tableNames)
    {
        return ReadUpdateTime(_connection) == _updateTime ? Result.Success : AnalysisServicesErrors.DataChanged();
    }

    protected override IDataReader ExecuteReader(string query)
    {
        using var command = new AdomdCommand(query, _connection);

        return command.ExecuteReader();
    }

    protected override bool HasTable(string tableName)
    {
        return _rowCounts.ContainsKey(tableName);
    }

    protected override bool SupportsBatches(string tableName)
    {
        // The engine doesn't know the number of rows of a DirectQuery table and says that it's zero.
        return _rowCounts[tableName] > BatchSize && CanSkipRows(tableName);
    }

    private static DateTime ReadUpdateTime(AdomdConnection connection)
    {
        using var command = new AdomdCommand(UpdateTimeQuery, connection);
        command.Parameters.Add(new AdomdParameter("database", connection.Database));
        using var reader = command.ExecuteReader();
        // The model has a row, and each of its perspectives has one too.
        var updateTimes = new List<DateTime>();
        while (reader.Read())
        {
            updateTimes.Add(reader.GetDateTime(0));
        }

        return updateTimes.Max();
    }
}
