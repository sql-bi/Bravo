using System;
using System.Data.Common;
using System.Globalization;

namespace Bravo.Platform.Windows.PowerBI.Tabular;

/// <summary>
/// The connection string of the Analysis Services client library for a server.
/// </summary>
/// <remarks>
/// The properties are those of
/// <see href="https://learn.microsoft.com/analysis-services/instances/connection-string-properties-analysis-services">Connection
/// string properties</see>.
/// </remarks>
internal static class TabularConnectionString
{
    // The name under which the engine lists the connection, as in a trace or in DISCOVER_SESSIONS.
    private const string ApplicationName = "Bravo";

    /// <param name="dataSource">The server name, such as <c>localhost:51000</c>.</param>
    /// <param name="connectTimeout">
    /// How long the library waits for the engine to answer while it connects. It does not limit the TCP
    /// connection attempt itself, which Windows ends: a loopback port that nothing listens on refuses after
    /// about two seconds for each address of the name.
    /// </param>
    public static string Create(string dataSource, TimeSpan connectTimeout)
    {
        return Create(dataSource, connectTimeout, tokenConnectionCatalog: null);
    }

    /// <summary>
    /// Returns the connection string for <paramref name="connection"/>: with the user's Windows identity, or
    /// with no identity for a connection that authenticates with an access token.
    /// </summary>
    public static string Create(TabularConnection connection)
    {
        // A connection with an access token goes to a server that hosts many databases, so it names its own.
        var tokenConnectionCatalog = connection.Credential is null ? null : connection.DatabaseName;

        return Create(connection.DataSource, connection.ConnectTimeout, tokenConnectionCatalog);
    }

    private static string Create(string dataSource, TimeSpan connectTimeout, string? tokenConnectionCatalog)
    {
        // DbConnectionStringBuilder quotes a value that contains a separator: a data source such as
        // "server;Password=x", which can come from a command line, stays one value and adds no property.
        var builder = new DbConnectionStringBuilder { { "Data Source", dataSource } };

        if (tokenConnectionCatalog is null)
        {
            // The Windows identity of the user, which is also the default for a TCP connection. It is stated so
            // that the library never shows a sign-in window of its own.
            builder.Add("Integrated Security", "SSPI");
        }

        // Never omitted: without it the library waits without limit for an engine that accepts the TCP
        // connection and then does not answer.
        builder.Add("Connect Timeout", ((int)connectTimeout.TotalSeconds).ToString(CultureInfo.InvariantCulture));
        builder.Add("Application Name", ApplicationName);

        if (tokenConnectionCatalog is not null)
        {
            // The access token is set on the connection (TabularAccessToken), so this string contains no
            // secret, and a library message that echoes the string leaks none.
            builder.Add("Initial Catalog", tokenConnectionCatalog);
        }

        return builder.ConnectionString;
    }
}
