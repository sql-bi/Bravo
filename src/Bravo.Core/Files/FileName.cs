using System.Text.RegularExpressions;

namespace Bravo.Core.Files;

internal static partial class FileName
{
    // Path.GetInvalidFileNameChars returns other characters on Linux, where the tests run too.
    [GeneratedRegex("""[\x00-\x1F<>:"/\\|?*]""")]
    private static partial Regex InvalidCharacterRegex { get; }

    // Windows can mistake these names for devices, even with an extension, and then the data is lost:
    // https://learn.microsoft.com/windows/win32/fileio/naming-a-file
    [GeneratedRegex(
        @"^(CON|PRN|AUX|NUL|(COM|LPT)[1-9¹²³]) *(?=\.|$)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex ReservedNameRegex { get; }

    [GeneratedRegex(@"[. ]\z")]
    private static partial Regex TrailingDotOrSpaceRegex { get; }

    /// <summary>
    /// Returns a name that Windows accepts for a file, with an underscore in place of each invalid character.
    /// </summary>
    public static string Create(string name)
    {
        var validName = InvalidCharacterRegex.Replace(name, "_");

        return ReservedNameRegex.Replace(validName, "$0_");
    }

    /// <summary>
    /// Returns a name that Windows accepts for a folder, with an underscore in place of each invalid character. A dot
    /// or a space at the end is invalid too, because Windows drops it.
    /// </summary>
    public static string CreateForFolder(string name)
    {
        return TrailingDotOrSpaceRegex.Replace(Create(name), "_");
    }
}
