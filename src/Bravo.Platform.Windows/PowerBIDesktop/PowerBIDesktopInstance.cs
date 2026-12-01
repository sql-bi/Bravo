using System.Collections.Immutable;
using System.ComponentModel;

namespace Bravo.Platform.Windows.PowerBIDesktop;

// This folder is an independent component: it uses only the .NET base class library and the Win32 declarations
// that CsWin32 generates from NativeMethods.txt, and no type of the application. Another tool can take the
// folder as it is, with those declarations.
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
    /// The name of the open report, read from the title of the main window. <see langword="null"/> while the
    /// instance has no main window with a title, as when it starts.
    /// </summary>
    public string? ReportName { get; init; }

    /// <summary>
    /// The ID of the <c>msmdsrv</c> process that the instance started, its Analysis Services engine.
    /// <see langword="null"/> if the instance has no engine, as while it starts or when its report has no local
    /// model, or has more than one.
    /// </summary>
    public int? EngineProcessId { get; init; }

    /// <summary>
    /// The TCP port on which the engine listens on the loopback address: a client connects to
    /// <c>localhost:&lt;port&gt;</c>. <see langword="null"/> if the instance has no engine, or the engine does not
    /// listen yet.
    /// </summary>
    public int? Port { get; init; }

    /// <summary>
    /// Finds the instances of Power BI Desktop that are running in the Windows session of the caller. The
    /// result is a snapshot: call again to see an instance that started, or a report that changed.
    /// </summary>
    /// <exception cref="Win32Exception">Windows could not list the processes or the TCP listeners.</exception>
    public static ImmutableArray<PowerBIDesktopInstance> GetInstances()
    {
        return PowerBIDesktopInstanceDiscovery.Discover();
    }
}
