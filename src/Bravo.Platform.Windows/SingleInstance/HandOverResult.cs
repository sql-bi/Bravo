namespace Bravo.Platform.Windows.SingleInstance;

internal enum HandOverStatus
{
    /// <summary>
    /// The owner replied: see <see cref="HandOverResult.Reply"/>.
    /// </summary>
    Answered,

    /// <summary>
    /// The client could not connect to the pipe of the owner within
    /// <see cref="SingleInstanceOptions.ConnectTimeout"/>.
    /// </summary>
    Unreachable,

    /// <summary>
    /// The pipe exists, and this process is not allowed to connect to it.
    /// </summary>
    AccessDenied,

    /// <summary>
    /// The client connected, and the owner did not reply within
    /// <see cref="SingleInstanceOptions.ExchangeTimeout"/>.
    /// </summary>
    NoAnswer,
}

internal readonly record struct HandOverResult(HandOverStatus Status, HandOverReply Reply = default)
{
    public bool IsAccepted => Status == HandOverStatus.Answered && Reply == HandOverReply.Accepted;

    /// <summary>
    /// Whether sending the same request again can succeed: the owner may be starting, busy or shutting down.
    /// </summary>
    public bool CanRetry
    {
        get
        {
            return Status switch
            {
                HandOverStatus.Unreachable or HandOverStatus.NoAnswer => true,
                HandOverStatus.Answered => Reply is HandOverReply.Busy or HandOverReply.ShuttingDown,
                _ => false,
            };
        }
    }
}
