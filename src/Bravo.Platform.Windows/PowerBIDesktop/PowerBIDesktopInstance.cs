using System.Collections.Immutable;
using System.ComponentModel;

namespace Bravo.Platform.Windows.PowerBIDesktop;

// Independent component (AGENTS.md, Code): this folder depends on the .NET base class library and on the CsWin32
// declarations of NativeMethods.txt, and on no type of the application.
/// <summary>
/// A running instance of Power BI Desktop: a <c>PBIDesktop</c> process of the Windows session of the caller,
/// with the report that it has open and the local Analysis Services engine that holds its model.
/// </summary>
public sealed record PowerBIDesktopInstance
{
    /// <summary>
    /// The ID of the <c>PBIDesktop</c> process.
    /// </summary>
    public required int ProcessId { get; init; }

    /// <summary>
    /// The name of the open report, read from the title of the main window, or <see langword="null"/> while the
    /// instance has no main window with a title, as when it starts.
    /// </summary>
    public string? ReportName { get; init; }

    /// <summary>
    /// The ID of the <c>msmdsrv</c> process that the instance started, its Analysis Services engine.
    /// </summary>
    /// <remarks>
    /// <see langword="null"/> if the instance has no engine, as while it starts, or has more than one. An
    /// instance whose report has a live connection has an engine, which holds no database.
    /// </remarks>
    public int? EngineProcessId { get; init; }

    /// <summary>
    /// The TCP port on which the engine listens on the loopback address: a client connects to
    /// <c>localhost:&lt;port&gt;</c>.
    /// </summary>
    /// <remarks>
    /// <see langword="null"/> if the instance has no engine, or the engine does not listen yet.
    /// </remarks>
    public int? Port { get; init; }

    /// <summary>
    /// Finds the instances of Power BI Desktop that are running in the Windows session of the caller.
    /// </summary>
    /// <remarks>
    /// The result is a snapshot: call again to see an instance that started, or a report that changed.
    /// </remarks>
    /// <exception cref="Win32Exception">Windows could not list the processes or the TCP listeners.</exception>
    public static ImmutableArray<PowerBIDesktopInstance> GetInstances()
    {
        return PowerBIDesktopInstanceDiscovery.Discover();
    }
}
