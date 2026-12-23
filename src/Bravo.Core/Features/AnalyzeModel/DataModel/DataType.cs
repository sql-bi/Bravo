namespace Bravo.Core.Features.AnalyzeModel.DataModel;

/// <summary>
/// The data types of the Tabular Object Model. Don't rename them: a VPAX file stores a column's data type by name.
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
