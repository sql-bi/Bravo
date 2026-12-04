using System.Text.Json.Serialization;

namespace Bravo.Platform.Windows.PowerBI.Service.Contracts;

/// <summary>
/// The endorsement of a <see cref="SharedModel"/>.
/// </summary>
internal sealed record GalleryItem
{
    /// <summary>
    /// The service's number for the endorsement stage: 0 for none, 1 for promoted, 2 for certified.
    /// </summary>
    [JsonPropertyName("stage")]
    public int? Stage { get; init; }
}
