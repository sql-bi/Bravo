namespace Bravo.Core.Features.FormatDax;

/// <summary>
/// Specifies where the expression of a measure starts: on the same line as the name or on a new one.
/// </summary>
internal enum LineBreakStyle
{
    SameLine,
    NewLine,

    /// <summary>
    /// Start where most measures of the model do.
    /// </summary>
    Auto,
}
