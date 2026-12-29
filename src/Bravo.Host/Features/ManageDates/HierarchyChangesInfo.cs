using System.Collections.Generic;
using Dax.Template.Model;

namespace Bravo.Host.Features.ManageDates;

internal sealed record HierarchyChangesInfo(string Name, bool IsHidden, IReadOnlyList<string> Levels)
{
    public HierarchyChangesInfo(ModelChanges.HierarchyChanges hierarchy)
        : this(hierarchy.Name, hierarchy.IsHidden, hierarchy.Levels ?? [])
    {
    }
}
