using System;
using System.Collections.Immutable;
using System.Net;
using Bravo.Core.PowerBI.Desktop;
using Bravo.Platform.Windows.PowerBI.Tabular;
using Microsoft.AnalysisServices.Tabular;
using CompatibilityMode = Microsoft.AnalysisServices.CompatibilityMode;

namespace Bravo.Platform.Windows.PowerBI.Desktop;

/// <summary>
/// What a connection to the local Analysis Services engine of a Power BI Desktop instance found:
/// <see cref="DatabaseName"/> has a value only when <see cref="ConnectionMode"/> is
/// <see cref="DesktopReportConnectionMode.Supported"/>.
/// </summary>
internal readonly record struct DesktopEngineState(DesktopReportConnectionMode ConnectionMode, string? DatabaseName);

/// <summary>
/// Connects to the local Analysis Services engine of a Power BI Desktop instance to read what the list of the
/// reports says about it.
/// </summary>
internal static class DesktopEngineProbe
{
    // The engine is on the loopback address and answers within milliseconds. One second, as in 1.0.x: a longer
    // time-out delays the list of all the reports for as long as one engine does not answer.
    private static readonly TimeSpan s_connectTimeout = TimeSpan.FromSeconds(1);

    /// <summary>
    /// Connects to the engine that listens on <paramref name="port"/> of the loopback address
    /// <paramref name="address"/>, reads its compatibility mode and its databases, and disconnects.
    /// </summary>
    /// <remarks>
    /// It throws the exception of the Analysis Services client library when the connection fails.
    /// </remarks>
    public static DesktopEngineState Probe(int port, IPAddress? address)
    {
        var dataSource = DesktopReportDataSource.ForEngineEndpoint(port, address);
        var connectionString = TabularConnectionString.Create(dataSource, s_connectTimeout);

        using var server = new Server();
        server.Connect(connectionString);

        var databaseNames = ImmutableArray.CreateBuilder<string>();
        foreach (Database database in server.Databases)
        {
            databaseNames.Add(database.Name);
        }

        return Classify(server.CompatibilityMode, databaseNames.ToImmutable());
    }

    internal static DesktopEngineState Classify(CompatibilityMode compatibilityMode, ImmutableArray<string> databaseNames)
    {
        if (compatibilityMode != CompatibilityMode.PowerBI)
        {
            return new DesktopEngineState(DesktopReportConnectionMode.UnsupportedAnalysisServicesCompatibilityMode, null);
        }

        // The engine of a report holds the one database of its model. The application names a model by its
        // database, so it does not choose among several.
        return databaseNames.Length switch
        {
            0 => new DesktopEngineState(DesktopReportConnectionMode.UnsupportedDatabaseCollectionEmpty, null),
            1 => new DesktopEngineState(DesktopReportConnectionMode.Supported, databaseNames[0]),
            _ => new DesktopEngineState(DesktopReportConnectionMode.UnsupportedDatabaseCollectionUnexpectedCount, null),
        };
    }
}
