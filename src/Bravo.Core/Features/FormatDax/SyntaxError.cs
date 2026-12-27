namespace Bravo.Core.Features.FormatDax;

/// <summary>
/// Represents a syntax error in an expression. The line and the column start at 0.
/// </summary>
internal sealed record SyntaxError(int Line, int Column, string? Message);
