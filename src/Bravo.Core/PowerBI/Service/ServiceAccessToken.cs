using System;
using System.Globalization;

namespace Bravo.Core.PowerBI.Service;

// A class, not a record: a record's ToString prints every property, and a token value must never reach a log
// record or an exception message.
/// <summary>
/// A Microsoft Entra ID access token for the Power BI service.
/// </summary>
public sealed class ServiceAccessToken
{
    public ServiceAccessToken(string value, DateTimeOffset expiresOn)
    {
        ArgumentException.ThrowIfNullOrEmpty(value);

        Value = value;
        ExpiresOn = expiresOn;
    }

    public string Value { get; }

    public DateTimeOffset ExpiresOn { get; }

    /// <summary>
    /// Returns a description that omits the token value.
    /// </summary>
    public override string ToString()
    {
        return string.Create(CultureInfo.InvariantCulture, $"Access token that expires at {ExpiresOn:u}");
    }
}
