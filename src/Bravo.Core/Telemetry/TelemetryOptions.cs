using System;

namespace Bravo.Core.Telemetry;

/// <summary>
/// Options for the application's telemetry.
/// </summary>
public sealed class TelemetryOptions
{
    /// <summary>
    /// An instrumentation key that belongs to no Application Insights resource. A development build uses it in
    /// the connection string for the endpoint that <c>--dev-telemetry-endpoint</c> specifies.
    /// </summary>
    public const string DevelopmentInstrumentationKey = "00000000-0000-0000-0000-000000000000";

    /// <summary>
    /// Gets or sets the Application Insights connection string. The default is <see langword="null"/>, which
    /// means that the application sends no telemetry.
    /// </summary>
    public string? ConnectionString { get; set; }

    /// <summary>
    /// Gets or sets the directory where telemetry that couldn't be sent is stored until it can be sent.
    /// </summary>
    public string StorageDirectory { get; set; } = string.Empty;

    /// <summary>
    /// Creates the connection string that a development build uses to send telemetry to the specified endpoint.
    /// </summary>
    /// <param name="ingestionEndpoint">The endpoint origin, such as <c>http://127.0.0.1:8097</c>.</param>
    public static string CreateDevelopmentConnectionString(string ingestionEndpoint)
    {
        ArgumentException.ThrowIfNullOrEmpty(ingestionEndpoint);

        return $"InstrumentationKey={DevelopmentInstrumentationKey};IngestionEndpoint={ingestionEndpoint}";
    }
}
