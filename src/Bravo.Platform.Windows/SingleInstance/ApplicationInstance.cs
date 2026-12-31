using System;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.IO.Pipes;
using System.Security.Principal;
using System.Threading;
using System.Threading.Tasks;
using Bravo.Core;
using Bravo.Core.Threading;
using Microsoft.Extensions.Logging;
using Windows.Win32;

namespace Bravo.Platform.Windows.SingleInstance;

/// <summary>
/// Represents an instance of an application that each user can run only once per Windows session. The current instance
/// holds a named pipe. Later instances send it their command-line arguments and exit.
/// </summary>
internal partial class ApplicationInstance(string applicationId) : IDisposable
{
    private static readonly TimeSpan s_clientTimeout = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan s_retryInterval = TimeSpan.FromMilliseconds(100);

    private readonly string _pipeName = GetPipeName(applicationId);
    private Task? _connection;
    private NamedPipeServerStream? _pipe;

    [MemberNotNullWhen(true, nameof(_connection), nameof(_pipe))]
    public bool IsCurrent => _pipe is not null;

    public void Dispose()
    {
        _pipe?.Dispose();
    }

    /// <summary>
    /// Makes this the current instance or, if there's already one, sends it the arguments. If that instance is closing,
    /// waits for it to exit and takes its place.
    /// </summary>
    /// <returns>A successful result in either case, or an error if the current instance can't be reached.
    /// <see cref="IsCurrent"/> tells the two cases apart.</returns>
    public async Task<Result> RegisterOrRedirectAsync(string[] args, TimeSpan timeout)
    {
        using var cancellation = new CancellationTokenSource(timeout);
        try
        {
            while (!TryRegister() && !await TryRedirectAsync(args, cancellation.Token))
            {
                await Task.Delay(s_retryInterval, cancellation.Token);
            }

            return Result.Success;
        }
        catch (OperationCanceledException)
        {
            return ApplicationInstanceErrors.NotResponding;
        }
        catch (UnauthorizedAccessException exception)
        {
            return ApplicationInstanceErrors.AccessDenied(exception);
        }
    }

    /// <summary>
    /// Receives the arguments of later instances until the token is canceled. Call this method on the UI thread, so
    /// that an instance whose window is frozen doesn't answer. The callback also gets the process ID of the later
    /// instance, which waits for the callback to end before it exits.
    /// </summary>
    public async Task ListenAsync(
        Action<string[], int> onRedirected,
        ILogger logger,
        CancellationToken cancellationToken)
    {
        if (!IsCurrent)
        {
            throw new InvalidOperationException("Only the current instance can listen.");
        }

        try
        {
            while (true)
            {
                await _connection.WaitAsync(cancellationToken);
                await HandleClientAsync(_pipe, onRedirected, logger, cancellationToken);

                // Don't create a new pipe: another process could take the name in between.
                _pipe.Disconnect();
                _connection = _pipe.WaitForConnectionAsync(CancellationToken.None);
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // Don't disconnect a client that is still waiting. It takes over as soon as this instance exits.
        }
    }

    private static int GetClientProcessId(NamedPipeServerStream pipe)
    {
        // If the client has already left, the process ID is 0, which no instance has.
        PInvoke.GetNamedPipeClientProcessId(pipe.SafePipeHandle, out var processId);

        return (int)processId;
    }

    private static string GetPipeName(string applicationId)
    {
        using var identity = WindowsIdentity.GetCurrent();
        using var process = Process.GetCurrentProcess();

        // Don't use identity.Owner: in an elevated process, it's the Administrators group.
        return $"{applicationId}.{process.SessionId}.{identity.User}";
    }

    private static async Task HandleClientAsync(
        NamedPipeServerStream pipe,
        Action<string[], int> onRedirected,
        ILogger logger,
        CancellationToken cancellationToken)
    {
        try
        {
            // Any program that the user runs can connect. If one sends nothing, it must not block the others.
            using var readTimeout = cancellationToken.CreateLinkedTokenSource(s_clientTimeout);
            var args = await pipe.ReadArgumentsAsync(readTimeout.Token);
            // The window may have closed while the arguments were on their way.
            cancellationToken.ThrowIfCancellationRequested();
            onRedirected(args, GetClientProcessId(pipe));
            // Don't reuse the first timeout: it has expired if the window was busy, and a client that gets no reply
            // sends its arguments again.
            using var replyTimeout = cancellationToken.CreateLinkedTokenSource(s_clientTimeout);
            await pipe.WriteReplyAsync(replyTimeout.Token);
        }
        catch (Exception exception) when (IsClientError(exception))
        {
            LogClientDropped(logger, exception);
        }

        bool IsClientError(Exception exception)
        {
            var hasTimedOut = exception is OperationCanceledException && !cancellationToken.IsCancellationRequested;

            return hasTimedOut || exception is InvalidDataException or IOException;
        }
    }

    private bool TryRegister()
    {
        try
        {
            _pipe = new NamedPipeServerStream(
                _pipeName,
                PipeDirection.InOut,
                maxNumberOfServerInstances: 1,
                PipeTransmissionMode.Message,
                PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return false;
        }

        // Don't wait until ListenAsync to do this. A client that connects and leaves before this call makes the pipe
        // unusable.
        _connection = _pipe.WaitForConnectionAsync();

        return true;
    }

    private async Task<bool> TryRedirectAsync(string[] args, CancellationToken cancellationToken)
    {
        try
        {
            using var pipe = new NamedPipeClientStream(
                ".",
                _pipeName,
                PipeDirection.InOut,
                PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
            // Keep this timeout short, because ConnectAsync doesn't notice when the current instance exits.
            await pipe.ConnectAsync(s_retryInterval, cancellationToken);

            ForegroundWindow.AllowServer(pipe.SafePipeHandle);
            await pipe.WriteArgumentsAsync(args, cancellationToken);

            return await pipe.ReadReplyAsync(cancellationToken);
        }
        catch (Exception exception) when (exception is IOException or TimeoutException)
        {
            return false;
        }
    }

    [LoggerMessage(LogLevel.Warning, "Dropped a client that connected to the single-instance pipe.")]
    private static partial void LogClientDropped(ILogger logger, Exception exception);
}
