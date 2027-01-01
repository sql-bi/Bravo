using System;
using System.Data.Common;
using System.Security.Cryptography;
using System.Text;

namespace Bravo.Core.AnalysisServices.Servers;

/// <summary>
/// Represents a model on an Analysis Services server.
/// </summary>
internal sealed class AnalysisServicesModel(string id, string name, string connectionString)
{
    // It may contain a password, so never show it or log it.
    private readonly string _connectionString = connectionString;

    public string Id { get; } = id;

    /// <summary>
    /// Gets the name to display: that of the report or semantic model that the user opened or, if there's none, of the
    /// database.
    /// </summary>
    public string Name { get; } = name;

    /// <summary>
    /// Creates the model of a database. A server and database always get the same ID, so opening the same model again
    /// goes to the tab that already shows it.
    /// </summary>
    public static AnalysisServicesModel Create(string server, string database, string? reportName)
    {
        // Leave out Integrated Security. The Windows user is the default over TCP, and for a server in Azure the value
        // SSPI would prevent the library from asking for an account:
        // https://learn.microsoft.com/analysis-services/instances/connection-string-properties-analysis-services#authentication-and-security-properties
        var builder = new DbConnectionStringBuilder
        {
            ["Data Source"] = server,
            ["Initial Catalog"] = database,
        };

        return new AnalysisServicesModel(CreateId(server, database), reportName ?? database, builder.ConnectionString);
    }

    public string CreateConnectionString(string applicationName)
    {
        // The string can come from the Power BI service, so don't parse it. If it already has an application name, the
        // library uses the last one.
        return $"{_connectionString};Application Name={applicationName}";
    }

    private static string CreateId(string server, string database)
    {
        // Hash the names, because the page gets the ID and must not see the server. Neither name is case-sensitive.
        var name = $"{server}\n{database}".ToUpperInvariant();

        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(name)));
    }
}
