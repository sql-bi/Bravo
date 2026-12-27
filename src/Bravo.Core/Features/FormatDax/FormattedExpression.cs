using System.Collections.Generic;

namespace Bravo.Core.Features.FormatDax;

/// <summary>
/// Represents the outcome of formatting an expression. If it has syntax errors, the expression stays as it was.
/// </summary>
internal sealed record FormattedExpression(string Expression, IReadOnlyList<SyntaxError> Errors);
