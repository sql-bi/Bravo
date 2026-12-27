using Bravo.Core.DataModel;

namespace Bravo.Host.DataModel;

internal sealed record MeasureInfo(
    string Name,
    string TableName,
    string Expression,
    bool IsHidden,
    bool IsCreatedByManageDates)
{
    public MeasureInfo(Measure measure)
        : this(
            measure.Name,
            measure.TableName,
            measure.Expression,
            measure.IsHidden,
            measure.IsCreatedByManageDates)
    {
    }
}
