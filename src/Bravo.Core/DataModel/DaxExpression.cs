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
        // Two or more are there on purpose, so leave them.
        if (text.StartsWith('\n') && !text.StartsWith("\n\n", StringComparison.Ordinal))
        {
            text = text[1..];
        }

        text = RemoveLast(text, '\n');

        return RemoveLast(text, ' ');
    }

    private static string RemoveLast(string text, char character)
    {
        var isSingle = text.EndsWith(character) && text.TrimEnd(character).Length == text.Length - 1;

        return isSingle ? text[..^1] : text;
    }
}
