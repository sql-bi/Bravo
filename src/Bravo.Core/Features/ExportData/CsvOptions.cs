namespace Bravo.Core.Features.ExportData;

/// <summary>
/// Represents the options of a CSV file.
/// </summary>
/// <param name="Encoding">The encoding. Only UTF-16 files start with a byte order mark.</param>
/// <param name="Delimiter">
/// The character between two fields, or <see langword="null"/> for the list separator of the user's regional format.
/// </param>
/// <param name="QuoteText">
/// Whether to enclose the headers and all the text fields in quotes, even if they don't need them.
/// </param>
internal sealed record CsvOptions(CsvEncoding Encoding, char? Delimiter, bool QuoteText)
{
    /// <summary>
    /// Determines whether a character can separate two fields. Programs can't tell a quotation mark, a space or a line
    /// break from the text of a field.
    /// </summary>
    public static bool IsValidDelimiter(char character)
    {
        return character is not ('"' or ' ' or '\r' or '\n');
    }
}
