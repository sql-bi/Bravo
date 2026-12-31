using System;
using System.Collections.Generic;
using System.Threading;
using Microsoft.AnalysisServices.AdomdClient;

namespace Bravo.Core.AnalysisServices;

/// <summary>
/// Reads the list of a model's tables over a connection that can only query the model.
/// </summary>
internal sealed class AdomdTableListReader(AdomdConnection connection)
{
    // In these rowsets, a dimension is a table and a hierarchy is a column. Dimension type 2 contains the measures. The
    // rows of a table appear again for each perspective that includes it, hence DISTINCT.
    private const string ColumnsQuery =
        """
        SELECT DISTINCT [DIMENSION_UNIQUE_NAME] FROM $SYSTEM.MDSCHEMA_HIERARCHIES
        WHERE [CATALOG_NAME] = @database AND [DIMENSION_TYPE] <> 2
        """;

    private const string TablesQuery =
        """
        SELECT DISTINCT [DIMENSION_UNIQUE_NAME], [DIMENSION_CARDINALITY], [DIMENSION_TYPE]
        FROM $SYSTEM.MDSCHEMA_DIMENSIONS
        WHERE [CATALOG_NAME] = @database AND [DIMENSION_TYPE] <> 2
        """;

    private const int DateTableType = 1;

    private static readonly string[] s_autoDateTablePrefixes = ["DateTableTemplate_", "LocalDateTable_"];

    private readonly AdomdConnection _connection = connection;

    /// <summary>
    /// Returns the tables, except those that Power BI Desktop's auto date/time option added.
    /// </summary>
    public QueryableTable[] Read(CancellationToken cancellationToken)
    {
        var tablesWithColumns = ReadTablesWithColumns();
        cancellationToken.ThrowIfCancellationRequested();

        var tables = new List<QueryableTable>();
        using var reader = ExecuteReader(TablesQuery);
        while (reader.Read())
        {
            var uniqueName = reader.GetString(0);
            var name = ParseUniqueName(uniqueName);
            if (!IsAutoDateTable(name))
            {
                tables.Add(new QueryableTable(
                    name,
                    Convert.ToInt64(reader.GetValue(1)),
                    IsDateTable: Convert.ToInt32(reader.GetValue(2)) == DateTableType,
                    HasColumns: tablesWithColumns.Contains(uniqueName)));
            }
        }

        return [.. tables];
    }

    /// <summary>
    /// Determines whether a table was added by Power BI Desktop's auto date/time option. Without the model's
    /// definition, the name is the only clue.
    /// </summary>
    internal static bool IsAutoDateTable(string name)
    {
        return Array.Exists(
            s_autoDateTablePrefixes,
            prefix => name.StartsWith(prefix, StringComparison.Ordinal) && Guid.TryParse(name[prefix.Length..], out _));
    }

    /// <summary>
    /// Returns the name of the table that has a unique name such as <c>[Sales]</c>.
    /// </summary>
    internal static string ParseUniqueName(string uniqueName)
    {
        return uniqueName is ['[', .. var name, ']'] ? name.Replace("]]", "]") : uniqueName;
    }

    /// <summary>
    /// Returns the unique names of the tables that have at least one column visible to the user.
    /// </summary>
    private HashSet<string> ReadTablesWithColumns()
    {
        var uniqueNames = new HashSet<string>();
        using var reader = ExecuteReader(ColumnsQuery);
        while (reader.Read())
        {
            uniqueNames.Add(reader.GetString(0));
        }

        return uniqueNames;
    }

    private AdomdDataReader ExecuteReader(string query)
    {
        using var command = new AdomdCommand(query, _connection);
        command.Parameters.Add(new AdomdParameter("database", _connection.Database));

        return command.ExecuteReader();
    }
}
