using System;
using System.Net;

namespace Bravo.Core.Network;

/// <summary>
/// Converts between a <see cref="NetworkCredential"/> and the single user name string that users type and
/// Windows stores.
/// </summary>
/// <remarks>
/// <c>domain\user</c> is split into a domain and a user name. Any other string, such as <c>user@domain</c>, is
/// the user name as it is.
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

        if (string.IsNullOrEmpty(credential.Domain))
        {
            return credential.UserName;
        }

        return $"{credential.Domain}{DomainSeparator}{credential.UserName}";
    }
}
