using System.Security.Cryptography;
using Bravo.Core;

namespace Bravo.Host;

internal sealed class BravoHostOptions
{
    // In hexadecimal digits. Each one holds 4 random bits, so the key has 128.
    private const int ApiKeyLength = 32;

    /// <summary>
    /// The folder for the user's data.
    /// </summary>
    public DataFolder DataFolder { get; init; } = DataFolder.Default;

    /// <summary>
    /// The port the host listens on. The default, 0, lets the operating system choose a free port.
    /// </summary>
    public int Port { get; init; }

    /// <summary>
    /// The key that the web UI must send with every call to the API. Whoever starts the host gives it to the page in
    /// the fragment of the page's address, which a browser never sends to a server. Don't put it in a query string, on
    /// a command line or in a log.
    /// </summary>
    public string ApiKey { get; } = RandomNumberGenerator.GetHexString(ApiKeyLength, lowercase: true);
}
