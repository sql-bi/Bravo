using System.Collections.Generic;
using System.Linq;
using Bravo.Core.Features.ManageDates;
using Dax.Template.Model;

namespace Bravo.Host.Features.ManageDates.TemplateEditor;

/// <param name="Preview">
/// The sample rows, or <see langword="null"/> if the table isn't calculated or the user wants no rows.
/// </param>
internal sealed record TemplateEditorTable(
    string Name,
    bool IsHidden,
    string? Expression,
    IReadOnlyList<object>? Preview,
    IReadOnlyList<ColumnChangesInfo> Columns,
    IReadOnlyList<MeasureChangesInfo> Measures,
    IReadOnlyList<HierarchyChangesInfo> Hierarchies)
{
    public TemplateEditorTable(ModelChanges.TableChanges table)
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
