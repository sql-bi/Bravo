using System;
using System.Buffers.Binary;

namespace Bravo.Platform.Windows.SingleInstance;

/// <summary>
/// The hand-over message that a second process writes to the pipe: the protocol version and the payload length,
/// each a little-endian 32-bit integer, followed by the payload.
/// </summary>
internal static class HandOverFrame
{
    // Increment the version when the payload or the replies change in a way that the other process, which can
    // be another version of the application, would misread. The 8-byte header must stay the same in every
    // version: the owner reads it before it knows the version of the sender. A sender treats every reply other
    // than Accepted, Busy and ShuttingDown as a rejection.
    public const int Version = 1;

    public const int HeaderLength = 2 * sizeof(int);

    public static byte[] Create(int version, ReadOnlySpan<byte> payload)
    {
        var frame = new byte[HeaderLength + payload.Length];
        BinaryPrimitives.WriteInt32LittleEndian(frame, version);
        BinaryPrimitives.WriteInt32LittleEndian(frame.AsSpan(sizeof(int)), payload.Length);
        payload.CopyTo(frame.AsSpan(HeaderLength));
        return frame;
    }

    public static (int Version, int PayloadLength) ReadHeader(ReadOnlySpan<byte> header)
    {
        var version = BinaryPrimitives.ReadInt32LittleEndian(header);
        var payloadLength = BinaryPrimitives.ReadInt32LittleEndian(header[sizeof(int)..]);
        return (version, payloadLength);
    }
}
