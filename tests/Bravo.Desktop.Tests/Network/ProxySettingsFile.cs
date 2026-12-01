using System;
using System.IO;
using System.Text.Json;
using System.Threading.Tasks;
using Xunit;

namespace Bravo.Desktop.Tests.Network;

/// <summary>
/// A user settings file with a custom proxy server, in the format that the application stores: the proxy type is
/// a number in the file.
/// </summary>
internal static class ProxySettingsFile
{
    private const int CustomProxy = 2;

    /// <summary>
    /// Writes the file in a data folder, before the application that reads it starts.
    /// </summary>
    /// <param name="dataFolder">The data folder of the test.</param>
    /// <param name="proxy">The address of the proxy server, which no destination bypasses.</param>
    /// <param name="useDefaultCredentials">
    /// Whether the application authenticates to the proxy server with the default Windows credentials.
    /// </param>
    public static Task WriteAsync(TemporaryFolder dataFolder, Uri proxy, bool useDefaultCredentials)
    {
        var settings = new
        {
            proxy = new { type = CustomProxy, useDefaultCredentials, address = proxy.AbsoluteUri, bypassOnLocal = false },
        };

        return File.WriteAllTextAsync(
            dataFolder.Combine("usersettings.json"),
            JsonSerializer.Serialize(settings),
            TestContext.Current.CancellationToken);
    }
}
