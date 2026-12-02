using System;
using System.Diagnostics;
using System.Security.Principal;

namespace Bravo.Platform.Windows.SingleInstance;

/// <summary>
/// The names of the mutex and of the pipe that define a single instance: processes that use the same names
/// belong to the same instance.
/// </summary>
public sealed record InstanceNames(string MutexName, string PipeName)
{
    /// <summary>
    /// Returns the names for the current user in the current Windows session.
    /// </summary>
    /// <remarks>
    /// Both names start with <paramref name="applicationId"/>, which identifies the application. An elevated
    /// process and a non-elevated process of the same user get the same names.
    /// </remarks>
    public static InstanceNames ForCurrentUserSession(string applicationId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(applicationId);

        // WindowsIdentity.User is the same for an elevated and a non-elevated process of one user, so both
        // compete for the same instance. One instance per elevation level is rejected on purpose: the two
        // instances would write the same data of that user.
        using var identity = WindowsIdentity.GetCurrent();
        var userSid = identity.User?.Value
            ?? throw new InvalidOperationException("The current Windows identity has no user.");

        using var process = Process.GetCurrentProcess();

        // The mutex is scoped to the session by NamedWaitHandleOptions.CurrentSessionOnly (see InstanceOwnership).
        // Pipe names are shared by all the sessions of the computer, so the pipe name contains the session ID.
        var mutexName = $"{applicationId}.{userSid}";
        var pipeName = $"{applicationId}.{process.SessionId}.{userSid}";
        return new InstanceNames(mutexName, pipeName);
    }
}
