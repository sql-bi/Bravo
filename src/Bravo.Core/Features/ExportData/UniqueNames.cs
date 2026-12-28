using System;
using System.Collections.Generic;
using System.Linq;

namespace Bravo.Core.Features.ExportData;

/// <summary>
/// Makes the names of files or sheets unique, by adding a number to a name that is already taken.
/// </summary>
internal sealed class UniqueNames(IEqualityComparer<string> comparer, int maxLength = int.MaxValue)
{
    private readonly int _maxLength = maxLength;
    private readonly HashSet<string> _usedNames = new(comparer);

    /// <summary>
    /// Returns the name, or the first one that is free among "name (2)", "name (3)" and so on. If the result would be
    /// too long, the number takes the place of the last characters.
    /// </summary>
    public string Add(string name)
    {
        var uniqueName = name.Truncate(_maxLength);
        for (var number = 2; !_usedNames.Add(uniqueName); number++)
        {
            var suffix = $" ({number})";
            uniqueName = name.Truncate(_maxLength - suffix.Length) + suffix;
        }

        return uniqueName;
    }

    /// <summary>
    /// Returns a unique name for each table. A table whose name doesn't have to change comes first, so it never gets a
    /// number because of the others.
    /// </summary>
    public Dictionary<string, string> AddTables(IEnumerable<string> tableNames, Func<string, string> getValidName)
    {
        return tableNames
            .OrderBy(name => getValidName(name) != name)
            .ThenBy(name => name, StringComparer.Ordinal)
            .ToDictionary(name => name, name => Add(getValidName(name)));
    }
}
