namespace Bravo.Api.PowerBIService;

/// <summary>
/// The picture of the account that is signed in to the Power BI service.
/// </summary>
public sealed record AccountPictureDetails
{
    /// <summary>
    /// The picture as a <c>data:</c> URL of a JPEG, PNG, GIF, or BMP image, which can be the source of an image
    /// element. It's omitted if the account has no picture.
    /// </summary>
    public string? Picture { get; init; }
}
