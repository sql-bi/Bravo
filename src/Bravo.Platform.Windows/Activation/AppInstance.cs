using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.IO.Pipes;
using System.Security.Principal;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;
using Bravo.Core.Activation;
using Windows.Win32;

namespace Bravo.Platform.Windows.Activation;

/// <summary>
/// Represents an instance of the application. A process uses it to register itself for a key, or to find the
/// instance that has already registered the key and redirect its activation to that instance.
/// </summary>
/// <remarks>
/// A key belongs to one process at a time for the current user in the current Windows session. The process
/// that registers the key owns a mutex and listens on a named pipe until it unregisters the key. Another
/// process sends its activation arguments over that pipe.
/// </remarks>
public sealed class AppInstance : IDisposable
{
    /// <summary>
    /// The largest activation arguments that the instance accepts, in UTF-8 bytes. A command line has at most
    /// 32,767 characters, so this limit only stops a client that keeps writing.
    /// </summary>
    internal const int MaxArgumentsLength = 1024 * 1024;

    // A command line fits in the input buffer, so a redirection doesn't wait for the instance to read it.
    private const int InBufferSize = 64 * 1024;

    private const int ReadBufferSize = 4096;

    // The time that a redirection has to connect and write. A redirection that finds the pipe busy with another
    // client waits for it.
    private static readonly TimeSpan s_redirectionTimeout = TimeSpan.FromSeconds(5);

    // The time that a client has to send its arguments, so that a client that sends nothing can't keep the
    // pipe from the next one. It's shorter than the redirection timeout.
    private static readonly TimeSpan s_readTimeout = TimeSpan.FromSeconds(2);

    private static readonly JsonSerializerOptions s_jsonOptions = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    private readonly Mutex _mutex;
    private readonly string _pipeName;
    private readonly Lock _lock = new();
    private readonly List<AppActivationArguments> _pending = [];
    private readonly CancellationTokenSource _listening = new();
    private EventHandler<AppActivationArguments>? _activated;

    // The listening of the current instance, from the registration of the key until it's unregistered.
    private Task? _listeningTask;

    private AppInstance(string key, bool isCurrent, Mutex mutex, string pipeName)
    {
        Key = key;
        IsCurrent = isCurrent;
        _mutex = mutex;
        _pipeName = pipeName;
    }

    /// <summary>
    /// Occurs when another process redirects its activation to this instance.
    /// </summary>
    /// <remarks>
    /// The event is raised on a thread pool thread. A redirection that arrives before the first handler is added
    /// raises the event when it's added.
    /// </remarks>
    public event EventHandler<AppActivationArguments>? Activated
    {
        add
        {
            AppActivationArguments[] pending;
            lock (_lock)
            {
                _activated += value;
                pending = [.. _pending];
                _pending.Clear();
            }

            if (pending.Length > 0)
            {
                Raise(pending);
            }
        }

        remove
        {
            lock (_lock)
            {
                _activated -= value;
            }
        }
    }

    /// <summary>
    /// Gets the key that this instance registered or found.
    /// </summary>
    public string Key { get; }

    /// <summary>
    /// Gets a value that indicates whether this instance is the current process, which registered the key.
    /// </summary>
    /// <value>
    /// <see langword="true"/> if the current process registered the key; <see langword="false"/> if another
    /// process registered it first, and this instance represents that process.
    /// </value>
    public bool IsCurrent { get; }

    /// <summary>
    /// Registers the current process for the specified key, or finds the instance that has already registered
    /// it.
    /// </summary>
    /// <remarks>
    /// Call <see cref="UnregisterKey"/> and <see cref="Dispose"/> on the thread that calls this method, because
    /// a mutex can be released only by the thread that owns it.
    /// </remarks>
    /// <returns>
    /// The current instance, with <see cref="IsCurrent"/> set to <see langword="true"/>, if no other process has
    /// registered the key; otherwise, the instance that has registered it.
    /// </returns>
    /// <exception cref="WaitHandleCannotBeOpenedException">
    /// A mutex with the key's name exists, and it belongs to another user.
    /// </exception>
    /// <exception cref="IOException">The key's pipe exists, and another process of the current user created it.</exception>
    /// <exception cref="UnauthorizedAccessException">The key's pipe exists, and another user created it.</exception>
    public static AppInstance FindOrRegisterForKey(string key)
    {
        ArgumentException.ThrowIfNullOrEmpty(key);

        var (mutexName, pipeName) = GetNames(key);
        var mutex = CreateMutex(mutexName);

        bool isCurrent;
        try
        {
            isCurrent = mutex.WaitOne(TimeSpan.Zero);
        }
        catch (AbandonedMutexException)
        {
            // The process that registered the key ended without unregistering it, for example in a crash. This
            // thread now owns the mutex.
            isCurrent = true;
        }

        var instance = new AppInstance(key, isCurrent, mutex, pipeName);
        if (isCurrent)
        {
            try
            {
                instance._listeningTask = instance.ListenAsync(CreatePipe(pipeName), instance._listening.Token);
            }
            catch
            {
                mutex.ReleaseMutex();
                mutex.Dispose();
                throw;
            }
        }

        return instance;
    }

    /// <summary>
    /// Sends the specified activation arguments to the instance that registered the key, which raises
    /// <see cref="Activated"/>. The instance that registered the key can then bring its window to the
    /// foreground.
    /// </summary>
    /// <returns>
    /// <see langword="true"/> if the arguments were sent; <see langword="false"/> if the instance couldn't be
    /// reached within 5 seconds or denied access.
    /// </returns>
    /// <exception cref="InvalidOperationException">This instance is the current instance.</exception>
    public async Task<bool> RedirectActivationToAsync(AppActivationArguments arguments)
    {
        ArgumentNullException.ThrowIfNull(arguments);

        if (IsCurrent)
        {
            throw new InvalidOperationException("The current instance can't redirect its activation to itself.");
        }

        var data = JsonSerializer.SerializeToUtf8Bytes(arguments, s_jsonOptions);

        // CurrentUserOnly accepts only a pipe that a process of the current user created at the same elevation
        // level.
        var pipe = new NamedPipeClientStream(
            ".", _pipeName, PipeDirection.Out, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
        await using (pipe.ConfigureAwait(false))
        {
            using var cancellation = new CancellationTokenSource(s_redirectionTimeout);
            try
            {
                await pipe.ConnectAsync(cancellation.Token).ConfigureAwait(false);
                AllowInstanceToSetForegroundWindow(pipe);
                await pipe.WriteAsync(data, cancellation.Token).ConfigureAwait(false);
            }
            catch (Exception exception) when (exception is OperationCanceledException or IOException or UnauthorizedAccessException)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// Unregisters the key, so that another process can register it. The current instance no longer raises
    /// <see cref="Activated"/>.
    /// </summary>
    /// <remarks>
    /// Call this method on the thread that registered the key. It does nothing if this instance isn't the
    /// current instance or has already unregistered the key.
    /// </remarks>
    public void UnregisterKey()
    {
        if (_listeningTask is not { } listening)
        {
            return;
        }

        _listeningTask = null;

        // Wait until the listening has ended and closed the pipe, so that the pipe name is free before the key is.
        // An exception that ended the listening earlier is left unobserved, so it's still reported as such.
        _listening.Cancel();
        listening.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing).GetAwaiter().GetResult();
        _mutex.ReleaseMutex();
    }

    /// <summary>
    /// Unregisters the key if this instance is the current instance, and releases the resources that the
    /// instance uses.
    /// </summary>
    public void Dispose()
    {
        UnregisterKey();
        _mutex.Dispose();
        _listening.Dispose();
    }

    /// <summary>
    /// Returns the name of the mutex and the name of the pipe for the specified key, for the current user in the
    /// current Windows session.
    /// </summary>
    internal static (string MutexName, string PipeName) GetNames(string key)
    {
        using var identity = WindowsIdentity.GetCurrent();
        var user = identity.User?.Value ?? throw new InvalidOperationException("The current Windows identity has no user.");

        // Process.SessionId would take a snapshot of every process on the computer.
        if (!PInvoke.ProcessIdToSessionId((uint)Environment.ProcessId, out var sessionId))
        {
            throw new Win32Exception();
        }

        // An elevated process and a process that isn't elevated can't connect to each other's pipe, because
        // CurrentUserOnly compares the pipe owner with the token owner, which is the Administrators group in an
        // elevated process. So each elevation level has names of its own.
        var level = Environment.IsPrivilegedProcess ? ".Admin" : string.Empty;

        // NamedWaitHandleOptions.CurrentSessionOnly puts the mutex in the session namespace. Pipe names are
        // shared by all sessions, so the pipe name contains the session ID.
        return ($"{key}.{user}{level}", $"{key}.{sessionId}.{user}{level}");
    }

    /// <summary>
    /// Creates or opens the mutex with the specified name, in the current session and for the current user only.
    /// </summary>
    internal static Mutex CreateMutex(string mutexName)
    {
        return new Mutex(initiallyOwned: false, mutexName, new NamedWaitHandleOptions
        {
            CurrentUserOnly = true,
            CurrentSessionOnly = true,
        });
    }

    // Windows lets a process bring its window to the foreground only in some cases, and a message on a pipe isn't
    // one of them. The process that the user has just started usually can, and AllowSetForegroundWindow passes
    // that right to the instance. Without it, Windows flashes the instance's taskbar button instead.
    // https://learn.microsoft.com/windows/win32/api/winuser/nf-winuser-setforegroundwindow
    private static void AllowInstanceToSetForegroundWindow(NamedPipeClientStream pipe)
    {
        if (PInvoke.GetNamedPipeServerProcessId(pipe.SafePipeHandle, out var processId))
        {
            _ = PInvoke.AllowSetForegroundWindow(processId);
        }
    }

    private static NamedPipeServerStream CreatePipe(string pipeName)
    {
        // One server instance makes the creation fail if a pipe with this name already exists, so the instance
        // never shares a pipe that another process created. CurrentUserOnly accepts only clients of the current
        // user at the same elevation level.
        return new NamedPipeServerStream(
            pipeName,
            PipeDirection.In,
            maxNumberOfServerInstances: 1,
            PipeTransmissionMode.Byte,
            PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly | PipeOptions.FirstPipeInstance,
            InBufferSize,
            outBufferSize: 0);
    }

    private static async Task<AppActivationArguments?> ReadArgumentsAsync(Stream pipe, CancellationToken cancellationToken)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(s_readTimeout);

        // The client closes the pipe after it writes the arguments, so the arguments end where the pipe does.
        using var data = new MemoryStream();
        var buffer = new byte[ReadBufferSize];
        try
        {
            int count;
            while ((count = await pipe.ReadAsync(buffer, timeout.Token).ConfigureAwait(false)) > 0)
            {
                if (data.Length + count > MaxArgumentsLength)
                {
                    return null;
                }

                data.Write(buffer, 0, count);
            }
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return null;
        }

        try
        {
            return JsonSerializer.Deserialize<AppActivationArguments>(data.GetBuffer().AsSpan(0, (int)data.Length), s_jsonOptions);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private async Task ListenAsync(NamedPipeServerStream pipe, CancellationToken cancellationToken)
    {
        try
        {
            while (true)
            {
                try
                {
                    await pipe.WaitForConnectionAsync(cancellationToken).ConfigureAwait(false);
                    if (await ReadArgumentsAsync(pipe, cancellationToken).ConfigureAwait(false) is { } arguments)
                    {
                        OnRedirected(arguments);
                    }

                    pipe.Disconnect();
                }
                catch (Exception exception) when (exception is IOException or InvalidOperationException
                    && !cancellationToken.IsCancellationRequested)
                {
                    // A client that connects and closes the pipe before the instance waits for a connection
                    // leaves the pipe unusable, so create it again.
                    pipe.Dispose();
                    pipe = CreatePipe(_pipeName);
                }
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
        }
        finally
        {
            pipe.Dispose();
        }
    }

    private void OnRedirected(AppActivationArguments arguments)
    {
        lock (_lock)
        {
            if (_activated is null)
            {
                _pending.Add(arguments);
                return;
            }
        }

        Raise([arguments]);
    }

    private void Raise(AppActivationArguments[] activations)
    {
        // Raise the events on a thread pool thread of their own, so that an exception thrown by a handler is
        // unhandled, as on any other thread, and doesn't end the listening. One work item raises the events in
        // the order in which the redirections arrived.
        ThreadPool.QueueUserWorkItem(
            state =>
            {
                EventHandler<AppActivationArguments>? handler;
                lock (_lock)
                {
                    handler = _activated;
                }

                foreach (var arguments in state)
                {
                    handler?.Invoke(this, arguments);
                }
            },
            activations,
            preferLocal: false);
    }
}
