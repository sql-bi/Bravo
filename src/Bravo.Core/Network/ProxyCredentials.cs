using System;
using System.Net;
using Bravo.Core.Settings;

namespace Bravo.Core.Network;

/// <summary>
/// Supplies the credentials for a proxy that requests authentication: the credentials that the user stored, if
/// the user chose to use them, otherwise those of the current Windows user.
/// </summary>
/// <remarks>
/// .NET calls it for every authentication challenge, so a change of that choice or of the stored credentials
/// takes effect on the next challenge, without a restart.
/// </remarks>
public sealed class ProxyCredentials(IUserSettingsStore settings, IProxyCredentialStore store) : ICredentials
{
    private readonly IUserSettingsStore _settings = settings;
    private readonly IProxyCredentialStore _store = store;

    public NetworkCredential? GetCredential(Uri uri, string authType)
    {
        // Check the setting before reading the store, in this order. With the default settings nothing then
        // reads the Windows Credential Manager, so a test that builds the host never reads the credentials of the
        // machine it runs on.
        if (!_settings.Current.Proxy.UseDefaultCredentials && _store.Read() is { } stored)
        {
            return stored;
        }

        // The credentials of the current Windows user are offered only for Negotiate and NTLM, the schemes that
        // never send a password. No setting has to allow this: Chromium, the browser engine of WebView2, does the
        // same for a proxy by default (https://www.chromium.org/developers/design-documents/http-authentication/).
        // As a result, any proxy that a connection goes through can request the Windows identity of the user.
        return IsIntegrated(authType) ? CredentialCache.DefaultNetworkCredentials : null;
    }

    private static bool IsIntegrated(string authType)
    {
        return string.Equals(authType, "Negotiate", StringComparison.OrdinalIgnoreCase)
            || string.Equals(authType, "NTLM", StringComparison.OrdinalIgnoreCase);
    }
}
