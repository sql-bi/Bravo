using System;

namespace Bravo.Core.DataModel;

internal static class DaxExpression
{
    /// <summary>
    /// Removes the differences that a user doesn't see: Windows line breaks, a single line break at the start, and a
    /// single line break or space at the end. Power BI Desktop users often begin an expression on a new line, and other
    /// tools don't: https://github.com/sql-bi/Bravo/issues/86
    /// </summary>
    public static string Normalize(string? expression)
    {
        if (expression is null)
        {
            return "";
        }

        var text = expression.Replace("\r\n", "\n");
        if (StartsOnNewLine(text))
        {
            text = text[1..];
        }

        text = RemoveLast(text, '\n');

        return RemoveLast(text, ' ');
    }

    /// <summary>
    /// Determines whether an expression begins with a single line break, which the engine always stores as <c>\n</c>.
    /// </summary>
    public static bool StartsOnNewLine(string? expression)
    {
        // Two or more are there on purpose, so they don't count.
        return expression is not null
            && expression.StartsWith('\n')
            && !expression.StartsWith("\n\n", StringComparison.Ordinal);
    }

    private static string RemoveLast(string text, char character)
    {
        var isSingle = text.EndsWith(character) && text.TrimEnd(character).Length == text.Length - 1;

        return isSingle ? text[..^1] : text;
    }
}
