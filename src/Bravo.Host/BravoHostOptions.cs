using System.Security.Cryptography;
using Bravo.Core;

namespace Bravo.Host;

internal sealed class BravoHostOptions
{
    // The length is in hexadecimal digits, so the key has 128 random bits.
    private const int ApiKeyLength = 32;

    public DataFolder DataFolder { get; init; } = DataFolder.Default;

    /// <summary>
    /// Gets the port that the host listens on. The default, 0, lets the operating system choose a free port.
    /// </summary>
    public int Port { get; init; }

    /// <summary>
    /// Gets the key that the web UI sends with every API call. The page receives it in the fragment of its address,
    /// which a browser never sends to a server. Never put the key in a query string, on a command line or in a log.
    /// </summary>
    public string ApiKey { get; } = RandomNumberGenerator.GetHexString(ApiKeyLength, lowercase: true);
}
