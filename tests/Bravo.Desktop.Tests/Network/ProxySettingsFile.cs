using System;
using System.IO;
using System.Text.Json;
using Bravo.Core.Settings;

namespace Bravo.Desktop.Tests.Network;

/// <summary>
/// Writes a user settings file that specifies a custom proxy server, in the format that the application
/// stores.
/// </summary>
internal static class ProxySettingsFile
{
    /// <summary>
    /// Writes the file to the specified data directory. Call this method before the application that reads the
    /// file is built.
    /// </summary>
    /// <param name="appData">The test's data directory.</param>
    /// <param name="proxyAddress">The proxy server address, which no destination bypasses.</param>
    /// <param name="useDefaultCredentials">
    /// <see langword="false"/> to authenticate to the proxy server with the stored credentials instead of the
    /// Windows credentials.
    /// </param>
    public static void Write(TemporaryDirectory appData, Uri proxyAddress, bool useDefaultCredentials = true)
    {
        var settings = new
        {
            proxy = new
            {
                type = ProxyType.Custom,
                useDefaultCredentials,
                address = proxyAddress.AbsoluteUri,
                bypassOnLocal = false,
            },
        };

        File.WriteAllText(appData.Combine("usersettings.json"), JsonSerializer.Serialize(settings));
    }
}
