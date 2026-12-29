using Dax.Template.Model;

namespace Bravo.Host.Features.ManageDates;

internal sealed record ColumnChangesInfo(string Name, bool IsHidden, string? DataType)
{
    public ColumnChangesInfo(ModelChanges.ColumnChanges column)
        : this(column.Name, column.IsHidden, column.DataType)
    {
    }
}
