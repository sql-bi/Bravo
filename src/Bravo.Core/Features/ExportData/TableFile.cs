using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace Bravo.Core.Features.ExportData;

/// <summary>
/// Represents a table to export and the name of its file.
/// </summary>
internal sealed partial record TableFile(string TableName, string FileName)
{
    private const int MaxFileNameLength = 255;

    /// <summary>
    /// Gives each table a file of its own. The names depend on all the tables of the report, so that a table always
    /// has the same one, whatever the user exports with it.
    /// </summary>
    public static Result<TableFile[]> Create(
        IReadOnlyCollection<string> tableNames,
        IReadOnlyCollection<string> allTableNames)
    {
        var missingNames = tableNames.Except(allTableNames).ToList();
        if (missingNames.Count > 0)
        {
            return ExportDataErrors.TablesNotFound(missingNames);
        }

        var fileNames = GetFileNames(allTableNames);
        var files = tableNames.Select(name => new TableFile(name, fileNames[name])).ToArray();
        var longNames = files
            .Where(file => file.FileName.Length > MaxFileNameLength)
            .Select(file => file.TableName)
            .ToList();

        return longNames.Count > 0 ? ExportDataErrors.FileNameTooLong(longNames) : files;
    }

    private static Dictionary<string, string> GetFileNames(IReadOnlyCollection<string> tableNames)
    {
        var fileNames = new Dictionary<string, string>();
        var usedNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        // A table whose name doesn't have to change comes first, so it never gets a number.
        var sortedNames = tableNames
            .OrderBy(name => GetValidName(name) != name)
            .ThenBy(name => name, StringComparer.Ordinal);
        foreach (var tableName in sortedNames)
        {
            var uniqueName = GetUniqueName(GetValidName(tableName), usedNames);
            usedNames.Add(uniqueName);
            fileNames[tableName] = $"{uniqueName}.csv";
        }

        return fileNames;
    }

    private static string GetUniqueName(string name, HashSet<string> usedNames)
    {
        var uniqueName = name;
        for (var number = 2; usedNames.Contains(uniqueName); number++)
        {
            uniqueName = $"{name} ({number})";
        }

        return uniqueName;
    }

    private static string GetValidName(string tableName)
    {
        var name = InvalidCharacterRegex.Replace(tableName, "_");

        return ReservedNameRegex.Replace(name, "$0_");
    }

    // Path.GetInvalidFileNameChars returns other characters on Linux, where the tests run too.
    [GeneratedRegex("""[\x00-\x1F<>:"/\\|?*]""")]
    private static partial Regex InvalidCharacterRegex { get; }

    // Windows can mistake these names for devices, even with an extension, and then the data is lost:
    // https://learn.microsoft.com/windows/win32/fileio/naming-a-file
    [GeneratedRegex(
        @"^(CON|PRN|AUX|NUL|(COM|LPT)[1-9¹²³]) *(?=\.|$)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex ReservedNameRegex { get; }
}
