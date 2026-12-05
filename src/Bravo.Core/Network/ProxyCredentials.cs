using System;
using System.Net;
using Bravo.Core.Settings;

namespace Bravo.Core.Network;

/// <summary>
/// Provides the credentials for a proxy server that requests authentication. They are the credentials that the
/// user stored, if the user chose to use them, and otherwise those of the current Windows user.
/// </summary>
/// <remarks>
/// .NET calls <see cref="GetCredential"/> for every authentication challenge. A change to that choice or to
/// the stored credentials therefore takes effect on the next challenge, without a restart.
/// </remarks>
public sealed class ProxyCredentials(IUserSettingsStore settings, IProxyCredentialStore store) : ICredentials
{
    private readonly IUserSettingsStore _settings = settings;
    private readonly IProxyCredentialStore _store = store;

    public NetworkCredential? GetCredential(Uri uri, string authType)
    {
        // Check the setting before reading the store, so that Windows Credential Manager isn't read for a
        // user who doesn't use stored credentials.
        if (!_settings.Current.Proxy.UseDefaultCredentials && _store.GetCredential() is { } stored)
        {
            return stored;
        }

        // Offer the current Windows user's credentials only for Negotiate and NTLM, which never send a
        // password. .NET refuses them for Basic and Digest only when the ICredentials object is
        // CredentialCache.DefaultCredentials itself. From this class, it would send an empty user name and
        // password.
        //
        // No setting has to allow this. Chromium, the browser engine of WebView2, does the same for a proxy
        // by default (https://www.chromium.org/developers/design-documents/http-authentication/). Any proxy
        // server that a connection goes through can therefore request the user's Windows identity.
        return IsIntegratedAuthentication(authType) ? CredentialCache.DefaultNetworkCredentials : null;
    }

    private static bool IsIntegratedAuthentication(string authType)
    {
        return string.Equals(authType, "Negotiate", StringComparison.OrdinalIgnoreCase)
            || string.Equals(authType, "NTLM", StringComparison.OrdinalIgnoreCase);
    }
}
