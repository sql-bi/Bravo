using System;
using System.Collections.Generic;
using System.Linq;

namespace Bravo.Core.Features.ExportData;

internal static class ExportDataErrors
{
    public static Error FileNameTooLong(IEnumerable<string> tableNames)
    {
        return new("export-data/file-name-too-long", "The names of these tables are too long for a file name.")
        {
            Detail = JoinNames(tableNames),
        };
    }

    public static Error TablesNotFound(IEnumerable<string> tableNames)
    {
        return new("export-data/tables-not-found", "These tables are no longer in the report.")
        {
            Detail = JoinNames(tableNames),
        };
    }

    public static Error WriteFailed(TableFile file, Exception exception)
    {
        return new("export-data/write-failed", "Bravo can't write one of the files.", exception)
        {
            // Some messages of .NET, such as "Access to the path is denied.", don't say which file they're about.
            Detail = $"Table: {file.TableName}\nFile: {file.FileName}\n{exception.Message}",
        };
    }

    private static string JoinNames(IEnumerable<string> tableNames)
    {
        return string.Join(", ", tableNames.Select(name => $"'{name}'"));
    }
}
