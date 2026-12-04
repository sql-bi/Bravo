using System;
using System.Data.Common;

namespace Bravo.Platform.Windows.PowerBI.Service;

/// <summary>
/// The server and database from the connection string that the Power BI service stores for a semantic model with
/// a live connection to an external Analysis Services server.
/// </summary>
/// <param name="ServerName">The connection string's <c>Data Source</c>, or <see langword="null"/>.</param>
/// <param name="DatabaseName">The connection string's <c>Initial Catalog</c>, or <see langword="null"/>.</param>
internal readonly record struct OnPremisesConnectionString(string? ServerName, string? DatabaseName)
{
    /// <summary>
    /// Whether the server is an Azure Analysis Services server, which requires its own access token instead of
    /// the user's Windows identity.
    /// </summary>
    public bool IsAzureAnalysisServices
    {
        get
        {
            // "link://" is the scheme of an Azure Analysis Services server alias:
            // https://learn.microsoft.com/analysis-services/azure-analysis-services/analysis-services-server-alias
            return ServerName is { } name
                && (name.StartsWith("asazure://", StringComparison.OrdinalIgnoreCase)
                    || name.StartsWith("link://", StringComparison.OrdinalIgnoreCase));
        }
    }

    /// <summary>
    /// Parses the server and database from <paramref name="connectionString"/> and ignores every other property.
    /// </summary>
    /// <remarks>
    /// The host builds a tabular session's connection string itself. Nothing else that the service stores, such
    /// as credentials, ends up in it.
    /// </remarks>
    public static OnPremisesConnectionString Parse(string connectionString)
    {
        var builder = new DbConnectionStringBuilder();
        try
        {
            builder.ConnectionString = connectionString;
        }
        catch (ArgumentException)
        {
            // Not a connection string, so the model has no server that the host can connect to.
            return default;
        }

        return new OnPremisesConnectionString(GetValue(builder, "Data Source"), GetValue(builder, "Initial Catalog"));
    }

    private static string? GetValue(DbConnectionStringBuilder builder, string keyword)
    {
        return builder.TryGetValue(keyword, out var value) && value is string { Length: > 0 } text ? text.Trim() : null;
    }
}
