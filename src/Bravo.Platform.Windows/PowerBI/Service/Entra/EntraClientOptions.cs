namespace Bravo.Platform.Windows.PowerBI.Service.Entra;

/// <summary>
/// Options for the sign-in client: the token cache location and the broker window title.
/// </summary>
public sealed record EntraClientOptions
{
    /// <summary>
    /// The folder that contains the token cache file.
    /// </summary>
    public required string TokenCacheFolder { get; init; }

    /// <summary>
    /// The token cache file name.
    /// </summary>
    public required string TokenCacheFileName { get; init; }

    /// <summary>
    /// The title of the Windows broker's sign-in window.
    /// </summary>
    public required string BrokerTitle { get; init; }
}
