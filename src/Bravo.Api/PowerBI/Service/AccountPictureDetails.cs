namespace Bravo.Api.PowerBI.Service;

/// <summary>
/// The picture of the account signed in to the Power BI service.
/// </summary>
public sealed record AccountPictureDetails
{
    /// <summary>
    /// The picture as a <c>data:</c> URL of a JPEG, PNG, GIF, or BMP image, ready to use as the source of an
    /// image element. Omitted if the account has no picture.
    /// </summary>
    public string? Picture { get; init; }
}
