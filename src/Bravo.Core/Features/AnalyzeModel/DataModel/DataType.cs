namespace Bravo.Core.Features.AnalyzeModel.DataModel;

/// <summary>
/// Specifies the data type of a column. Don't rename the members, because a VPAX file stores data types by name.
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
