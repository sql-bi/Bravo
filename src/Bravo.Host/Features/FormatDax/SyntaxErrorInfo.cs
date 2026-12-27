using Bravo.Core.Features.FormatDax;

namespace Bravo.Host.Features.FormatDax;

internal sealed record SyntaxErrorInfo(int Line, int Column, string? Message)
{
    public SyntaxErrorInfo(SyntaxError error)
        : this(error.Line, error.Column, error.Message)
    {
    }
}
