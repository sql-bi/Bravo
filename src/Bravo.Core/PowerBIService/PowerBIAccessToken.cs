using System;

namespace Bravo.Core.PowerBIService;

// A class rather than a record, because the ToString method of a record prints every property, and a token must
// never reach a log record or an exception message.
/// <summary>
/// Represents a Microsoft Entra ID access token for the Power BI service.
/// </summary>
public sealed class PowerBIAccessToken
{
    /// <summary>
    /// Initializes a new instance of the <see cref="PowerBIAccessToken"/> class.
    /// </summary>
    /// <param name="token">The access token.</param>
    /// <param name="expiresOn">The time when the access token expires.</param>
    /// <exception cref="ArgumentException"><paramref name="token"/> is empty.</exception>
    public PowerBIAccessToken(string token, DateTimeOffset expiresOn)
    {
        ArgumentException.ThrowIfNullOrEmpty(token);

        Token = token;
        ExpiresOn = expiresOn;
    }

    /// <summary>
    /// Gets the access token.
    /// </summary>
    public string Token { get; }

    /// <summary>
    /// Gets the time when the access token expires.
    /// </summary>
    public DateTimeOffset ExpiresOn { get; }

    /// <summary>
    /// Returns a string that describes the access token without its value.
    /// </summary>
    public override string ToString()
    {
        return "Power BI access token";
    }
}
