using System;

namespace Bravo.Platform.Windows.SingleInstance;

/// <summary>
/// Handles the payload that a second process delivered to the single-instance owner.
/// </summary>
public interface IHandOverReceiver
{
    /// <summary>
    /// Processes <paramref name="payload"/> and returns the reply that the listener sends to the second process.
    /// </summary>
    HandOverReply Receive(ReadOnlyMemory<byte> payload);
}
