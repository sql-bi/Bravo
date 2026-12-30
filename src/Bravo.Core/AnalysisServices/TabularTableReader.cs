using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using Dax.Model.Extractor.Data;
using Microsoft.AnalysisServices.Tabular;

namespace Bravo.Core.AnalysisServices;

/// <summary>
/// Reads the data of a model whose definition the user can read, so it knows how each table stores its data and when it
/// was refreshed.
/// </summary>
internal sealed class TabularTableReader(Database database, int batchSize) : TableReader(batchSize)
{
    private readonly Database _database = database;
    private readonly Dictionary<string, DateTime> _refreshTimes =
        database.Model.Tables.ToDictionary(table => table.Name, GetRefreshTime);

    public override IReadOnlyList<string> TableNames { get; } =
        [.. database.Model.Tables.Select(table => table.Name)];

    public override Result CheckForChanges(IEnumerable<string> tableNames)
    {
        _database.Model.Sync();

        return tableNames.FirstOrDefault(IsRefreshed) is { } tableName
            ? AnalysisServicesErrors.DataChanged(tableName)
            : Result.Success;
    }

    protected override IDataReader ExecuteReader(string query)
    {
        // Don't dispose the command, because that closes the reader. The connection belongs to this class's caller.
        var command = new TomConnection(_database.Server, _database.Name).CreateCommand();
        command.CommandText = query;

        return command.ExecuteReader();
    }

    protected override bool HasTable(string tableName)
    {
        return _database.Model.Tables.ContainsName(tableName);
    }

    protected override bool SupportsBatches(string tableName)
    {
        // The engines before SQL Server 2016 don't have the TOPNSKIP function.
        var engineVersion = Version.Parse(_database.Server.Version);
        if (engineVersion.Major < 13)
        {
            return false;
        }

        var modes = GetModes(_database.Model.Tables[tableName]);
        if (modes.Contains(ModeType.DirectQuery) || modes.Contains(ModeType.Dual))
        {
            return false;
        }

        // The engine reads a Direct Lake table through DirectQuery if the table exceeds the limits of the capacity.
        return !modes.Contains(ModeType.DirectLake) || CanSkipRows(tableName);
    }

    private static HashSet<ModeType> GetModes(Table table)
    {
        var modes = table.Partitions
            .Select(partition => partition.Mode == ModeType.Default ? table.Model.DefaultMode : partition.Mode);

        return [.. modes];
    }

    private static DateTime GetRefreshTime(Table table)
    {
        var partitionTimes = table.Partitions.Select(partition => partition.RefreshedTime);
        // Refreshing a table also recalculates the columns of other tables that depend on it, and changes only the time
        // of those columns.
        var columnTimes = table.Columns.Select(column => column.RefreshedTime);

        return partitionTimes.Concat(columnTimes).Max();
    }

    private bool IsRefreshed(string tableName)
    {
        // There's no way to tell for a table that has been renamed or deleted in the meantime.
        return _database.Model.Tables.Find(tableName) is { } table && GetRefreshTime(table) != _refreshTimes[tableName];
    }
}
