namespace Bravo.Platform.Windows.SingleInstance;

// The numeric values are part of the protocol, and 0 is not a valid reply.
/// <summary>
/// The reply of the single-instance owner to a hand-over message: one byte on the pipe.
/// </summary>
public enum HandOverReply : byte
{
    Accepted = 1,

    /// <summary>
    /// The owner cannot accept the request now.
    /// </summary>
    /// <remarks>
    /// The second process sends it again.
    /// </remarks>
    Busy = 2,

    /// <summary>
    /// The owner is shutting down.
    /// </summary>
    /// <remarks>
    /// The second process retries until it acquires the ownership or
    /// <see cref="SingleInstanceOptions.ArbitrationTimeout"/> elapses.
    /// </remarks>
    ShuttingDown = 3,

    UnsupportedVersion = 4,

    PayloadTooLarge = 5,

    InvalidRequest = 6,
}
