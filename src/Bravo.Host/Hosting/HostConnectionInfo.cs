namespace Bravo.Host.Hosting;

/// <summary>
/// The address of the API and the token it requires. The host writes these to standard output at startup so that the
/// process that launched it can connect.
/// </summary>
internal sealed record HostConnectionInfo(string Address, string Token);
