using System.Collections.Generic;
using System.Linq;
using Bravo.Core.Features.AnalyzeModel.DataModel;

namespace Bravo.Host.Features.AnalyzeModel;

internal sealed record ModelInfo(
    long TotalSize,
    int ColumnCount,
    int UnreferencedColumnCount,
    bool IsObfuscated,
    IReadOnlyList<TableInfo> Tables)
{
    public ModelInfo(Model model)
        : this(
            model.TotalSize,
            model.ColumnCount,
            model.UnreferencedColumnCount,
            model.IsObfuscated,
            [.. model.Tables.Select(table => new TableInfo(table))])
    {
    }
}
