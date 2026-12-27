using Microsoft.AnalysisServices.Tabular;

namespace Bravo.Core.Features.FormatDax;

/// <summary>
/// Represents a measure whose expression has been replaced.
/// </summary>
internal sealed class UpdatedMeasure
{
    private readonly bool _hadError;
    private readonly Measure _measure;

    private UpdatedMeasure(Measure measure)
    {
        _hadError = HasError(measure);
        _measure = measure;
    }

    public string Name => _measure.Name;

    public string TableName => _measure.Table.Name;

    /// <summary>
    /// Gets the engine's error if the measure worked before the update but no longer does. Read it after saving the
    /// model: the engine accepts an expression that doesn't work, and reports its error only then.
    /// </summary>
    public string? NewError => !_hadError && HasError(_measure) ? _measure.ErrorMessage : null;

    public static UpdatedMeasure Update(Measure measure, string expression)
    {
        var updatedMeasure = new UpdatedMeasure(measure);
        measure.Expression = expression;

        return updatedMeasure;
    }

    private static bool HasError(Measure measure)
    {
        return !string.IsNullOrEmpty(measure.ErrorMessage);
    }
}
