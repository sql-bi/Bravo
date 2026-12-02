using System;
using System.IO;
using System.IO.Pipes;
using System.Threading;
using System.Threading.Tasks;
using Bravo.Platform.Windows.Interop;

namespace Bravo.Platform.Windows.SingleInstance;

/// <summary>
/// The pipe client of a second process: sends its request to the single-instance owner and reads the reply.
/// </summary>
internal sealed class HandOverClient(InstanceNames names, SingleInstanceOptions options, TimeProvider timeProvider)
{
    private readonly string _pipeName = names.PipeName;
    private readonly SingleInstanceOptions _options = options;
    private readonly TimeProvider _timeProvider = timeProvider;

    public Task<HandOverResult> SendAsync(ReadOnlyMemory<byte> payload)
    {
        return SendAsync(HandOverFrame.Version, payload);
    }

    internal async Task<HandOverResult> SendAsync(int version, ReadOnlyMemory<byte> payload)
    {
        const PipeOptions Options = PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly;

        var pipe = new NamedPipeClientStream(".", _pipeName, PipeDirection.InOut, Options);
        await using (pipe.ConfigureAwait(false))
        {
            try
            {
                await pipe.ConnectAsync(_options.ConnectTimeout, CancellationToken.None).ConfigureAwait(false);
            }
            catch (UnauthorizedAccessException)
            {
                // CurrentUserOnly verifies the user account and the elevation level of the pipe server. The usual
                // cause is an owner that runs elevated while this process does not, or the reverse.
                return new HandOverResult(HandOverStatus.AccessDenied);
            }
            catch (Exception exception) when (exception is TimeoutException or IOException)
            {
                return new HandOverResult(HandOverStatus.Unreachable);
            }

            AllowOwnerToTakeTheForeground(pipe);

            var frame = HandOverFrame.Create(version, payload.Span);
            return await ExchangeAsync(pipe, frame).ConfigureAwait(false);
        }
    }

    private async Task<HandOverResult> ExchangeAsync(Stream pipe, byte[] frame)
    {
        using var timeout = new CancellationTokenSource(_options.ExchangeTimeout, _timeProvider);
        try
        {
            await pipe.WriteAsync(frame, timeout.Token).ConfigureAwait(false);

            var reply = new byte[1];
            await pipe.ReadExactlyAsync(reply, timeout.Token).ConfigureAwait(false);

            return new HandOverResult(HandOverStatus.Answered, (HandOverReply)reply[0]);
        }
        catch (Exception exception) when (exception is IOException or OperationCanceledException)
        {
            return new HandOverResult(HandOverStatus.NoAnswer);
        }
    }

    private static void AllowOwnerToTakeTheForeground(NamedPipeClientStream pipe)
    {
        // Windows restricts which processes can call SetForegroundWindow. A process that the user has just started
        // usually can, and AllowSetForegroundWindow passes that right to the owner. Without it, Windows only
        // flashes the taskbar button of the owner's window.
        // https://learn.microsoft.com/windows/win32/api/winuser/nf-winuser-setforegroundwindow#remarks
        if (NamedPipeInterop.TryGetServerProcessId(pipe.SafePipeHandle, out var ownerProcessId))
        {
            _ = ForegroundInterop.TryAllowSetForeground(ownerProcessId);
        }
    }
}
