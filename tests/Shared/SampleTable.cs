using System;
using System.Data;

namespace Bravo.Tests.Shared;

/// <summary>
/// A table with the data that the engine returns for it: a number and a date in each row.
/// </summary>
internal static class SampleTable
{
    public static DataTable Create(string name, int rowCount)
    {
        var table = new DataTable(name);
        table.Columns.Add($"{name}[Amount]", typeof(decimal));
        table.Columns.Add($"{name}[Order Date]", typeof(DateTime));
        for (var number = 1; number <= rowCount; number++)
        {
            table.Rows.Add(number, new DateTime(2024, 1, 1).AddDays(number));
        }

        return table;
    }
}
