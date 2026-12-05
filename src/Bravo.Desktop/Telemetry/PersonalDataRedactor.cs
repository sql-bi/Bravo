using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text.RegularExpressions;
using Windows.Win32;

namespace Bravo.Desktop.Telemetry;

/// <summary>
/// Redacts personal data from a text, such as an exception message or a source file path, before the text
/// leaves the computer.
/// </summary>
/// <remarks>
/// <para>
/// The text inside a sensitive tag becomes <c>[REDACTED]</c>. Analysis Services and other libraries mark the
/// sensitive parts of their messages with the tags <![CDATA[<pii>, <oii>, <euii>, <eupi>, and <conn>]]>.
/// </para>
/// <para>
/// The user profile directory, the user name, and the computer names are each replaced by the Windows
/// environment variable that has the same value: <c>%USERPROFILE%</c>, <c>%USERNAME%</c>, or
/// <c>%COMPUTERNAME%</c>.
/// </para>
/// </remarks>
internal sealed partial class PersonalDataRedactor
{
    // The web UI removes the same tags when it copies an error message, in web/helpers/utils.ts. Change both
    // lists together.
    internal const string SensitiveTagNames = "pii|oii|euii|eupi|conn";

    private const string RedactedText = "[REDACTED]";

    private readonly List<(Regex Pattern, string Replacement)> _names = [];

    /// <summary>
    /// Initializes a new instance of the <see cref="PersonalDataRedactor"/> class.
    /// </summary>
    /// <param name="userProfilePath">The user profile directory path.</param>
    /// <param name="userName">The user name.</param>
    /// <param name="machineNames">The computer names, such as the NetBIOS name and the DNS host name.</param>
    public PersonalDataRedactor(string userProfilePath, string userName, params string[] machineNames)
        : this([userProfilePath], userName, machineNames)
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="PersonalDataRedactor"/> class for a user profile directory
    /// that has more than one path.
    /// </summary>
    /// <param name="userProfilePaths">
    /// The paths of the user profile directory, such as its long path and its short (8.3) path.
    /// </param>
    /// <param name="userName">The user name.</param>
    /// <param name="machineNames">The computer names, such as the NetBIOS name and the DNS host name.</param>
    internal PersonalDataRedactor(string[] userProfilePaths, string userName, string[] machineNames)
    {
        // Replace the profile directory first, because its path usually contains the user name.
        foreach (var path in userProfilePaths.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            AddName(path.TrimEnd('\\'), "%USERPROFILE%");
        }

        AddName(userName, "%USERNAME%");

        // Replace longer names first. The NetBIOS name can be the first 15 characters of the DNS host name.
        var names = machineNames.Distinct(StringComparer.OrdinalIgnoreCase).OrderByDescending(name => name.Length);
        foreach (var machineName in names)
        {
            AddName(machineName, "%COMPUTERNAME%");
        }
    }

    /// <summary>
    /// Creates a redactor for the current user and this computer.
    /// </summary>
    public static PersonalDataRedactor Create()
    {
        var userProfilePath = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

        return new PersonalDataRedactor(
            [userProfilePath, GetShortPath(userProfilePath)],
            Environment.UserName,
            [Environment.MachineName, GetHostName()]);
    }

    /// <summary>
    /// Redacts the personal data in the specified text.
    /// </summary>
    public string Redact(string text)
    {
        ArgumentNullException.ThrowIfNull(text);

        try
        {
            text = SensitiveTagRegex().Replace(text, $"<$1>{RedactedText}</$1>");
        }
        catch (RegexMatchTimeoutException)
        {
            // A text with many unclosed tags can take longer than the time limit to scan. The text might still
            // contain sensitive data, so none of it is returned.
            return RedactedText;
        }

        foreach (var (pattern, replacement) in _names)
        {
            text = pattern.Replace(text, replacement);
        }

        return text;
    }

    // Returns the short (8.3) form of a path, or the path itself if it has none. Windows uses the short form
    // in the TEMP environment variable when the profile directory name has a space, so paths under the
    // temporary directory have a shortened user name.
    private static string GetShortPath(string path)
    {
        if (path.Length == 0)
        {
            return path;
        }

        Span<char> buffer = stackalloc char[(int)PInvoke.MAX_PATH];
        var length = PInvoke.GetShortPathName(path, buffer);

        // The function returns 0 if it fails, and the required size if the buffer is too small.
        return length > 0 && length < buffer.Length ? buffer[..(int)length].ToString() : path;
    }

    // Returns the computer's DNS host name, which can be longer than its NetBIOS name.
    private static string GetHostName()
    {
        try
        {
            return Dns.GetHostName();
        }
        catch (SocketException)
        {
            return string.Empty;
        }
    }

    [GeneratedRegex(
        @"<(" + SensitiveTagNames + @")>(.*?)</\1>",
        RegexOptions.IgnoreCase | RegexOptions.Singleline,
        matchTimeoutMilliseconds: 1000)]
    private static partial Regex SensitiveTagRegex();

    private void AddName(string name, string replacement)
    {
        if (name.Length == 0)
        {
            return;
        }

        // Match whole words only. A user name can be part of another word, and the profile directory can be the
        // start of another path, as C:\Users\anna is of C:\Users\annabel.
        var pattern = $@"(?<!\w){Regex.Escape(name)}(?!\w)";
        _names.Add((new Regex(pattern, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant), replacement));
    }
}
