using System;
using System.Collections.Immutable;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using Bravo.Core.Activation;
using Bravo.Core.Errors;
using Bravo.Core.PowerBI.Desktop;
using Bravo.Platform.Windows.PowerBIDesktop;

namespace Bravo.Platform.Windows.PowerBI.Desktop;

/// <summary>
/// The <c>Data Source</c> of the connection to the model of a report of Power BI Desktop: the server name that
/// the Analysis Services client library connects to.
/// </summary>
internal static class DesktopReportDataSource
{
    private const string LocalEnginePrefix = "localhost:";

    // The servers of the Power BI service and of Azure Analysis Services, which Power BI Desktop names for a
    // report with a live connection to one of them. The web UI has the same list and, for an activation with
    // such a server, opens a semantic model instead of a report (HostEvents.ServiceSchemes in
    // web/controllers/host-events.ts).
    private static readonly ImmutableArray<string> s_serviceSchemes = ["powerbi://", "pbiazure://", "asazure://"];

    /// <summary>
    /// Returns the server name of the local Analysis Services engine that listens on <paramref name="port"/>.
    /// </summary>
    public static string ForEnginePort(int port)
    {
        // "localhost" resolves to 127.0.0.1 and ::1, on which the engine listens. Power BI Desktop passes the same
        // form to an external tool.
        return string.Create(CultureInfo.InvariantCulture, $"{LocalEnginePrefix}{port}");
    }

    /// <summary>
    /// Returns the data source of a connection to the local engine that listens on <paramref name="port"/> of
    /// <paramref name="address"/>: the address with the port when the address is an IPv4 one, otherwise the
    /// server name of <see cref="ForEnginePort"/>.
    /// </summary>
    public static string ForEngineEndpoint(int port, IPAddress? address)
    {
        // The name localhost resolves to ::1 before 127.0.0.1. Where an engine listens on 127.0.0.1 alone,
        // Windows takes about two seconds to refuse ::1, and the Analysis Services client library counts them
        // in its connect time-out, which the connection to 127.0.0.1 can then exceed. An engine that listens on
        // ::1 is reached by the name without that wait.
        if (address is { AddressFamily: AddressFamily.InterNetwork })
        {
            return string.Create(CultureInfo.InvariantCulture, $"{address}:{port}");
        }

        return ForEnginePort(port);
    }

    /// <summary>
    /// Returns the data source for <paramref name="target"/>, if the host connects to its server.
    /// <paramref name="findInstances"/> returns the instances of Power BI Desktop that are running now. It is
    /// called only for the server name of a local engine.
    /// </summary>
    /// <exception cref="BravoException">
    /// <see cref="ErrorCode.ModelConnectionFailed"/>: the server name is of a local engine that no instance of
    /// Power BI Desktop has now, and that no activation named.
    /// <see cref="ErrorCode.ModelServerNotAllowed"/>: the host does not connect to the server.
    /// </exception>
    public static string Resolve(
        DesktopReportTarget target,
        ActivatedServers activatedServers,
        Func<ImmutableArray<PowerBIDesktopInstance>> findInstances)
    {
        // The server name comes from a request to the API, and the connection is made with the Windows identity
        // of the user. So the host connects only to a server that it knows from another source: an engine that
        // Power BI Desktop runs on this computer now, or a server that Power BI Desktop named when it started the
        // application as an external tool.
        var isLocalEngineName = target.ServerName.StartsWith(LocalEnginePrefix, StringComparison.OrdinalIgnoreCase);
        if (isLocalEngineName)
        {
            foreach (var instance in findInstances())
            {
                if (instance.Port is not { } port)
                {
                    continue;
                }

                // The name of the request is compared with the name of each engine, and the data source is
                // written from the engine: no text of the request becomes part of the connection string.
                if (string.Equals(target.ServerName, ForEnginePort(port), StringComparison.OrdinalIgnoreCase))
                {
                    return ForEngineEndpoint(port, instance.Address);
                }
            }
        }

        // The local engine of a report with a live connection holds no model: Power BI Desktop names the remote
        // server that the report is connected to. A server of the Power BI service or of Azure Analysis Services
        // is refused all the same: a connection to it needs an access token of a signed-in user, which this
        // target does not carry.
        if (activatedServers.Contains(target.ServerName, target.DatabaseName) && !IsServiceServer(target.ServerName))
        {
            return target.ServerName;
        }

        // Neither message repeats the server name: the web UI shows the message, and the name is a text of the
        // request.
        if (isLocalEngineName)
        {
            // Not a refusal: the web UI asks for the model of a report of its list, and Power BI Desktop ends
            // the engine when the report is closed. The host makes no connection attempt to say so, because
            // nothing that it knows listens on that port.
            throw new BravoException(
                ErrorCode.ModelConnectionFailed,
                "No instance of Power BI Desktop has an Analysis Services engine with the requested server name: "
                + "its report may have been closed.");
        }

        throw new BravoException(
            ErrorCode.ModelServerNotAllowed,
            "The server is not a local engine of Power BI Desktop, and Power BI Desktop did not name it when it "
            + "started the application.");
    }

    private static bool IsServiceServer(string serverName)
    {
        return s_serviceSchemes.Any(scheme => serverName.StartsWith(scheme, StringComparison.OrdinalIgnoreCase));
    }
}
