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

    /// <summary>
    /// Creates the error for a file that is read-only or open in another program. The page never gets it, because only
    /// the save dialog shows it.
    /// </summary>
    public static Error FileNotReplaceable(Exception exception)
    {
        return new("export-data/file-not-replaceable", "Bravo cannot replace this file", exception)
        {
            Detail = $"{exception.Message}\n\nIf the file is open in another program, close it and try again. "
                + "Otherwise, choose a different name.",
        };
    }

    public static Error TablesNotFound(IEnumerable<string> tableNames)
    {
        return new("export-data/tables-not-found", "These tables are no longer in the report.")
        {
            Detail = JoinNames(tableNames),
        };
    }

    /// <summary>
    /// Creates the error for a file that can't be written.
    /// </summary>
    /// <param name="tableName">The table that was being written, if any.</param>
    /// <param name="fileName">The name that the user expects, even if the file still has a temporary one.</param>
    public static Error WriteFailed(string? tableName, string fileName, Exception exception)
    {
        var table = tableName is null ? "" : $"Table: {tableName}\n";

        return new("export-data/write-failed", "Bravo can't write the file.", exception)
        {
            // Some messages of .NET, such as "Access to the path is denied.", don't say which file they're about.
            Detail = $"{table}File: {fileName}\n{exception.Message}",
        };
    }

    private static string JoinNames(IEnumerable<string> tableNames)
    {
        return string.Join(", ", tableNames.Select(name => $"'{name}'"));
    }
}
