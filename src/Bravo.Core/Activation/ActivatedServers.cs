using System;
using System.Collections.Generic;
using System.Threading;

namespace Bravo.Core.Activation;

/// <summary>
/// The Analysis Services servers, each with its databases, that the activation requests of this run of the
/// application named.
/// </summary>
/// <remarks>
/// Power BI Desktop names the server and the database of a report when it starts the application as an external
/// tool. The host connects to a server that is not a local engine of Power BI Desktop only if an activation
/// request named it. The names are compared without regard to case. All members are thread-safe.
/// </remarks>
public sealed class ActivatedServers
{
    private readonly Lock _gate = new();
    private readonly Dictionary<string, HashSet<string>> _databasesByServer = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Records the server and the database of <paramref name="request"/>, if it has both and its command line
    /// had no errors.
    /// </summary>
    public void Add(ActivationRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);

        // The web UI opens no report for a request whose command line had errors, so the host has no reason to
        // connect to its server.
        if (request.ServerName is not { } serverName || request.DatabaseName is not { } databaseName || !request.CommandLineErrors.IsEmpty)
        {
            return;
        }

        lock (_gate)
        {
            if (!_databasesByServer.TryGetValue(serverName, out var databases))
            {
                databases = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                _databasesByServer.Add(serverName, databases);
            }

            databases.Add(databaseName);
        }
    }

    public bool Contains(string serverName, string databaseName)
    {
        ArgumentNullException.ThrowIfNull(serverName);
        ArgumentNullException.ThrowIfNull(databaseName);

        lock (_gate)
        {
            return _databasesByServer.TryGetValue(serverName, out var databases) && databases.Contains(databaseName);
        }
    }
}
