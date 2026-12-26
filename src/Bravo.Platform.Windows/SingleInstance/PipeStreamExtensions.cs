using System;
using System.IO;
using System.IO.Pipes;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace Bravo.Platform.Windows.SingleInstance;

/// <summary>
/// Reads and writes the messages between two instances: the command-line arguments, as a JSON array of strings, and a
/// one-byte reply. Never change this format, because the instances can be different versions.
/// </summary>
internal static class PipeStreamExtensions
{
    private const int MaxArgumentsLength = 64 * 1024;
    private const byte Reply = 1;

    public static async Task<string[]> ReadArgumentsAsync(this PipeStream pipe, CancellationToken cancellationToken)
    {
        var buffer = new byte[MaxArgumentsLength];
        var length = await pipe.ReadAsync(buffer, cancellationToken);
        var args = pipe.IsMessageComplete ? ParseArguments(buffer.AsSpan(0, length)) : null;

        // This text ends up in the log, so don't quote the message.
        return args ?? throw new InvalidDataException(
            $"The message isn't a list of arguments. Length: {length} bytes. Complete: {pipe.IsMessageComplete}.");
    }

    public static async Task<bool> ReadReplyAsync(this PipeStream pipe, CancellationToken cancellationToken)
    {
        var buffer = new byte[1];
        var length = await pipe.ReadAsync(buffer, cancellationToken);

        return length == 1 && buffer[0] == Reply;
    }

    public static ValueTask WriteArgumentsAsync(
        this PipeStream pipe,
        string[] args,
        CancellationToken cancellationToken)
    {
        return pipe.WriteAsync(JsonSerializer.SerializeToUtf8Bytes(args), cancellationToken);
    }

    public static ValueTask WriteReplyAsync(this PipeStream pipe, CancellationToken cancellationToken)
    {
        return pipe.WriteAsync(new[] { Reply }, cancellationToken);
    }

    private static string[]? ParseArguments(ReadOnlySpan<byte> message)
    {
        try
        {
            var args = JsonSerializer.Deserialize<string[]>(message);
            // The serializer allows null items in a string[].
            var isValid = args is not null && Array.TrueForAll(args, arg => arg is not null);

            return isValid ? args : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
