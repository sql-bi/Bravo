using System;
using System.Collections.Generic;
using System.Threading;
using Bravo.Core.Activation;

namespace Bravo.Core.Tabular;

/// <summary>
/// Represents the servers and databases that activations specified while the application runs.
/// </summary>
/// <remarks>
/// Power BI Desktop specifies a report's server and database when it starts the application as an external
/// tool. For a report with a live connection, the server is the one that the report is connected to. For a server name
/// that comes from a request, the host connects to a server that isn't the Analysis Services instance of a running
/// Power BI Desktop only if an activation specified it. Names are compared without regard to case. All members are
/// thread-safe.
/// </remarks>
public sealed class ActivatedServers
{
    private readonly Lock _lock = new();
    private readonly List<(string ServerName, string DatabaseName)> _servers = [];

    /// <summary>
    /// Adds the activation's server and database, if it specifies both, neither is empty, and its command line has no
    /// errors.
    /// </summary>
    public void Add(AppActivationArguments arguments)
    {
        ArgumentNullException.ThrowIfNull(arguments);

        // The web UI opens no model for an activation whose command line has errors.
        if (arguments.ServerName is not { Length: > 0 } serverName
            || arguments.DatabaseName is not { Length: > 0 } databaseName
            || !arguments.CommandLineErrors.IsDefaultOrEmpty)
        {
            return;
        }

        lock (_lock)
        {
            _servers.Add((serverName, databaseName));
        }
    }

    /// <summary>
    /// Determines whether an activation specified the server with the database.
    /// </summary>
    public bool Contains(string serverName, string databaseName)
    {
        ArgumentNullException.ThrowIfNull(serverName);
        ArgumentNullException.ThrowIfNull(databaseName);

        lock (_lock)
        {
            return _servers.Exists(server => string.Equals(server.ServerName, serverName, StringComparison.OrdinalIgnoreCase)
                && string.Equals(server.DatabaseName, databaseName, StringComparison.OrdinalIgnoreCase));
        }
    }
}
