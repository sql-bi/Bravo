using System;
using System.Collections.Concurrent;

namespace Bravo.Host.PowerBI.Desktop;

/// <summary>
/// Holds the paths of the files that the user picked. The page gets an ID instead of the path, so it can't make Bravo
/// open a file that the user didn't pick.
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
    /// Removes a file and returns its path, or <see langword="null"/> if the ID is unknown or was already used.
    /// </summary>
    public string? Take(Guid id)
    {
        return _paths.TryRemove(id, out var path) ? path : null;
    }
}
