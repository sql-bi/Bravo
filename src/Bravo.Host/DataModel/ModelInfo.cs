using System.Collections.Generic;
using System.Linq;
using Bravo.Core.DataModel;

namespace Bravo.Host.DataModel;

internal sealed record ModelInfo(
    long TotalSize,
    int ColumnCount,
    int UnreferencedColumnCount,
    string? Culture,
    bool HasAutoDateTables,
    bool IsReadOnly,
    bool IsForReportServer,
    bool IsObfuscated,
    IReadOnlyList<TableInfo> Tables,
    IReadOnlyList<MeasureInfo> Measures,
    ModelSourceInfo Source)
{
    public ModelInfo(Model model)
        : this(
            model.TotalSize,
            model.ColumnCount,
            model.UnreferencedColumnCount,
            model.Culture,
            model.HasAutoDateTables,
            model.IsReadOnly,
            model.IsForReportServer,
            model.IsObfuscated,
            [.. model.Tables.Select(table => new TableInfo(table))],
            [.. model.Measures.Select(measure => new MeasureInfo(measure))],
            new ModelSourceInfo(model.Source))
    {
    }
}
