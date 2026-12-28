using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace Bravo.Core.Features.ExportData;

/// <summary>
/// Represents a table to export and the name of its sheet.
/// </summary>
internal sealed partial record TableSheet(string TableName, string SheetName)
{
    // Excel refuses to open a workbook whose sheet names break these rules:
    // https://support.microsoft.com/en-us/office/rename-a-worksheet-3f1f7148-ee83-404d-8ef0-9ff99fbad1f9
    private const int MaxSheetNameLength = 31;

    /// <summary>
    /// Gives each table a sheet of its own. A sheet has the name of its table, unless Excel doesn't allow it or another
    /// sheet of the workbook already has it.
    /// </summary>
    public static Result<TableSheet[]> Create(
        IReadOnlyCollection<string> tableNames,
        IReadOnlyCollection<string> allTableNames,
        bool includeSummary)
    {
        var check = TableExport.CheckTables(tableNames, allTableNames);
        if (!check.IsSuccess)
        {
            return check.Error;
        }

        var uniqueNames = new UniqueNames(new ExcelNameComparer(), MaxSheetNameLength);
        if (includeSummary)
        {
            uniqueNames.Add(ExcelSummaryWriter.SheetName);
        }

        var sheetNames = uniqueNames.AddTables(tableNames, GetValidName);

        return tableNames.Select(name => new TableSheet(name, sheetNames[name])).ToArray();
    }

    private static string GetValidName(string tableName)
    {
        // A name can't start or end with an apostrophe, and cutting it can leave another one at the end.
        var name = InvalidCharacterRegex.Replace(tableName, "_").Trim('\'').Truncate(MaxSheetNameLength).TrimEnd('\'');
        if (name.Length == 0)
        {
            return "Sheet";
        }

        // Excel reserves this name, although it opens a workbook that has such a sheet.
        var isReserved = name.Equals("History", StringComparison.OrdinalIgnoreCase);

        return isReserved ? $"{name}_" : name;
    }

    // Excel would turn the control characters, such as a tab, into spaces.
    [GeneratedRegex("""[\x00-\x1F\[\]:*?/\\]""")]
    private static partial Regex InvalidCharacterRegex { get; }
}
