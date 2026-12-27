using System;
using Bravo.Core;

namespace Bravo.Platform.Windows.SingleInstance;

/// <summary>
/// Defines the errors that occur when a new instance can't reach the current one. The user sees them in a native
/// dialog, never on the page.
/// </summary>
internal static class ApplicationInstanceErrors
{
    public static Error NotResponding { get; } =
        new("single-instance/not-responding", "Bravo is already open but is not responding")
        {
            Detail = "To continue, close it, then start Bravo again.",
        };

    /// <summary>
    /// Returns the error for a running Bravo that Windows denies access to: one with different permissions, or Bravo
    /// 1.0, whose pipe is one-way.
    /// </summary>
    public static Error AccessDenied(Exception exception)
    {
        return new(
            "single-instance/access-denied",
            "Bravo cannot switch to the window that is already open",
            exception)
        {
            Detail = "The open Bravo may be running with different permissions, for example as administrator, or it "
                + "may be an earlier version. To continue, close it, then start Bravo again.",
        };
    }
}
