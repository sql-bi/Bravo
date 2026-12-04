using System;
using Bravo.Core.PowerBI.Service;

namespace Bravo.Platform.Windows.PowerBI.Tabular;

/// <summary>
/// What the Analysis Services client library needs to connect to a model's engine and find its database, as
/// resolved from a session target.
/// </summary>
internal sealed record TabularConnection
{
    /// <summary>
    /// The server name, such as <c>localhost:51000</c> or <c>powerbi://host/v1.0/myorg/workspace</c>.
    /// </summary>
    public required string DataSource { get; init; }

    /// <summary>
    /// The ID of the model's database, or <see langword="null"/> to find the database by name only.
    /// </summary>
    public string? DatabaseId { get; init; }

    public required string DatabaseName { get; init; }

    /// <summary>
    /// The credential whose access token authenticates the connection, or <see langword="null"/> to connect with
    /// the user's Windows identity.
    /// </summary>
    public IServiceCredential? Credential { get; init; }

    public required TimeSpan ConnectTimeout { get; init; }
}
