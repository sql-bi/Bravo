using System.Collections.Generic;
using System.Linq;
using Bravo.Core.Features.FormatDax;

namespace Bravo.Host.Features.FormatDax;

internal sealed record UpdateMeasuresRequest(IReadOnlyList<FormattedMeasureInfo> Measures, LineBreakStyle LineBreakStyle)
{
    public MeasureUpdate ToMeasureUpdate()
    {
        return new MeasureUpdate([.. Measures.Select(measure => measure.ToFormattedMeasure())], LineBreakStyle);
    }
}
