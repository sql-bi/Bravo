using System.Net;

namespace Bravo.Platform.Windows.PowerBIDesktop.Interop;

/// <summary>
/// A TCP endpoint on which a process listens for connections.
/// </summary>
internal readonly record struct TcpListenerEntry(int ProcessId, IPAddress Address, int Port);
