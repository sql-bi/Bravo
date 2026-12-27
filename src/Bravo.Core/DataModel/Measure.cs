using System.IO;
using Microsoft.AnalysisServices.Tabular;

namespace Bravo.Core.DataModel;

internal sealed class Measure
{
    // Manage Dates adds this annotation to every object that it creates.
    private const string ManageDatesAnnotation = "SQLBI_Template";

    internal Measure(Dax.Metadata.Measure daxMeasure, Database? database)
    {
        Name = daxMeasure.MeasureName?.Name ?? throw new InvalidDataException("A measure of the model has no name.");
        TableName = daxMeasure.Table.TableName?.Name
            ?? throw new InvalidDataException("A table of the model has no name.");
        Expression = DaxExpression.Normalize(daxMeasure.MeasureExpression?.Expression);
        IsHidden = daxMeasure.IsHidden;
        var tomMeasure = database?.Model.Tables.Find(TableName)?.Measures.Find(Name);
        IsCreatedByManageDates = tomMeasure?.Annotations.Contains(ManageDatesAnnotation) is true;
    }

    public string Name { get; }

    public string TableName { get; }

    public string Expression { get; }

    public bool IsHidden { get; }

    /// <summary>
    /// Gets a value indicating whether Manage Dates created this measure. It's always <see langword="false"/> for a
    /// VPAX file, because the VertiPaq Analyzer model doesn't say it.
    /// </summary>
    public bool IsCreatedByManageDates { get; }
}
