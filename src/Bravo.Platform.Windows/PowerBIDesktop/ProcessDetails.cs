using System;

namespace Bravo.Platform.Windows.PowerBIDesktop;

/// <summary>
/// What the discovery knows about a process that can be Power BI Desktop or its Analysis Services engine.
/// </summary>
/// <param name="ProcessId">The ID of the process.</param>
/// <param name="ParentProcessId">The ID of the process that created it.</param>
/// <param name="Name">The file name of the executable without its extension, such as <c>PBIDesktop</c>.</param>
/// <param name="SessionId">
/// The Windows session of a Power BI Desktop process. <see langword="null"/> for an engine: the session of
/// its parent decides.
/// </param>
/// <param name="StartTime">
/// When the process started, in UTC, or <see langword="null"/> if the caller has no right to read it.
/// </param>
internal sealed record ProcessDetails(int ProcessId, int ParentProcessId, string Name, int? SessionId, DateTime? StartTime);
