using System;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text.RegularExpressions;

namespace Bravo.Desktop.Diagnostics;

/// <summary>
/// Replaces the names that identify the user and the computer in a text: the user profile folder, the user name
/// and the computer names.
/// </summary>
/// <remarks>
/// Each is replaced by the Windows environment variable that holds it: <c>%USERPROFILE%</c>, <c>%USERNAME%</c> or
/// <c>%COMPUTERNAME%</c>.
/// </remarks>
internal sealed class PersonalNames
{
    private readonly string _userProfile;
    private readonly string _userName;
    private readonly string[] _machineNames;

    /// <summary>
    /// <paramref name="machineNames"/> are the names of the computer, such as its NetBIOS name and its DNS host
    /// name.
    /// </summary>
    public PersonalNames(string userProfile, string userName, params string[] machineNames)
    {
        _userProfile = userProfile.TrimEnd('\\');
        _userName = userName;

        // Longer names are replaced first: the NetBIOS name can be the first 15 characters of the DNS host name.
        _machineNames =
        [
            .. machineNames.Distinct(StringComparer.OrdinalIgnoreCase).OrderByDescending(name => name.Length),
        ];
    }

    /// <summary>
    /// Returns the names of the current user and of this computer.
    /// </summary>
    public static PersonalNames OfCurrentUser()
    {
        return new PersonalNames(
            Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            Environment.UserName,
            Environment.MachineName,
            GetHostName());
    }

    public string RemoveFrom(string text)
    {
        ArgumentNullException.ThrowIfNull(text);

        // Replace the profile folder first: its path usually contains the user name.
        text = ReplaceWord(text, _userProfile, "%USERPROFILE%");
        text = ReplaceWord(text, _userName, "%USERNAME%");
        foreach (var machineName in _machineNames)
        {
            text = ReplaceWord(text, machineName, "%COMPUTERNAME%");
        }

        return text;
    }

    /// <summary>
    /// Returns the DNS host name of the computer, which can be longer than its NetBIOS name.
    /// </summary>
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

    private static string ReplaceWord(string text, string word, string replacement)
    {
        if (word.Length == 0)
        {
            return text;
        }

        // Match whole words only: a user name can also occur inside another word, and the profile folder can be the
        // prefix of another folder, as C:\Users\anna is of C:\Users\annabel.
        var pattern = $@"(?<!\w){Regex.Escape(word)}(?!\w)";
        return Regex.Replace(text, pattern, replacement, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    }
}
