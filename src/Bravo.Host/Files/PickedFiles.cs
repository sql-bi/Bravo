using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using Bravo.Core.Files;

namespace Bravo.Host.Files;

/// <summary>
/// Holds the paths of the files that the user picked. The page gets an ID instead of the path, so it can't make Bravo
/// open or replace a file that the user didn't pick.
/// </summary>
internal sealed class PickedFiles
{
    private readonly ConcurrentDictionary<Guid, string> _paths = new();

    public Guid Add(string path)
    {
        var id = Guid.NewGuid();
        _paths[id] = path;

        return id;
    }

    /// <summary>
    /// Removes a file and returns its path, or <see langword="null"/> if the ID is unknown or was already used. Also
    /// returns <see langword="null"/> for a file of any type other than the given ones, so that the page can't save over
    /// a file that the user picked to open.
    /// </summary>
    public string? Take(Guid id, params IReadOnlyList<FileType> fileTypes)
    {
        return _paths.TryRemove(id, out var path) && fileTypes.Any(fileType => fileType.Matches(path)) ? path : null;
    }
}
