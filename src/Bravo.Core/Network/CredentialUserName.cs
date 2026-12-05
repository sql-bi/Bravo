using System;
using System.Net;

namespace Bravo.Core.Network;

/// <summary>
/// Converts between a <see cref="NetworkCredential"/> and the single user name string that a user enters and
/// that Windows Credential Manager stores.
/// </summary>
/// <remarks>
/// A down-level logon name, such as <c>CONTOSO\user</c>, is split into the domain and the user name. Any other
/// string, such as the user principal name <c>user@contoso.com</c>, is the user name as is.
/// </remarks>
public static class CredentialUserName
{
    private const char DomainSeparator = '\\';

    public static NetworkCredential ToCredential(string userName, string password)
    {
        ArgumentNullException.ThrowIfNull(userName);

        var parts = userName.Split(DomainSeparator);
        if (parts.Length != 2)
        {
            return new NetworkCredential(userName, password);
        }

        return new NetworkCredential(parts[1], password, parts[0]);
    }

    public static string FromCredential(NetworkCredential credential)
    {
        ArgumentNullException.ThrowIfNull(credential);

        // Windows can return a user name that includes its domain together with the domain itself.
        if (string.IsNullOrEmpty(credential.Domain) || credential.UserName.Contains(DomainSeparator))
        {
            return credential.UserName;
        }

        return $"{credential.Domain}{DomainSeparator}{credential.UserName}";
    }
}
