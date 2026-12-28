using System;
using System.Collections.Generic;
using System.Data;

namespace Bravo.Core.PowerBI.Desktop;

/// <summary>
/// Reads the data of an open report. This is an interface because only Power BI Desktop has an engine to read from.
/// </summary>
internal interface IDesktopTableReader
{
    /// <summary>
    /// Gets the names of all the tables of the model, including the ones that Power BI Desktop doesn't show.
    /// </summary>
    IReadOnlyList<string> TableNames { get; }

    /// <summary>
    /// Returns the number of rows that a table has now.
    /// </summary>
    Result<long> CountRows(string tableName);

    /// <summary>
    /// Returns the first of the given tables whose data has been refreshed since the connection was opened, or
    /// <see langword="null"/> if none has. A new calculated column counts as a refresh.
    /// </summary>
    string? FindRefreshedTable(IEnumerable<string> tableNames);

    /// <summary>
    /// Reads the rows of a table, one batch at a time. Returns an error if the table is gone, or if its data is
    /// refreshed or a column is added or removed between two batches. The rows read until then can be wrong.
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
    Result ReadTable(string tableName, long? maxRowCount, Func<IDataReader, int> readBatch);
}
