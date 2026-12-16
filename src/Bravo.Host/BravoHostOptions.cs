namespace Bravo.Host;

public sealed class BravoHostOptions
{
    /// <summary>
    /// The port the host listens on. The default, 0, lets the operating system choose a free port.
    /// </summary>
    public int Port { get; init; }
}
