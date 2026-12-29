using Dax.Template.Model;

namespace Bravo.Host.Features.ManageDates;

internal sealed record MeasureChangesInfo(string Name, bool IsHidden, string? Expression, string? DisplayFolder)
{
    public MeasureChangesInfo(ModelChanges.MeasureChanges measure)
        : this(measure.Name, measure.IsHidden, measure.Expression, measure.DisplayFolder)
    {
    }
}
