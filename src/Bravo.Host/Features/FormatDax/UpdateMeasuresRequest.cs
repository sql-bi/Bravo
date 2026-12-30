using System;
using System.Collections.Generic;
using System.Linq;
using Bravo.Core.Features.FormatDax;

namespace Bravo.Host.Features.FormatDax;

/// <summary>
/// Represents the measures to update. The page chooses the ID, so that it can cancel the update while it waits for the
/// response.
/// </summary>
internal sealed record UpdateMeasuresRequest(
    Guid Id,
    IReadOnlyList<FormattedMeasureInfo> Measures,
    LineBreakStyle LineBreakStyle)
{
    public MeasureUpdate ToMeasureUpdate()
    {
        return new MeasureUpdate([.. Measures.Select(measure => measure.ToFormattedMeasure())], LineBreakStyle);
    }
}
