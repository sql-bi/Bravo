using System.Threading;
using Bravo.Core.Errors;

namespace Bravo.Core.PowerBI.Service;

/// <summary>
/// Holds the application's Power BI session in memory: at most one <see cref="ServiceSession"/> at a time.
/// </summary>
public sealed class ServiceSessionStore
{
    private volatile ServiceSession? _current;

    // 1 while a sign-in or sign-out is running.
    private int _isUpdating;

    /// <summary>
    /// The current session, or <see langword="null"/> if no account is signed in.
    /// </summary>
    public ServiceSession? Current => _current;

    /// <summary>
    /// Returns the current session.
    /// </summary>
    /// <exception cref="BravoException">
    /// <see cref="ErrorCode.SignInRequired"/>: no account is signed in.
    /// </exception>
    public ServiceSession GetRequiredSession()
    {
        return _current
            ?? throw new BravoException(ErrorCode.SignInRequired, "No account is signed in to the Power BI service.");
    }

    /// <summary>
    /// Starts a sign-in or sign-out. The caller disposes the returned update when the operation completes.
    /// </summary>
    /// <exception cref="BravoException">
    /// <see cref="ErrorCode.SignInInProgress"/>: another sign-in or sign-out is still running.
    /// </exception>
    public ServiceSessionUpdate BeginUpdate()
    {
        // Fail instead of waiting. The running sign-in can last as long as its window stays open, and a queued
        // request would open a second window as soon as the first one closes.
        if (Interlocked.CompareExchange(ref _isUpdating, 1, 0) != 0)
        {
            throw new BravoException(
                ErrorCode.SignInInProgress,
                "A sign-in to the Power BI service is already in progress. Its window may still be open.");
        }

        return new ServiceSessionUpdate(this);
    }

    internal void SetSession(ServiceSession? session)
    {
        _current = session;
    }

    internal void EndUpdate()
    {
        Volatile.Write(ref _isUpdating, 0);
    }
}
