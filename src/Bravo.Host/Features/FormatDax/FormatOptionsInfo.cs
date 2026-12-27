using Bravo.Core.Features.FormatDax;

namespace Bravo.Host.Features.FormatDax;

internal sealed record FormatOptionsInfo(
    bool UseShortLines,
    bool SkipSpaceAfterFunctions,
    char ListSeparator,
    char DecimalSeparator)
{
    public FormatOptions ToFormatOptions()
    {
        return new FormatOptions(UseShortLines, SkipSpaceAfterFunctions, ListSeparator, DecimalSeparator);
    }
}
