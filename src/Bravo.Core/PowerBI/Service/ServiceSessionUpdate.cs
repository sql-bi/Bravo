using System;

namespace Bravo.Core.PowerBI.Service;

/// <summary>
/// A running sign-in or sign-out, and the only way to replace the session in a
/// <see cref="ServiceSessionStore"/>. Disposing it allows the next sign-in or sign-out to start.
/// </summary>
public sealed class ServiceSessionUpdate : IDisposable
{
    private readonly ServiceSessionStore _store;
    private bool _disposed;

    internal ServiceSessionUpdate(ServiceSessionStore store)
    {
        _store = store;
    }

    /// <summary>
    /// The current session, or <see langword="null"/> if no account is signed in.
    /// </summary>
    public ServiceSession? Current => _store.Current;

    /// <summary>
    /// Replaces the store's session with <paramref name="session"/>. Pass <see langword="null"/> to sign out.
    /// </summary>
    public void SetSession(ServiceSession? session)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        _store.SetSession(session);
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _store.EndUpdate();
    }
}
