using Bravo.Core.DataModel;
using Measure = Microsoft.AnalysisServices.Tabular.Measure;
using Model = Microsoft.AnalysisServices.Tabular.Model;

namespace Bravo.Core.Features.FormatDax;

/// <summary>
/// Represents a measure to update: the expression that the user has seen and the one that replaces it.
/// </summary>
internal sealed record FormattedMeasure(string TableName, string Name, string Expression, string FormattedExpression)
{
    /// <summary>
    /// Returns the measure of a model, or <see langword="null"/> if it's gone or if the user has never seen its current
    /// expression.
    /// </summary>
    public Measure? FindUnchanged(Model model)
    {
        var measure = model.Tables.Find(TableName)?.Measures.Find(Name);

        return measure is not null && DaxExpression.Normalize(measure.Expression) == Expression ? measure : null;
    }
}
