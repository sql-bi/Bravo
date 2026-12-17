namespace Bravo.Core.Features.AnalyzeModel.DataModel;

/// <summary>
/// The names and values come from the DataType enumeration of the Tabular Object Model, because a VPAX file stores each
/// column's data type by that name.
/// </summary>
internal enum DataType
{
    Automatic = 1,
    String = 2,
    Int64 = 6,
    Double = 8,
    DateTime = 9,
    Decimal = 10,
    Boolean = 11,
    Binary = 17,
    Unknown = 19,
    Variant = 20,
}
