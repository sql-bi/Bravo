using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using Bravo.Core.DataModel;
using Model = Microsoft.AnalysisServices.Tabular.Model;

namespace Bravo.Core.Features.FormatDax;

/// <summary>
/// Replaces the expressions of some measures with the formatted ones.
/// </summary>
internal sealed class MeasureUpdate(IReadOnlyList<FormattedMeasure> measures, LineBreakStyle lineBreakStyle)
{
    private readonly LineBreakStyle _lineBreakStyle = lineBreakStyle;
    private readonly IReadOnlyList<FormattedMeasure> _measures = measures;

    /// <summary>
    /// Updates all the measures, or none of them if one is gone or has changed since the user saw it.
    /// </summary>
    public Result<UpdatedMeasure[]> Apply(Model model)
    {
        var matches = _measures.Select(measure => (Formatted: measure, Current: measure.FindUnchanged(model))).ToList();
        var changedMeasures = matches.Where(match => match.Current is null).Select(match => match.Formatted).ToList();
        if (changedMeasures.Count > 0)
        {
            return FormatDaxErrors.MeasuresChanged(changedMeasures);
        }

        var lineBreak = StartsOnNewLine(model) ? "\n" : "";

        return matches
            .Select(match => UpdatedMeasure.Update(match.Current!, lineBreak + match.Formatted.FormattedExpression))
            .ToArray();
    }

    private bool StartsOnNewLine(Model model)
    {
        return _lineBreakStyle switch
        {
            LineBreakStyle.SameLine => false,
            LineBreakStyle.NewLine => true,
            LineBreakStyle.Auto => MostMeasuresStartOnNewLine(model),
            _ => throw new UnreachableException(),
        };
    }

    private static bool MostMeasuresStartOnNewLine(Model model)
    {
        return model.Tables
            .SelectMany(table => table.Measures)
            .CountBy(measure => DaxExpression.StartsOnNewLine(measure.Expression))
            .MaxBy(count => count.Value)
            .Key;
    }
}
