using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using Bravo.Core.Features.ExportData;

namespace Bravo.Host.Features.ExportData;

/// <summary>
/// Holds the exports that the user asked for. The page gets an ID instead of a path, so it can't make Bravo write to,
/// or open, a file or a folder that the user didn't pick.
/// </summary>
internal sealed class Exports
{
    private readonly ConcurrentDictionary<Guid, TableExport> _pendingExports = new();
    private readonly ConcurrentDictionary<Guid, TableExport> _startedExports = new();

    public Guid Add(TableExport export)
    {
        var id = Guid.NewGuid();
        _pendingExports[id] = export;

        return id;
    }

    /// <summary>
    /// Returns an export that is running or has ended, or <see langword="null"/> for any other ID.
    /// </summary>
    public TableExport? Find(Guid id)
    {
        return _startedExports.GetValueOrDefault(id);
    }

    /// <summary>
    /// Marks an export as started and returns it, or returns <see langword="null"/> if the ID is unknown or the export
    /// has already started. An export runs only once, because the user agreed to replace the files only once.
    /// </summary>
    public TableExport? Start(Guid id)
    {
        if (!_pendingExports.TryRemove(id, out var export))
        {
            return null;
        }

        _startedExports[id] = export;

        return export;
    }
}
