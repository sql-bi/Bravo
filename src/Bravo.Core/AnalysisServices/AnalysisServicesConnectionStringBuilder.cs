using System.Data.Common;

namespace Bravo.Core.AnalysisServices;

/// <summary>
/// Builds connection strings for the Analysis Services client libraries.
/// </summary>
internal sealed class AnalysisServicesConnectionStringBuilder : DbConnectionStringBuilder
{
    /// <summary>
    /// Gets or sets the access token that authenticates the user, or <see langword="null"/> to leave it out. Never show
    /// a connection string that contains one.
    /// </summary>
    public string? AccessToken
    {
        get;
        set
        {
            field = value;
            this["Integrated Security"] = value is null ? null : "ClaimsToken";
            this["Password"] = value;
        }
    }

    /// <summary>
    /// Gets or sets the name of the application, which appears in the engine's traces.
    /// </summary>
    public required string ApplicationName
    {
        get;
        set => this["Application Name"] = field = value;
    }

    /// <summary>
    /// Gets or sets the address of the server.
    /// </summary>
    public required string DataSource
    {
        get;
        set => this["Data Source"] = field = value;
    }

    /// <summary>
    /// Gets or sets the name of the database, or <see langword="null"/> to connect to the server without choosing one.
    /// </summary>
    public string? InitialCatalog
    {
        get;
        set => this["Initial Catalog"] = field = value;
    }
}
