using System.IO;
using Microsoft.AnalysisServices.Tabular;

namespace Bravo.Core.DataModel;

internal sealed class Measure
{
    internal Measure(Dax.Metadata.Measure daxMeasure, Database? database)
    {
        Name = daxMeasure.MeasureName?.Name ?? throw new InvalidDataException("A measure of the model has no name.");
        TableName = daxMeasure.Table.TableName?.Name
            ?? throw new InvalidDataException("A table of the model has no name.");
        Expression = DaxExpression.Normalize(daxMeasure.MeasureExpression?.Expression);
        DisplayFolder = daxMeasure.DisplayFolder?.Note ?? "";
        IsHidden = daxMeasure.IsHidden;
        var tomMeasure = database?.Model.Tables.Find(TableName)?.Measures.Find(Name);
        IsCreatedByManageDates = tomMeasure?.Annotations.Contains(Model.ManageDatesAnnotation) is true;
    }

    public string Name { get; }

    public string TableName { get; }

    public string Expression { get; }

    /// <summary>
    /// Gets the folder where Power BI Desktop shows the measure, such as <c>Sales\Margin</c>. It's empty if the measure
    /// has none.
    /// </summary>
    public string DisplayFolder { get; }

    public bool IsHidden { get; }

    /// <summary>
    /// Gets a value indicating whether Manage Dates created this measure. It's always <see langword="false"/> for a
    /// VPAX file, because the VertiPaq Analyzer model doesn't say it.
    /// </summary>
    public bool IsCreatedByManageDates { get; }
}
