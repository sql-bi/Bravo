using Bravo.Core.Features.FormatDax;

namespace Bravo.Host.Features.FormatDax;

internal sealed record FormattedMeasureInfo(
    string TableName,
    string Name,
    string Expression,
    string FormattedExpression)
{
    public FormattedMeasure ToFormattedMeasure()
    {
        return new FormattedMeasure(TableName, Name, Expression, FormattedExpression);
    }
}
