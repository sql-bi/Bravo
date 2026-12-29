using System.Collections.Generic;
using System.Linq;
using Bravo.Core.Features.ManageDates;
using Dax.Template.Model;

namespace Bravo.Host.Features.ManageDates;

/// <summary>
/// Represents a table and its columns, measures and hierarchies that change. A calculated table also has its DAX
/// expression and some sample rows.
/// </summary>
internal sealed record TableChangesInfo(
    string Name,
    bool IsHidden,
    string? Expression,
    IReadOnlyList<object>? SampleRows,
    IReadOnlyList<ColumnChangesInfo> Columns,
    IReadOnlyList<MeasureChangesInfo> Measures,
    IReadOnlyList<HierarchyChangesInfo> Hierarchies)
{
    public TableChangesInfo(ModelChanges.TableChanges table)
        : this(
            table.Name,
            table.IsHidden,
            table.Expression,
            table.SampleRows,
            [.. table.Columns.Select(column => new ColumnChangesInfo(column))],
            [.. table.Measures.Select(measure => new MeasureChangesInfo(measure))],
            [.. table.Hierarchies.Select(hierarchy => new HierarchyChangesInfo(hierarchy))])
    {
    }
}
