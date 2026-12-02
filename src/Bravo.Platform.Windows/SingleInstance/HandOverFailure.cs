namespace Bravo.Platform.Windows.SingleInstance;

/// <summary>
/// The reason why a second process could not deliver its request to the single-instance owner.
/// </summary>
public enum HandOverFailure
{
    /// <summary>
    /// The mutex or the pipe of the owner denied access to this process, as when one of the two processes runs
    /// elevated and the other does not.
    /// </summary>
    AccessDenied,

    /// <summary>
    /// The owner did not accept the request within <see cref="SingleInstanceOptions.ArbitrationTimeout"/>: its
    /// pipe could not be reached, it did not reply, or it kept replying <see cref="HandOverReply.Busy"/> or
    /// <see cref="HandOverReply.ShuttingDown"/>.
    /// </summary>
    NotResponding,

    /// <summary>
    /// The owner rejected the request.
    /// </summary>
    /// <remarks>
    /// An owner of another version of the application rejects a protocol version that it does not support.
    /// </remarks>
    Refused,
}
