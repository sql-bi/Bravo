namespace Bravo.Api.Application;

/// <summary>
/// The culture of the Windows user: the regional format set in Windows. The web UI takes its default locale from
/// <c>ietfLanguageTag</c>.
/// </summary>
public sealed record ApplicationCulture
{
    /// <summary>
    /// The BCP 47 language tag of the culture, such as <c>en-US</c>.
    /// </summary>
    public required string IetfLanguageTag { get; init; }

    /// <summary>
    /// The ISO 639-1 two-letter code of the language of the culture, such as <c>en</c>. For a language that has
    /// no two-letter code, the ISO 639-3 three-letter code.
    /// </summary>
    public required string TwoLetterISOLanguageName { get; init; }
}
