namespace Bravo.Platform.Windows.PowerBIDesktop.Interop;

/// <summary>
/// A process in a snapshot of the processes of the computer.
/// </summary>
/// <param name="ProcessId">The ID of the process.</param>
/// <param name="ParentProcessId">
/// The ID of the process that created it. Windows records it when the process is created and never updates it:
/// after the parent has exited, the ID can belong to an unrelated process.
/// </param>
/// <param name="ImageName">The file name of the executable, such as <c>PBIDesktop.exe</c>.</param>
internal readonly record struct ProcessEntry(int ProcessId, int ParentProcessId, string ImageName);
