namespace Bravo.Core.Features.FormatDax;

internal sealed record FormatOptions(
    bool UseShortLines,
    bool SkipSpaceAfterFunctions,
    char ListSeparator,
    char DecimalSeparator);
