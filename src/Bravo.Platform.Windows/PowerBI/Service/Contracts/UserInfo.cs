using System.Text.Json.Serialization;

namespace Bravo.Platform.Windows.PowerBI.Service.Contracts;

/// <summary>
/// A user as the Power BI service describes one, such as the user who created a model.
/// </summary>
internal sealed record UserInfo
{
    [JsonPropertyName("givenName")]
    public string? GivenName { get; init; }

    [JsonPropertyName("familyName")]
    public string? FamilyName { get; init; }

    /// <summary>
    /// The given name and the family name, or <see langword="null"/> if the user has neither.
    /// </summary>
    public string? FullName
    {
        get
        {
            var name = $"{GivenName} {FamilyName}".Trim();

            return name.Length == 0 ? null : name;
        }
    }
}
