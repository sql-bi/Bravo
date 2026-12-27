using System.Collections.Generic;
using System.Linq;
using Bravo.Core.Features.FormatDax;

namespace Bravo.Host.Features.FormatDax;

internal sealed record FormattedExpressionInfo(string Expression, IReadOnlyList<SyntaxErrorInfo> Errors)
{
    public FormattedExpressionInfo(FormattedExpression formatted)
        : this(formatted.Expression, [.. formatted.Errors.Select(error => new SyntaxErrorInfo(error))])
    {
    }
}
