namespace Bravo.Api.Application;

/// <summary>
/// The culture of the current Windows user, which is the regional format selected in Windows. The web UI uses
/// <c>ietfLanguageTag</c> as its default locale.
/// </summary>
public sealed record ApplicationCulture
{
    /// <summary>
    /// The BCP 47 language tag of the culture, such as <c>en-US</c>.
    /// </summary>
    public required string IetfLanguageTag { get; init; }

    /// <summary>
    /// The ISO 639-1 two-letter language code of the culture, such as <c>en</c>. If the language has no
    /// two-letter code, this is the ISO 639-3 three-letter code.
    /// </summary>
    public required string TwoLetterISOLanguageName { get; init; }
}
