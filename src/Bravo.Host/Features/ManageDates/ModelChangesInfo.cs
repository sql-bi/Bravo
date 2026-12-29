using System.Collections.Generic;
using System.Linq;
using Dax.Template.Model;

namespace Bravo.Host.Features.ManageDates;

/// <summary>
/// Represents what changes in a model. A table is in both lists if only some of its columns or measures are removed.
/// </summary>
internal sealed record ModelChangesInfo(
    IReadOnlyList<TableChangesInfo> ModifiedTables,
    IReadOnlyList<TableChangesInfo> RemovedTables)
{
    public ModelChangesInfo(ModelChanges changes)
        : this(
            [.. changes.ModifiedObjects.Select(table => new TableChangesInfo(table))],
            [.. changes.RemovedObjects.Select(table => new TableChangesInfo(table))])
    {
    }
}
