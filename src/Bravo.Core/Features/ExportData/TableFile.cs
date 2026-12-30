using System;
using System.Collections.Generic;
using System.Linq;

namespace Bravo.Core.Features.ExportData;

/// <summary>
/// Represents a table to export and the name of its file.
/// </summary>
internal sealed record TableFile(string TableName, string FileName)
{
    private const int MaxFileNameLength = 255;

    /// <summary>
    /// Gives each table a file of its own. The names depend on all the tables of the model, so that a table always
    /// has the same one, whatever the user exports with it.
    /// </summary>
    public static Result<TableFile[]> Create(
        IReadOnlyCollection<string> tableNames,
        IReadOnlyCollection<string> allTableNames)
    {
        var check = TableExport.CheckTables(tableNames, allTableNames);
        if (!check.IsSuccess)
        {
            return check.Error;
        }

        var uniqueNames = new UniqueNames(StringComparer.OrdinalIgnoreCase);
        var fileNames = uniqueNames.AddTables(allTableNames, Files.FileName.Create);
        var files = tableNames.Select(name => new TableFile(name, $"{fileNames[name]}.csv")).ToArray();
        var longNames = files
            .Where(file => file.FileName.Length > MaxFileNameLength)
            .Select(file => file.TableName)
            .ToList();

        return longNames.Count > 0 ? ExportDataErrors.FileNameTooLong(longNames) : files;
    }
}
