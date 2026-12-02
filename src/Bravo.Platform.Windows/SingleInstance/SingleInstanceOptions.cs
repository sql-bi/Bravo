using System;

namespace Bravo.Platform.Windows.SingleInstance;

/// <summary>
/// The size limit and the time-outs of the single-instance arbitration and of the hand-over.
/// </summary>
/// <remarks>
/// The owner and a second process use the same values.
/// </remarks>
public sealed record SingleInstanceOptions
{
    /// <summary>
    /// The largest payload that the owner accepts, in bytes.
    /// </summary>
    /// <remarks>
    /// The owner rejects a larger one without reading it.
    /// </remarks>
    public int MaxPayloadBytes { get; init; } = 1024 * 1024;

    /// <summary>
    /// How long one attempt waits to connect to the pipe of the owner.
    /// </summary>
    /// <remarks>
    /// If the owner ends during this wait, the second process notices it only when the wait is over, and then
    /// tries to acquire the ownership.
    /// </remarks>
    public TimeSpan ConnectTimeout { get; init; } = TimeSpan.FromSeconds(1);

    /// <summary>
    /// The time limit for sending a request and reading its reply, once the pipe is connected.
    /// </summary>
    public TimeSpan ExchangeTimeout { get; init; } = TimeSpan.FromSeconds(3);

    /// <summary>
    /// How long a second process keeps retrying before it gives up.
    /// </summary>
    /// <remarks>
    /// It must be longer than the time that the owner takes to shut down, so that a user who closes the
    /// application and starts it again at once gets a new instance, not an error. The host of the application
    /// stops within 5 seconds (<c>HostOptions.ShutdownTimeout</c>, set in <c>AddDesktopLifetime</c>).
    /// </remarks>
    public TimeSpan ArbitrationTimeout { get; init; } = TimeSpan.FromSeconds(10);

    /// <summary>
    /// How long a second process waits on the mutex between two attempts.
    /// </summary>
    public TimeSpan RetryInterval { get; init; } = TimeSpan.FromMilliseconds(100);
}
