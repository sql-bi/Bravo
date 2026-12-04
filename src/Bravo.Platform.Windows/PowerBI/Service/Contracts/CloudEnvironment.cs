using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Serialization;

namespace Bravo.Platform.Windows.PowerBI.Service.Contracts;

/// <summary>
/// A cloud in a <see cref="DiscoveryResponse"/>, with the services it runs and the applications registered in it.
/// </summary>
internal sealed record CloudEnvironment
{
    [JsonPropertyName("cloudName")]
    public string? CloudName { get; init; }

    [JsonPropertyName("services")]
    public IReadOnlyList<CloudEnvironmentService>? Services { get; init; }

    [JsonPropertyName("clients")]
    public IReadOnlyList<CloudEnvironmentClient>? Clients { get; init; }

    public CloudEnvironmentService? FindService(string name)
    {
        return Services?.FirstOrDefault(service => string.Equals(service.Name, name, StringComparison.OrdinalIgnoreCase));
    }

    public CloudEnvironmentClient? FindClient(string name)
    {
        return Clients?.FirstOrDefault(client => string.Equals(client.Name, name, StringComparison.OrdinalIgnoreCase));
    }
}
