using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace Bravo.Platform.Windows.PowerBI.Service.Contracts;

/// <summary>
/// The response to an environment discovery request: the clouds that an email address can sign in to.
/// </summary>
internal sealed record DiscoveryResponse
{
    [JsonPropertyName("environments")]
    public IReadOnlyList<CloudEnvironment>? Environments { get; init; }
}
