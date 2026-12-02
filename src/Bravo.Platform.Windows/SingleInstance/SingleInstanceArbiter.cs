using System;
using System.Threading;
using System.Threading.Tasks;

namespace Bravo.Platform.Windows.SingleInstance;

// The mutex decides which process is the owner, and the pipe only delivers requests. The pipe cannot decide it:
// the owner has no pipe before its host starts, between two pipes after a failure, and when the pipe cannot be
// created (HandOverListener.RunAsync). A second process that took a missing pipe for a missing owner would become
// a second owner and write the same user data.
/// <summary>
/// Decides whether a starting process is the single-instance owner or a second process that hands its request
/// over to the owner.
/// </summary>
/// <remarks>
/// A process becomes the owner only by acquiring the mutex, never because the pipe of the owner could not be
/// reached.
/// </remarks>
public sealed class SingleInstanceArbiter
{
    private readonly InstanceNames _names;
    private readonly SingleInstanceOptions _options;
    private readonly TimeProvider _timeProvider;
    private readonly HandOverClient _client;

    public SingleInstanceArbiter(InstanceNames names, SingleInstanceOptions options, TimeProvider timeProvider)
    {
        ArgumentNullException.ThrowIfNull(names);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(timeProvider);

        _names = names;
        _options = options;
        _timeProvider = timeProvider;
        _client = new HandOverClient(names, options, timeProvider);
    }

    /// <summary>
    /// Acquires the ownership or delivers <paramref name="payload"/> to the owner.
    /// </summary>
    /// <remarks>
    /// It retries while the owner may be starting, busy or shutting down, for at most
    /// <see cref="SingleInstanceOptions.ArbitrationTimeout"/>. Blocks the calling thread, which must also dispose
    /// <see cref="ArbitrationResult.Ownership"/>.
    /// </remarks>
    public ArbitrationResult Arbitrate(ReadOnlyMemory<byte> payload)
    {
        var start = _timeProvider.GetTimestamp();
        var wait = TimeSpan.Zero;

        while (true)
        {
            InstanceOwnership? ownership;
            try
            {
                ownership = InstanceOwnership.TryAcquire(_names, wait);
            }
            catch (Exception exception) when (IsAccessDenied(exception))
            {
                return ArbitrationResult.Failed(HandOverFailure.AccessDenied);
            }

            if (ownership is not null)
            {
                return ArbitrationResult.Owner(ownership);
            }

            var result = Send(payload);
            if (result.IsAccepted)
            {
                return ArbitrationResult.HandedOver();
            }

            if (!result.CanRetry)
            {
                return ArbitrationResult.Failed(ToFailure(result));
            }

            if (_timeProvider.GetElapsedTime(start) >= _options.ArbitrationTimeout)
            {
                return ArbitrationResult.Failed(HandOverFailure.NotResponding);
            }

            // The pause between two attempts is a wait on the mutex, not a sleep: this process becomes the owner
            // as soon as the previous owner releases the mutex. If the owner ends while this process is
            // connecting to its pipe, the connection attempt still runs until ConnectTimeout.
            wait = _options.RetryInterval;
        }
    }

    private static bool IsAccessDenied(Exception exception)
    {
        return exception is UnauthorizedAccessException or WaitHandleCannotBeOpenedException;
    }

    private HandOverResult Send(ReadOnlyMemory<byte> payload)
    {
        // SendAsync runs on the thread pool so that none of its awaits resumes on the calling thread, which this
        // method blocks.
        return Task.Run(() => _client.SendAsync(payload)).GetAwaiter().GetResult();
    }

    private static HandOverFailure ToFailure(HandOverResult result)
    {
        if (result.Status == HandOverStatus.AccessDenied)
        {
            return HandOverFailure.AccessDenied;
        }

        return HandOverFailure.Refused;
    }
}
