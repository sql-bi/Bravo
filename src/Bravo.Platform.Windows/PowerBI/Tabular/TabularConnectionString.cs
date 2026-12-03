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
        // DbConnectionStringBuilder quotes a value that contains a separator: a data source such as
        // "server;Password=x", which can come from a command line, stays one value and adds no property.
        var builder = new DbConnectionStringBuilder
        {
            { "Data Source", dataSource },

            // The Windows identity of the user, which is also the default for a TCP connection. It is stated so
            // that the library never shows a sign-in window of its own.
            { "Integrated Security", "SSPI" },

            // Never omitted: without it the library waits without limit for an engine that accepts the TCP
            // connection and then does not answer.
            { "Connect Timeout", ((int)connectTimeout.TotalSeconds).ToString(CultureInfo.InvariantCulture) },
            { "Application Name", ApplicationName },
        };

        return builder.ConnectionString;
    }
}
