using System;
using System.IO;

namespace Bravo.Desktop.Telemetry;

/// <summary>
/// The telemetry destination of the build, and its telemetry store.
/// </summary>
internal sealed record TelemetryOptions
{
    /// <summary>
    /// An instrumentation key of no Application Insights resource, for the connection string of a development
    /// build, which sends only to the endpoint given with <c>--dev-telemetry-endpoint</c>.
    /// </summary>
    internal const string DevelopmentInstrumentationKey = "00000000-0000-0000-0000-000000000000";

    private const string StorageFolderName = "Telemetry";

    /// <summary>
    /// The Application Insights connection string, or <see langword="null"/> for a build that sends no telemetry.
    /// </summary>
    public string? ConnectionString { get; init; }

    /// <summary>
    /// The ingestion endpoint in <see cref="ConnectionString"/>, or <see langword="null"/> for a build that sends
    /// no telemetry.
    /// </summary>
    /// <remarks>
    /// It is the only server outside the computer that the web UI calls.
    /// </remarks>
    public Uri? IngestionEndpoint => GetIngestionEndpoint(ConnectionString);

    /// <summary>
    /// The telemetry store: the <c>Telemetry</c> folder in the data folder, where the SDK saves the items that it
    /// could not send.
    /// </summary>
    public required string StorageFolder { get; init; }

    /// <summary>
    /// A release build sends to <see cref="ReleaseTelemetry.ConnectionString"/>.
    /// </summary>
    /// <remarks>
    /// A development build sends only to <paramref name="developmentEndpoint"/>, the origin given with
    /// <c>--dev-telemetry-endpoint</c>, such as <c>http://127.0.0.1:8097</c>, and sends nothing when it is
    /// <see langword="null"/>: a development build never sends to the Application Insights resource of the releases.
    /// </remarks>
    public static TelemetryOptions For(BuildIdentity identity, DataFolder dataFolder, string? developmentEndpoint)
    {
        var connectionString = identity.IsDevelopmentBuild
            ? developmentEndpoint is null
                ? null
                : $"InstrumentationKey={DevelopmentInstrumentationKey};IngestionEndpoint={developmentEndpoint}"
            : ReleaseTelemetry.ConnectionString;

        return new TelemetryOptions
        {
            ConnectionString = connectionString,
            StorageFolder = Path.Combine(dataFolder.Path, StorageFolderName),
        };
    }

    private static Uri? GetIngestionEndpoint(string? connectionString)
    {
        if (connectionString is null)
        {
            return null;
        }

        foreach (var field in connectionString.Split(';'))
        {
            var pair = field.Split('=', 2);
            if (pair.Length == 2 && pair[0].Trim().Equals("IngestionEndpoint", StringComparison.OrdinalIgnoreCase))
            {
                return new Uri(pair[1].Trim());
            }
        }

        return null;
    }
}
